using System.Text.Json.Nodes;
using Orkestro.Core.Model;
using Orkestro.Core.Share;
using Orkestro.Core.Vault;

namespace Orkestro.Core.Tests;

public class ShareTests
{
    [Fact]
    public async Task Reads_a_share_file_from_orkestro_classic()
    {
        var text = TestFiles.Fixture("classic.orkestro-share");
        Assert.True(ShareFile.IsShareFile(text));
        var entries = await ShareFile.DecodeAsync(text, "Share-Pass-5");
        Assert.Equal(4, entries.Count);
        var office = entries.Single(e => e.Name == "Office PC");
        Assert.Equal("rdp", office.Kind);
        Assert.Equal(new[] { "Acme Labs" }, office.Path);
        Assert.Equal("Rdp-Secret-1", office.Password);
        Assert.Equal("on", Json.Str(office.Extra, "highDpi"));
    }

    [Fact]
    public async Task A_wrong_password_is_reported()
    {
        await Assert.ThrowsAsync<WrongSharePasswordException>(() => ShareFile.DecodeAsync(TestFiles.Fixture("classic.orkestro-share"), "wrong"));
        Assert.False(ShareFile.IsShareFile(TestFiles.Fixture("classic.orkestro")));
        Assert.False(ShareFile.IsShareFile("not json"));
    }

    [Fact]
    public async Task Export_then_import_into_another_file()
    {
        var key = Convert.FromBase64String(TestFiles.Fixture("classic-key.txt"));
        var source = VaultFile.Parse(TestFiles.Fixture("classic.orkestro"));
        var entries = ShareTree.ToEntries(source.Nodes, null, s => VaultCrypto.Decrypt(s, key));
        Assert.Equal(5, entries.Count);
        Assert.Equal("folder", entries[0].Kind);
        Assert.Equal("Acme Labs", entries[0].Name);
        var web = entries.Single(e => e.Name == "web-01");
        Assert.Equal(new[] { "Acme Labs", "Склад Север" }, web.Path);
        Assert.Equal("Ssh-Secret-2", web.Password);
        Assert.Equal("light", Json.Str(web.Extra, "termTheme"));
        Assert.False(web.Extra.ContainsKey("id"));

        var text = await ShareFile.EncodeAsync(entries, "secret-123");
        var back = await ShareFile.DecodeAsync(text, "secret-123");

        var targetKey = VaultCrypto.NewKey();
        var target = VaultFile.CreateNew(targetKey);
        var result = ShareImport.Merge(target, back, p => VaultCrypto.Encrypt(p, targetKey), v => v == "Example VPN" ? v : null);
        Assert.Equal(2, result.Folders);
        Assert.Equal(1, result.Rdp);
        Assert.Equal(1, result.Ssh);
        Assert.Equal(1, result.Ftp);
        Assert.Equal(2, result.PasswordsImported);
        var imported = target.Nodes.Single(n => n.Name == "web-01");
        Assert.Equal("Ssh-Secret-2", VaultCrypto.Decrypt(imported.Password!, targetKey));
        Assert.Equal(2222, imported.Port);
        Assert.Equal("Склад Север", target.Find(imported.ParentId!)!.Name);
        Assert.Equal("Example VPN", target.Find(imported.ParentId!)!.Get("vpn"));
    }

    [Fact]
    public async Task Importing_again_updates_instead_of_duplicating()
    {
        var entries = await ShareFile.DecodeAsync(TestFiles.Fixture("classic.orkestro-share"), "Share-Pass-5");
        var key = VaultCrypto.NewKey();
        var target = VaultFile.CreateNew(key);
        ShareImport.Merge(target, entries, p => VaultCrypto.Encrypt(p, key), _ => null);
        var count = target.Nodes.Count;
        entries.Single(e => e.Name == "Office PC").Username = "operator";
        var second = ShareImport.Merge(target, entries, p => VaultCrypto.Encrypt(p, key), _ => null);
        Assert.Equal(count, target.Nodes.Count);
        Assert.Equal(0, second.Folders);
        Assert.Equal(2, second.Updated);
        Assert.Equal("operator", target.Nodes.Single(n => n.Name == "Office PC").Username);
    }

