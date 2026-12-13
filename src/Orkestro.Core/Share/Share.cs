using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Orkestro.Core.Model;
using Orkestro.Core.Vault;

namespace Orkestro.Core.Share;

/// <summary>
/// One folder or connection in an .orkestro-share file (src/shared/share.ts in Orkestro Classic).
/// Inside the file passwords are plain text: the whole file is encrypted with its own password.
/// </summary>
public sealed class ShareEntry
{
    public string Kind { get; set; } = "folder";

    /// <summary>Folder path above the entry, starting at the first exported folder.</summary>
    public List<string> Path { get; set; } = [];

    public string Name { get; set; } = "";
    public string? Host { get; set; }
    public int? Port { get; set; }
    public string? Username { get; set; }
    public string? Domain { get; set; }
    public string? Password { get; set; }

    /// <summary>Every other setting of the folder or connection (VPN, display, terminal colors…).</summary>
    public JsonObject Extra { get; set; } = new();

    public JsonObject ToJson()
    {
        var o = new JsonObject
        {
            ["kind"] = Kind,
            ["path"] = new JsonArray(Path.Select(p => (JsonNode?)JsonValue.Create(p)).ToArray()),
            ["name"] = Name,
        };
        if (Host is not null) o["host"] = Host;
        if (Port is not null) o["port"] = Port;
        if (Username is not null) o["username"] = Username;
        if (Domain is not null) o["domain"] = Domain;
        if (Password is not null) o["password"] = Password;
        o["extra"] = Extra.DeepClone();
        return o;
    }

    public static ShareEntry? FromJson(JsonNode? node)
    {
        if (node is not JsonObject o) return null;
        var kind = Json.Str(o, "kind");
        if (kind is not ("folder" or "rdp" or "ssh" or "ftp")) return null;
        return new ShareEntry
        {
            Kind = kind,
            Path = o["path"] is JsonArray a ? a.Select(p => p is JsonValue v && v.TryGetValue<string>(out var s) ? s : null).OfType<string>().ToList() : [],
            Name = Json.Str(o, "name") ?? "",
            Host = Json.Str(o, "host"),
            Port = Json.Num(o, "port") is { } p ? (int)p : null,
            Username = Json.Str(o, "username"),
            Domain = Json.Str(o, "domain"),
            Password = Json.Str(o, "password"),
            Extra = Extras(kind, o["extra"]),
        };
    }

    /// <summary>A folder's "vpnMode" may only say "none" (and then there is no "vpn").</summary>
    private static JsonObject Extras(string kind, JsonNode? node)
    {
        var extra = node is JsonObject e ? (JsonObject)e.DeepClone() : new JsonObject();
        if (kind == "folder") Vpn.VpnPlan.CleanFolder(extra);
        return extra;
    }
}

public sealed class WrongSharePasswordException() : Exception("wrong share password");

/// <summary>
/// .orkestro-share files: connections for another Orkestro, encrypted with a password
/// (src/main/share.ts in Orkestro Classic):
/// <c>{ app: "orkestro-share", version: 1, kdf, data }</c>, data being AES-256-GCM over
/// <c>{ entries: ShareEntry[] }</c> with a key derived from the password by Argon2id.
/// A wrong password fails the GCM check, so it is reported instead of producing garbage.
/// </summary>
public static class ShareFile
{
    public const string Extension = ".orkestro-share";

    /// <summary>The shortest password the file is made with (as in Orkestro Classic).</summary>
    public const int MinPasswordLength = 6;

    public static async Task<string> EncodeAsync(IReadOnlyList<ShareEntry> entries, string password)
    {
        var kdf = KdfParams.CreateNew();
        var key = await VaultCrypto.DeriveKeyAsync(password, kdf);
        var payload = new JsonObject { ["entries"] = new JsonArray(entries.Select(e => (JsonNode)e.ToJson()).ToArray()) };
        var file = new JsonObject
        {
            ["app"] = "orkestro-share",
            ["version"] = 1,
            ["kdf"] = kdf.ToJson(),
            ["data"] = VaultCrypto.Encrypt(Json.WriteCompact(payload), key).ToJson(),
        };
        return Json.Write(file);
    }

