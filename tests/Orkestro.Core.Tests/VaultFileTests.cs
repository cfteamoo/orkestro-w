using System.Text.Json.Nodes;
using Orkestro.Core.Model;
using Orkestro.Core.Vault;

namespace Orkestro.Core.Tests;

public class VaultFileTests
{
    [Fact]
    public void Reads_a_file_written_by_orkestro_classic()
    {
        var file = VaultFile.Parse(TestFiles.Fixture("classic.orkestro"));
        Assert.Null(file.Kdf);
        Assert.Equal(5, file.Nodes.Count);
        var office = file.Find("c-office")!;
        Assert.Equal(NodeKind.Rdp, office.Kind);
        Assert.Equal("pc-07.example.test", office.Host);
        Assert.Equal(3389, office.Port);
        Assert.Equal("EXAMPLE", office.Domain);
        Assert.Equal("off", office.Get("nla"));
        Assert.Equal(125, office.GetInt("zoom"));
        Assert.True(office.GetBool("console"));
        Assert.Equal("Склад Север", file.Find("f-north")!.Name);
        Assert.True(file.Find("f-north")!.Collapsed);
        Assert.Equal("ru", file.Settings.Language);
        Assert.Equal("manual", file.Settings.Sort);
        Assert.Equal(5, file.Settings.BackupKeep);
        // Missing settings read as Classic's defaults.
        Assert.Equal("dark", file.Settings.TerminalTheme);
        Assert.True(file.Settings.RdpNla);
        Assert.Equal("off", file.Settings.RdpSound);
    }

    [Fact]
    public void Saving_keeps_every_field_it_does_not_know()
    {
        var file = VaultFile.Parse(TestFiles.Fixture("classic.orkestro"));
        file.Find("c-web")!.Name = "web-02";
        var again = JsonNode.Parse(file.Serialize())!.AsObject();
        Assert.Equal(42, (int)again["futureTop"]!);
        Assert.True((bool)again["settings"]!["futureSetting"]!["nested"]!);
        var office = again["nodes"]!.AsArray().First(n => (string)n!["id"]! == "c-office")!;
        Assert.Equal("on", (string)office["perf"]!["font"]!);
        Assert.Equal("Office PC", (string)office["foreign"]!["rdm"]!["Name"]!);
        Assert.Equal("web-02", (string)again["nodes"]!.AsArray().First(n => (string)n!["id"]! == "c-web")!["name"]!);
    }

    [Fact]
    public void Writes_like_classic_two_spaces_and_letters_as_they_are()
    {
        var file = VaultFile.Parse(TestFiles.Fixture("classic.orkestro"));
        var text = file.Serialize();
        Assert.Contains("\n  \"app\": \"orkestro\"", text);
        Assert.Contains("Склад Север", text);
    }

    [Fact]
    public void A_newer_format_is_refused()
    {
        var text = TestFiles.Fixture("classic.orkestro").Replace("\"schema\": 2", "\"schema\": 3");
        var e = Assert.Throws<VaultFormatException>(() => VaultFile.Parse(text));
        Assert.Equal("Vault_NewerSchema", e.Key);
    }

    [Theory]
    [InlineData("not json", "Vault_DamagedJson")]
    [InlineData("[1, 2]", "Vault_Damaged")]
    [InlineData("{\"app\": \"other\", \"schema\": 2}", "Vault_NotOrkestro")]
    [InlineData("{\"app\": \"orkestro\", \"schema\": 2}", "Vault_Damaged")]
    public void Damaged_files_are_reported(string text, string key)
    {
        var e = Assert.Throws<VaultFormatException>(() => VaultFile.Parse(text));
        Assert.Equal(key, e.Key);
    }

    [Fact]
    public void The_language_can_be_read_before_unlocking()
    {
        using var t = new TestFiles();
        t.UseVault("classic-master.orkestro");
        Assert.Equal("en", VaultFile.TryReadLanguage(t.Paths.Vault));
        t.UseVault("classic.orkestro");
        Assert.Equal("ru", VaultFile.TryReadLanguage(t.Paths.Vault));
        Assert.Null(VaultFile.TryReadLanguage(Path.Combine(t.Root, "missing.orkestro")));
    }
}