    [Fact]
    public void Exporting_a_folder_starts_the_paths_at_it()
    {
        var file = VaultFile.Parse(TestFiles.Fixture("classic.orkestro"));
        var entries = ShareTree.ToEntries(file.Nodes, new HashSet<string> { "f-north" }, _ => "x");
        Assert.Equal(2, entries.Count);
        Assert.Equal("Склад Север", entries[0].Name);
        Assert.Empty(entries[0].Path);
        Assert.Equal(new[] { "Склад Север" }, entries[1].Path);
    }

    [Fact]
    public async Task A_folders_no_vpn_travels_in_a_share_file()
    {
        var key = VaultCrypto.NewKey();
        var source = VaultFile.CreateNew(key);
        var company = Node.NewFolder("Ромашка", null, 0);
        company.Set("vpn", "Ромашка VPN");
        var local = Node.NewFolder("Склад", company.Id, 0);
        local.Set("vpnMode", "none");
        source.AddNode(company);
        source.AddNode(local);

        var entries = ShareTree.ToEntries(source.Nodes, null, _ => "x");
        var localEntry = entries.Single(e => e.Name == "Склад");
        Assert.Equal("none", Json.Str(localEntry.Extra, "vpnMode"));
        Assert.False(localEntry.Extra.ContainsKey("vpn"));

        var back = await ShareFile.DecodeAsync(await ShareFile.EncodeAsync(entries, "secret-123"), "secret-123");
        // New folders: the VPN when this computer has it ("ромашка vpn": spelt as Windows has it), "no VPN" as it is.
        var fresh = VaultFile.CreateNew(key);
        ShareImport.Merge(fresh, back, p => VaultCrypto.Encrypt(p, key), v => v.Equals("ромашка vpn", StringComparison.OrdinalIgnoreCase) ? "ромашка vpn" : null);
        Assert.Equal("ромашка vpn", fresh.Nodes.Single(n => n.Name == "Ромашка").Get("vpn"));
        Assert.Equal("none", fresh.Nodes.Single(n => n.Name == "Склад").Get("vpnMode"));

        // Folders already there: their VPN is never changed by an import (owner, 0.64).
        var target = VaultFile.CreateNew(key);
        var old = Node.NewFolder("Ромашка", null, 0);
        target.AddNode(old);
        var oldLocal = Node.NewFolder("Склад", old.Id, 0);
        oldLocal.Set("vpn", "Старый VPN");
        target.AddNode(oldLocal);
        ShareImport.Merge(target, back, p => VaultCrypto.Encrypt(p, key), v => v);
        Assert.Null(oldLocal.Get("vpnMode"));
        Assert.Equal("Старый VPN", oldLocal.Get("vpn"));
        Assert.Null(old.Get("vpn"));
    }

    [Fact]
    public void A_folder_in_a_share_file_keeps_only_no_vpn()
    {
        var entry = ShareEntry.FromJson(JsonNode.Parse("""
            { "kind": "folder", "path": [], "name": "Склад", "extra": { "vpnMode": "custom", "vpn": "Ромашка VPN" } }
            """))!;
        Assert.False(entry.Extra.ContainsKey("vpnMode"));
        Assert.Equal("Ромашка VPN", Json.Str(entry.Extra, "vpn"));
        var none = ShareEntry.FromJson(JsonNode.Parse("""
            { "kind": "folder", "path": [], "name": "Склад", "extra": { "vpnMode": "none", "vpn": "Ромашка VPN" } }
            """))!;
        Assert.Equal("none", Json.Str(none.Extra, "vpnMode"));
        Assert.False(none.Extra.ContainsKey("vpn"));
        var server = ShareEntry.FromJson(JsonNode.Parse("""
            { "kind": "rdp", "path": [], "name": "Сервер", "extra": { "vpnMode": "custom", "vpn": "Ромашка VPN" } }
            """))!;
        Assert.Equal("custom", Json.Str(server.Extra, "vpnMode"));
    }

    [Fact]
    public void Import_into_a_chosen_folder()
    {
        var key = VaultCrypto.NewKey();
        var target = VaultFile.CreateNew(key);
        var folder = Node.NewFolder("Imported", null, 0);
        target.AddNode(folder);
        ShareImport.Merge(target, [new ShareEntry { Kind = "ssh", Name = "box", Host = "box.example.test" }], p => VaultCrypto.Encrypt(p, key), _ => null, folder.Id);
        var box = target.Nodes.Single(n => n.Name == "box");
        Assert.Equal(folder.Id, box.ParentId);
        Assert.Equal(22, box.Port);
        Assert.Null(box.Password);
    }
}
