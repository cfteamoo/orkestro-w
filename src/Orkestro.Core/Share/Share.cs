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

    public static ImportResult Merge(VaultFile file, IReadOnlyList<ShareEntry> entries, Func<string, Secret> encrypt, string? targetParentId = null)
    {
        int folders = 0, rdp = 0, ssh = 0, ftp = 0, updated = 0, passwords = 0;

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
                    var extra = (JsonObject)e.Extra.DeepClone();
                    Vpn.VpnPlan.CleanFolder(extra);
                    // A VPN from the file replaces this folder's "no VPN", and the other way round.
                    if (extra["vpn"] is not null) folder.Json.Remove("vpnMode");
                    if (extra["vpnMode"] is not null) folder.Json.Remove("vpn");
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

            var existing = file.Nodes.FirstOrDefault(n =>
                n.KindText == e.Kind && n.ParentId == parentId && Same(n.Name, e.Name) && Same(n.Host, host));
            if (existing is not null)
            {
                foreach (var (k, v) in e.Extra) existing.Json[k] = v?.DeepClone();
                existing.Username = e.Username ?? "";
                if (e.Port is { } port) existing.Port = port;
                if (password is not null) existing.Password = password;
                var oldForeign = existing.Json["foreign"] is JsonObject f ? (JsonObject)f.DeepClone() : new JsonObject();
                oldForeign["rdm"] = raw;
                existing.Json["foreign"] = oldForeign;
                if (existing.Kind == NodeKind.Rdp) existing.Domain = e.Domain ?? "";
                updated++;
                continue;
            }

            var o = new JsonObject();
            foreach (var (k, v) in e.Extra) o[k] = v?.DeepClone();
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
