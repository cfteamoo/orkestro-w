using System.Text.Json.Nodes;
using Orkestro.Core.Model;
using Orkestro.Core.Rdm;
using Orkestro.Core.Share;
using Orkestro.Core.Vault;

namespace Orkestro.Core.Tests;

/// <summary>What a shared file may set (0.63, as Orkestro X), and no RDM passwords in a connections file.</summary>
public class SafeImportTests
{
    private const string RdmRecord = """
        {
          "Name": "Office PC",
          "AllowPasswordSaving": "true",
          "MetaInformation": { "PasswordHistory": [ { "SafePassword": "AAAA" } ] },
          "RDP": { "UserName": "buh", "SafePassword": "v7WH/SIX/6S8qiqbulx/JQ==", "KeepAlive": "true" },
          "Gateways": [ { "Host": "gw.example.com", "GatewayPassword": "BBBB", "PrivateKeyData": "CCCC" } ]
        }
        """;

    [Fact]
    public void A_shared_file_brings_only_known_settings_with_values_of_their_kind()
    {
        var extra = JsonNode.Parse("""
            {
              "highDpi": "on", "sound": "remote", "zoom": 125, "colorDepth": 16, "console": true,
              "resolution": "1920x1080", "perf": { "font": "off", "evil": "on", "comp": "maybe" },
              "nla": "sometimes", "zoom2": 1, "id": "planted", "parentId": "elsewhere", "kind": "ssh",
              "host": "other.example.com", "password": "x", "certCheck": "off", "colorDepthX": 8,
              "vpnMode": "custom", "vpn": "Ромашка VPN", "foreign": { "rdm": {} }
            }
            """)!.AsObject();
        var clean = ShareSettings.Clean(extra, "rdp");
        Assert.Equal("on", Json.Str(clean, "highDpi"));
        Assert.Equal("remote", Json.Str(clean, "sound"));
        Assert.Equal(125, (int)clean["zoom"]!);
        Assert.Equal(16, (int)clean["colorDepth"]!);
        Assert.True((bool)clean["console"]!);
        Assert.Equal("1920x1080", Json.Str(clean, "resolution"));
        Assert.Equal("off", (string)clean["perf"]!["font"]!);
        Assert.Single(clean["perf"]!.AsObject());
        Assert.Equal("custom", Json.Str(clean, "vpnMode"));
        Assert.Equal("Ромашка VPN", Json.Str(clean, "vpn"));
        foreach (var gone in new[] { "nla", "zoom2", "id", "parentId", "kind", "host", "password", "certCheck", "colorDepthX", "foreign" })
            Assert.False(clean.ContainsKey(gone), gone);

        var ssh = ShareSettings.Clean(JsonNode.Parse("""{ "hostKeyCheck": "on", "termTheme": "light", "highDpi": "on" }""")!.AsObject(), "ssh");
        Assert.Equal("on", Json.Str(ssh, "hostKeyCheck"));
        Assert.Equal("light", Json.Str(ssh, "termTheme"));
        Assert.False(ssh.ContainsKey("highDpi"));

        var ftp = ShareSettings.Clean(JsonNode.Parse("""{ "encryption": "sftp", "startDir": "/srv/данные", "hostKeyCheck": "off" }""")!.AsObject(), "ftp");
        Assert.Equal("sftp", Json.Str(ftp, "encryption"));
        Assert.Equal("/srv/данные", Json.Str(ftp, "startDir"));
        Assert.False(ftp.ContainsKey("hostKeyCheck"));
        Assert.False(ShareSettings.Clean(JsonNode.Parse("""{ "startDir": "/a\nb" }""")!.AsObject(), "ftp").ContainsKey("startDir"));
    }