    /// <summary>Is the text an .orkestro-share file? Checked before asking for its password.</summary>
    public static bool IsShareFile(string text)
    {
        try
        {
            return JsonNode.Parse(text) is JsonObject o && Json.Str(o, "app") == "orkestro-share" && o["kdf"] is JsonObject && o["data"] is JsonObject;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static async Task<List<ShareEntry>> DecodeAsync(string text, string password)
    {
        if (JsonNode.Parse(text) is not JsonObject o || Json.Str(o, "app") != "orkestro-share" || Json.Num(o, "version") != 1)
            throw new VaultFormatException("Share_NotShareFile");
        var kdf = KdfParams.FromJson(o["kdf"]) ?? throw new VaultFormatException("Share_NotShareFile");
        var data = Secret.FromJson(o["data"]) ?? throw new VaultFormatException("Share_NotShareFile");
        var key = await VaultCrypto.DeriveKeyAsync(password, kdf);
        string json;
        try
        {
            json = VaultCrypto.Decrypt(data, key);
        }
        catch (CryptographicException)
        {
            throw new WrongSharePasswordException();
        }
        return JsonNode.Parse(json) is JsonObject p && p["entries"] is JsonArray list
            ? list.Select(ShareEntry.FromJson).OfType<ShareEntry>().ToList()
            : [];
    }
}

/// <summary>The part of the tree that goes into a share file, and back into the tree.</summary>
public static class ShareTree
{
    private static readonly HashSet<string> BaseKeys =
        ["id", "kind", "name", "parentId", "order", "host", "port", "username", "domain", "password", "collapsed"];

    /// <summary>
    /// Entries for the whole tree (<paramref name="folderIds"/> null) or for these folders and the
    /// connections in them. A folder whose parent is not exported starts at the top. Folders come
    /// before their contents, parents before children.
    /// </summary>
    public static List<ShareEntry> ToEntries(IReadOnlyList<Node> nodes, IReadOnlySet<string>? folderIds, Func<Secret, string> decrypt)
    {
        var picked = nodes.Where(n => folderIds is null || (n.IsFolder ? folderIds.Contains(n.Id) : n.ParentId is { } p && folderIds.Contains(p)));
        List<string> PathOf(Node n)
        {
            var chain = Tree.Ancestry(nodes, n.Id);
            chain.RemoveAt(chain.Count - 1); // the folders above
            if (folderIds is not null)
            {
                var start = chain.Count;
                while (start > 0 && folderIds.Contains(chain[start - 1].Id)) start--;
                chain = chain.Skip(start).ToList();
            }
            return chain.Select(f => f.Name).ToList();
        }
        int Depth(Node n) => Tree.Ancestry(nodes, n.Id).Count;
        return picked
            .OrderBy(n => n.IsFolder ? 0 : 1)
            .ThenBy(Depth)
            .Select(n =>
            {
                var e = new ShareEntry { Kind = n.KindText, Path = PathOf(n), Name = n.Name };
                foreach (var (k, v) in n.Json)
                {
                    if (!BaseKeys.Contains(k)) e.Extra[k] = v?.DeepClone();
                }
                // The copy of an imported RDM record goes along without RDM's passwords.
                Rdm.RdmScrub.ScrubForeign(e.Extra);
                if (n.IsFolder) Vpn.VpnPlan.CleanFolder(e.Extra);
                if (!n.IsFolder)
                {
                    e.Host = n.Host;
                    e.Port = n.Port;
                    e.Username = n.Username;
                    if (n.Kind == NodeKind.Rdp) e.Domain = n.Domain;
                    if (n.Password is { } s) e.Password = decrypt(s);
                }
                return e;
            })
            .ToList();
    }
}

/// <summary>
/// What a shared file may set on a folder or connection besides its name, address, port, user, domain and
/// password (as Orkestro X's Share.cleanExtra): the settings our apps know (Orkestro Classic, Orkestro X and
/// this one), each only with a value of its kind. Everything else is dropped: a file must not be able to
/// change an existing connection's id, place or kind, or plant fields nobody knows. A file can turn a
/// server check on for a connection, never off. The RDM record ("foreign") is taken apart from these.
/// </summary>
public static class ShareSettings
{
    private static readonly string[] Resolutions = ["window", "1280x720", "1366x768", "1600x900", "1920x1080", "2560x1440"];
    private static readonly string[] PerfKeys = ["font", "comp", "themes", "wallpaper", "menuanim", "fulldrag"];
    private static readonly string[] ModKeys = ["shift", "ctrl", "alt", "cmd"];
    private static readonly string[] ModTargets = ["shift", "ctrl", "alt", "win", "none"];

    public static JsonObject Clean(JsonObject extra, string kind)
    {
        var rdp = kind == "rdp";
        var ssh = kind == "ssh";
        var ftp = kind == "ftp";
        var folder = kind == "folder";
        var o = new JsonObject();
        foreach (var (k, v) in extra)
        {
            var keep = k switch
            {
                "vpn" => PlainText(v, 256),
                "gfx" => (folder || rdp) && OneOf(v, "auto", "noh264", "classic", "default"),
                // A folder only ever says "none" here (no VPN whatever the folders above say).
                "vpnMode" => folder ? OneOf(v, "none") : (rdp || ssh || ftp) && OneOf(v, "folder", "none", "custom"),
                "highDpi" or "clipboard" or "nla" => rdp && OneOf(v, "on", "off"),
                "certCheck" => (rdp || ftp) && OneOf(v, "on"),
                "hostKeyCheck" => (ssh || ftp) && OneOf(v, "on"),
                "resolution" => rdp && OneOf(v, Resolutions),
                "sound" => rdp && OneOf(v, "local", "remote", "off"),
                "input" => rdp && OneOf(v, "keys", "chars"),
                "colorDepth" => rdp && Int(v) is 32 or 24 or 16 or 15,
                // "scale" is Orkestro Classic's older name for "zoom" (before 1.12).
                "zoom" or "scale" => rdp && Int(v) is >= 50 and <= 400,
                "console" => rdp && v is JsonValue c && c.GetValueKind() is JsonValueKind.True or JsonValueKind.False,
                "termTheme" => ssh && OneOf(v, "app", "dark", "light", "default"),
                "encryption" => ftp && OneOf(v, "sftp", "explicit", "implicit", "none"),
                "startDir" => ftp && PlainText(v, 1024),
                _ => false,
            };
            if (keep) o[k] = v?.DeepClone();
            else if (rdp && k == "perf" && Table(v, PerfKeys, x => OneOf(x, "on", "off")) is { } perf) o[k] = perf;
            else if (rdp && k == "mods" && Table(v, ModKeys, x => OneOf(x, ModTargets)) is { } mods) o[k] = mods;
        }
        return o;
    }

    private static bool OneOf(JsonNode? v, params string[] values) =>
        v is JsonValue j && j.TryGetValue<string>(out var s) && values.Contains(s);

    private static bool PlainText(JsonNode? v, int max) =>
        v is JsonValue j && j.TryGetValue<string>(out var s) && s.Length <= max && !s.Any(char.IsControl);

    private static int? Int(JsonNode? v)
    {
        if (v is not JsonValue j || j.GetValueKind() != JsonValueKind.Number) return null;
        var d = j.GetValue<double>();
        return d == Math.Floor(d) && d is >= int.MinValue and <= int.MaxValue ? (int)d : null;
    }

    private static JsonObject? Table(JsonNode? v, string[] keys, Func<JsonNode?, bool> value)
    {
        if (v is not JsonObject t) return null;
        var o = new JsonObject();
        foreach (var (k, x) in t)
        {
            if (keys.Contains(k) && value(x)) o[k] = x?.DeepClone();
        }
        return o;
    }
}

/// <summary>What an import would do: the connections it changes, the file's VPNs this computer has not.</summary>
public sealed record ImportPreview(List<Node> Updated, List<string> MissingVpns);

public sealed record ImportResult(int Folders, int Rdp, int Ssh, int Ftp, int Updated, int PasswordsImported);

/// <summary>
/// Share entries merged into the tree (buildNodes in src/shared/rdm/build.ts of Orkestro Classic).
/// Importing the same file again duplicates nothing: a folder with the same name (case ignored)
/// in the same place is reused; a connection of the same kind with the same name and address in
/// the same folder is updated (user, domain, password, port and the settings from the file).
/// </summary>
public static class ShareImport
{
    private static bool Same(string a, string b) =>
        string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// What importing these entries would do, found without touching the tree (0.63, as Orkestro X 0.42): the
    /// connections already there it would change (same kind, name and address in the same folder: their user,
    /// port, password and settings but VPN come from the file), and the VPNs of the file this computer has not.
    /// </summary>
    public static ImportPreview Preview(VaultFile file, IReadOnlyList<ShareEntry> entries, Func<string, string?> localVpn, string? targetParentId = null)
    {
        var trial = file.Clone();
        var key = VaultCrypto.NewKey();
        var ids = new List<string>();
        var missing = new List<string>();
        Merge(trial, entries, p => VaultCrypto.Encrypt(p, key), localVpn, targetParentId, ids, missing);
        var set = ids.ToHashSet();
        return new ImportPreview(file.Nodes.Where(n => set.Contains(n.Id)).ToList(), missing);
    }

    /// <summary>
    /// Add the entries to the tree. VPN (owner, 0.64): an import never changes the VPN of a folder or connection
    /// already there. A new one gets the file's VPN only when this computer has a VPN of that name
    /// (<paramref name="localVpn"/> gives its name as Windows spells it, or null): otherwise none, so a folder
    /// follows the folder above and a connection takes its folder's. "No VPN" is not a VPN's name and comes as it is.
    /// </summary>
    public static ImportResult Merge(VaultFile file, IReadOnlyList<ShareEntry> entries, Func<string, Secret> encrypt, Func<string, string?> localVpn,
        string? targetParentId = null, ICollection<string>? updatedIds = null, ICollection<string>? missingVpns = null)
    {
        int folders = 0, rdp = 0, ssh = 0, ftp = 0, updated = 0, passwords = 0;
        var created = new HashSet<string>();

        // A VPN of the file on this computer: its name as Windows has it; not here: noted, and none.
        string? Local(string name)
        {
            var here = localVpn(name);
            if (here is null && missingVpns is not null && !missingVpns.Contains(name, StringComparer.OrdinalIgnoreCase)) missingVpns.Add(name);
            return here;
        }

        // The VPN fields a new folder or connection keeps from the file.
        void NewVpn(JsonObject settings, bool folder)
        {
            var mode = Json.Str(settings, "vpnMode");
            var name = Json.Str(settings, "vpn");
            settings.Remove("vpn");
            settings.Remove("vpnMode");
            if (mode == "none")
            {
                settings["vpnMode"] = "none";
                return;
            }
            var wanted = folder ? name : mode == "custom" ? name : null;
            if (string.IsNullOrWhiteSpace(wanted) || Local(wanted) is not { } here) return;
            if (!folder) settings["vpnMode"] = "custom";
            settings["vpn"] = here;
        }

        string? EnsureFolder(IEnumerable<string> segments)
        {
            var parentId = targetParentId;
            foreach (var name in segments)
            {
                var nodes = file.Nodes;
                var found = nodes.FirstOrDefault(n => n.IsFolder && n.ParentId == parentId && Same(n.Name, name));
                if (found is not null)
                {
                    parentId = found.Id;
                    continue;
                }
                var folder = Node.NewFolder(name, parentId, Tree.NextOrder(nodes, parentId));
                file.AddNode(folder);
                created.Add(folder.Id);
                folders++;
                parentId = folder.Id;
            }
            return parentId;
        }

        foreach (var e in entries)
        {
            if (e.Kind == "folder")
            {
                var id = EnsureFolder(e.Path.Append(e.Name));
                if (id is not null && file.Find(id) is { } folder)
                {
                    var extra = ShareSettings.Clean(e.Extra, "folder");
                    Vpn.VpnPlan.CleanFolder(extra);
                    if (created.Contains(folder.Id)) NewVpn(extra, folder: true);
                    else
                    {
                        extra.Remove("vpn");
                        extra.Remove("vpnMode");
                    }
                    foreach (var (k, v) in extra) folder.Json[k] = v?.DeepClone();
                }
                continue;
            }

            var parentId = EnsureFolder(e.Path);
            Secret? password = null;
            if (e.Password is not null)
            {
                password = encrypt(e.Password);
                passwords++;
            }
            var host = e.Host ?? "";
            var raw = e.Extra["foreign"] is JsonObject foreign && foreign["rdm"] is JsonObject rdm ? (JsonObject)rdm.DeepClone() : new JsonObject();
            Rdm.RdmScrub.Scrub(raw);
            var settings = ShareSettings.Clean(e.Extra, e.Kind);

            var existing = file.Nodes.FirstOrDefault(n =>
                n.KindText == e.Kind && n.ParentId == parentId && Same(n.Name, e.Name) && Same(n.Host, host));
            if (existing is not null)
            {
                settings.Remove("vpn");
                settings.Remove("vpnMode");
                foreach (var (k, v) in settings) existing.Json[k] = v?.DeepClone();
                existing.Username = e.Username ?? "";
                if (e.Port is { } port) existing.Port = port;
                if (password is not null) existing.Password = password;
                var oldForeign = existing.Json["foreign"] is JsonObject f ? (JsonObject)f.DeepClone() : new JsonObject();
                oldForeign["rdm"] = raw;
                existing.Json["foreign"] = oldForeign;
                if (existing.Kind == NodeKind.Rdp) existing.Domain = e.Domain ?? "";
                updated++;
                updatedIds?.Add(existing.Id);
                continue;
            }

            NewVpn(settings, folder: false);
            var o = new JsonObject();
            foreach (var (k, v) in settings) o[k] = v?.DeepClone();
            if (e.Kind == "ftp" && !o.ContainsKey("encryption")) o["encryption"] = "explicit";
            o["id"] = Tree.NewId();
            o["name"] = e.Name;
            o["parentId"] = parentId;
            o["order"] = Json.Number(Tree.NextOrder(file.Nodes, parentId));
            o["host"] = host;
            o["username"] = e.Username ?? "";
            o["password"] = password?.ToJson();
            o["foreign"] = new JsonObject { ["rdm"] = raw };
            o["kind"] = e.Kind;
            switch (e.Kind)
            {
                case "rdp":
                    o["port"] = e.Port ?? 3389;
                    o["domain"] = e.Domain ?? "";
                    rdp++;
                    break;
                case "ftp":
                    o["port"] = e.Port ?? 21;
                    ftp++;
                    break;
                default:
                    o["port"] = e.Port ?? 22;
                    ssh++;
                    break;
            }
            file.AddNode(new Node(o));
        }

        return new ImportResult(folders, rdp, ssh, ftp, updated, passwords);
    }
}