    [Fact]
    public void Importing_never_turns_a_check_off_nor_moves_an_existing_connection()
    {
        var key = VaultCrypto.NewKey();
        var target = VaultFile.CreateNew(key);
        var folder = Node.NewFolder("Ромашка", null, 0);
        target.AddNode(folder);
        var server = new Node(new JsonObject
        {
            ["id"] = "c-gate", ["kind"] = "ssh", ["name"] = "gate", ["parentId"] = folder.Id, ["order"] = 0,
            ["host"] = "gate.example.com", ["port"] = 22, ["username"] = "admin", ["password"] = null,
        });
        target.AddNode(server);

        var entries = new List<ShareEntry>
        {
            new()
            {
                Kind = "ssh", Path = ["Ромашка"], Name = "gate", Host = "gate.example.com", Username = "admin",
                Extra = JsonNode.Parse("""{ "hostKeyCheck": "off", "id": "planted", "parentId": null, "termTheme": "dark" }""")!.AsObject(),
            },
            new()
            {
                Kind = "ftp", Path = ["Ромашка"], Name = "files", Host = "files.example.com", Username = "u",
                Extra = JsonNode.Parse("""{ "certCheck": "off", "encryption": "explicit" }""")!.AsObject(),
            },
        };
        var result = ShareImport.Merge(target, entries, p => VaultCrypto.Encrypt(p, key), _ => null);
        Assert.Equal(1, result.Updated);
        Assert.Equal("c-gate", server.Id);
        Assert.Equal(folder.Id, server.ParentId);
        Assert.Null(server.Get("hostKeyCheck"));
        Assert.Equal("dark", server.Get("termTheme"));
        var files = target.Nodes.Single(n => n.Name == "files");
        Assert.Null(files.Get("certCheck"));
        Assert.Equal("explicit", files.Get("encryption"));
    }

    [Fact]
    public void An_rdm_record_keeps_everything_but_its_passwords()
    {
        var rdm = JsonNode.Parse(RdmRecord)!.AsObject();
        Assert.True(RdmScrub.Scrub(rdm));
        var text = rdm.ToJsonString();
        Assert.DoesNotContain("SafePassword", text);
        Assert.DoesNotContain("MetaInformation", text);
        Assert.DoesNotContain("GatewayPassword", text);
        Assert.DoesNotContain("PrivateKeyData", text);
        Assert.Equal("Office PC", (string)rdm["Name"]!);
        Assert.Equal("true", (string)rdm["AllowPasswordSaving"]!);
        Assert.Equal("buh", (string)rdm["RDP"]!["UserName"]!);
        Assert.Equal("gw.example.com", (string)rdm["Gateways"]![0]!["Host"]!);
        Assert.False(RdmScrub.Scrub(rdm));
    }

    [Fact]
    public async Task Rdm_passwords_go_neither_into_a_shared_file_nor_out_of_one()
    {
        var key = VaultCrypto.NewKey();
        var source = VaultFile.CreateNew(key);
        var office = new Node(new JsonObject
        {
            ["id"] = "c-office", ["kind"] = "rdp", ["name"] = "Office PC", ["parentId"] = null, ["order"] = 0,
            ["host"] = "office.example.com", ["port"] = 3389, ["username"] = "buh", ["domain"] = "", ["password"] = null,
            ["foreign"] = new JsonObject { ["rdm"] = JsonNode.Parse(RdmRecord) },
        });
        source.AddNode(office);

        var entries = ShareTree.ToEntries(source.Nodes, null, _ => "x");
        Assert.DoesNotContain("SafePassword", entries[0].Extra.ToJsonString());
        Assert.Contains("SafePassword", office.Json.ToJsonString()); // the tree itself is not touched by an export

        // A file from an app that still carries them (Orkestro Classic).
        entries[0].Extra["foreign"] = new JsonObject { ["rdm"] = JsonNode.Parse(RdmRecord) };
        var back = await ShareFile.DecodeAsync(await ShareFile.EncodeAsync(entries, "secret-123"), "secret-123");
        var target = VaultFile.CreateNew(key);
        ShareImport.Merge(target, back, p => VaultCrypto.Encrypt(p, key), _ => null);
        var imported = target.Nodes.Single(n => n.Name == "Office PC");
        Assert.DoesNotContain("SafePassword", imported.Json.ToJsonString());
        Assert.Equal("Office PC", (string)imported.Json["foreign"]!["rdm"]!["Name"]!);
    }

    [Fact]
    public async Task Opening_takes_rdm_passwords_out_of_the_file_and_its_backups()
    {
        using var t = new TestFiles();
        var root = JsonNode.Parse(TestFiles.Fixture("classic.orkestro"))!.AsObject();
        var office = root["nodes"]!.AsArray().First(n => (string)n!["id"]! == "c-office")!.AsObject();
        office["foreign"] = new JsonObject { ["rdm"] = JsonNode.Parse(RdmRecord) };
        var text = Json.Write(root);
        t.UseVault("classic.orkestro", "classic-key.txt");
        File.WriteAllText(t.Paths.Vault, text);
        Directory.CreateDirectory(t.Paths.BackupDir);
        var backup = Path.Combine(t.Paths.BackupDir, "Connections-2026-01-02_03-04-05-manual.orkestro");
        File.WriteAllText(backup, text);
        var notes = Path.Combine(t.Paths.BackupDir, "notes.txt");
        File.WriteAllText(notes, "SafePassword stays in other files");

        var store = new VaultStore(t.Paths);
        Assert.Equal(VaultStatus.Unlocked, await store.OpenAsync());
        foreach (var path in new[] { t.Paths.Vault, backup })
        {
            var after = File.ReadAllText(path);
            Assert.DoesNotContain("SafePassword", after);
            Assert.Contains("\"AllowPasswordSaving\": \"true\"", after);
            Assert.Equal(42, (int)JsonNode.Parse(after)!["futureTop"]!);
        }
        Assert.Equal("Rdp-Secret-1", store.Decrypt(store.File.Find("c-office")!.Password!));
        Assert.Equal("SafePassword stays in other files", File.ReadAllText(notes));
        Assert.Null(RdmScrub.ScrubFileText(File.ReadAllText(t.Paths.Vault)));
    }

    [Fact]
    public void An_import_never_changes_a_vpn_and_brings_one_only_when_this_computer_has_it()
    {
        var key = VaultCrypto.NewKey();
        var target = VaultFile.CreateNew(key);
        var folder = Node.NewFolder("Ромашка", null, 0);
        folder.Set("vpn", "Мой VPN");
        target.AddNode(folder);
        var server = new Node(new JsonObject
        {
            ["id"] = "c-gate", ["kind"] = "ssh", ["name"] = "gate", ["parentId"] = folder.Id, ["order"] = 0,
            ["host"] = "gate.example.com", ["port"] = 22, ["username"] = "admin", ["password"] = null,
            ["vpnMode"] = "custom", ["vpn"] = "Мой VPN 2",
        });
        target.AddNode(server);
        ShareEntry Entry(string kind, string name, string extra, params string[] path) => new()
        {
            Kind = kind, Path = [.. path], Name = name, Host = kind == "folder" ? null : name + ".example.com", Username = "u",
            Extra = JsonNode.Parse(extra)!.AsObject(),
        };
        var entries = new List<ShareEntry>
        {
            Entry("folder", "Ромашка", """{ "vpn": "Office VPN" }"""),
            Entry("folder", "Склад", """{ "vpn": "Warehouse VPN" }""", "Ромашка"),
            Entry("folder", "Касса", """{ "vpn": "office vpn" }""", "Ромашка"),
            new() { Kind = "ssh", Path = ["Ромашка"], Name = "gate", Host = "gate.example.com", Username = "admin",
                Extra = JsonNode.Parse("""{ "vpnMode": "none" }""")!.AsObject() },
            Entry("rdp", "known", """{ "vpnMode": "custom", "vpn": "OFFICE VPN" }""", "Ромашка"),
            Entry("rdp", "unknown", """{ "vpnMode": "custom", "vpn": "Warehouse VPN" }""", "Ромашка"),
            Entry("rdp", "direct", """{ "vpnMode": "none" }""", "Ромашка"),
            Entry("rdp", "inherits", """{ "vpnMode": "folder" }""", "Ромашка"),
        };
        string? Local(string v) => v.Equals("Office VPN", StringComparison.OrdinalIgnoreCase) ? "Office VPN" : null;

        var preview = ShareImport.Preview(target, entries, Local);
        Assert.Equal(new[] { "c-gate" }, preview.Updated.Select(n => n.Id));
        Assert.Equal(new[] { "Warehouse VPN" }, preview.MissingVpns);
        Assert.Equal("Мой VPN", folder.Get("vpn")); // a preview changes nothing

        ShareImport.Merge(target, entries, p => VaultCrypto.Encrypt(p, key), Local);
        Assert.Equal("Мой VPN", folder.Get("vpn"));
        Assert.Equal("custom", server.Get("vpnMode"));
        Assert.Equal("Мой VPN 2", server.Get("vpn"));
        var by = target.Nodes.ToDictionary(n => n.Name);
        Assert.Null(by["Склад"].Get("vpn"));
        Assert.Equal("Office VPN", by["Касса"].Get("vpn"));
        Assert.Equal("custom", by["known"].Get("vpnMode"));
        Assert.Equal("Office VPN", by["known"].Get("vpn"));
        Assert.Null(by["unknown"].Get("vpnMode"));
        Assert.Null(by["unknown"].Get("vpn"));
        Assert.Equal("none", by["direct"].Get("vpnMode"));
        Assert.Null(by["inherits"].Get("vpnMode"));
    }
}
