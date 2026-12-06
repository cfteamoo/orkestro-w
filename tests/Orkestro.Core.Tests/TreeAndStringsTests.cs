using System.Text.RegularExpressions;
using Orkestro.Core.Localization;
using Orkestro.Core.Model;
using Orkestro.Core.Vault;

namespace Orkestro.Core.Tests;

public class TreeTests
{
    private static List<Node> Sample()
    {
        var file = VaultFile.CreateNew(VaultCrypto.NewKey());
        file.AddNode(Node.NewConnection(NodeKind.Ssh, "pc-10", null, 0));
        file.AddNode(Node.NewConnection(NodeKind.Rdp, "pc-2", null, 1));
        file.AddNode(Node.NewFolder("Zeta", null, 2));
        file.AddNode(Node.NewConnection(NodeKind.Rdp, "PC-1", null, 3));
        return file.Nodes;
    }

    [Fact]
    public void Az_puts_folders_first_then_names_as_people_read_them()
    {
        var names = Tree.ChildrenOf(Sample(), null, "az").Select(n => n.Name).ToList();
        Assert.Equal(new[] { "Zeta", "PC-1", "pc-2", "pc-10" }, names);
    }

    [Fact]
    public void Manual_keeps_the_order()
    {
        var names = Tree.ChildrenOf(Sample(), null, "manual").Select(n => n.Name).ToList();
        Assert.Equal(new[] { "pc-10", "pc-2", "Zeta", "PC-1" }, names);
    }

    [Fact]
    public void A_folder_cannot_go_into_itself_or_below_itself()
    {
        var file = VaultFile.CreateNew(VaultCrypto.NewKey());
        var a = Node.NewFolder("A", null, 0);
        file.AddNode(a);
        var b = Node.NewFolder("B", a.Id, 0);
        file.AddNode(b);
        var c = Node.NewConnection(NodeKind.Ssh, "c", b.Id, 0);
        file.AddNode(c);
        var nodes = file.Nodes;
        Assert.False(Tree.CanMove(nodes, a.Id, a.Id));
        Assert.False(Tree.CanMove(nodes, a.Id, b.Id));
        Assert.False(Tree.CanMove(nodes, b.Id, c.Id));
        Assert.True(Tree.CanMove(nodes, b.Id, null));
        Assert.True(Tree.CanMove(nodes, c.Id, a.Id));
        Assert.True(Tree.DescendantIds(nodes, a.Id).SetEquals(new[] { b.Id, c.Id }));
        Assert.Equal(new[] { "A", "B", "c" }, Tree.Ancestry(nodes, c.Id).Select(n => n.Name).ToList());
    }

    [Fact]
    public void Search_finds_by_name_address_and_user()
    {
        var nodes = Sample();
        nodes[0].Host = "web.example.test";
        nodes[1].Username = "operator";
        Assert.Single(Tree.Search(nodes, "WEB.example"));
        Assert.Single(Tree.Search(nodes, "operator"));
        Assert.Empty(Tree.Search(nodes, "   "));
    }

    [Fact]
    public void Settings_override_follows_the_folders()
    {
        var file = VaultFile.CreateNew(VaultCrypto.NewKey());
        var folder = Node.NewFolder("F", null, 0);
        folder.Set("gfx", "classic");
        file.AddNode(folder);
        var c = Node.NewConnection(NodeKind.Rdp, "c", folder.Id, 0);
        file.AddNode(c);
        Assert.Equal("classic", Tree.ResolveInherited(file.Nodes, c.Id, "gfx", "auto"));
        c.Set("gfx", "noh264");
        Assert.Equal("noh264", Tree.ResolveInherited(file.Nodes, c.Id, "gfx", "auto"));
    }
}

public class StringsTests
{
    private static readonly Regex Placeholder = new(@"\{(\d+)\}");

    private static string BaseKey(string key) => Regex.Replace(key, "_(one|few|many|other)$", "");

    [Fact]
    public void English_and_russian_have_the_same_strings()
    {
        var en = Strings.Table("en").Keys.Select(BaseKey).ToHashSet();
        var ru = Strings.Table("ru").Keys.Select(BaseKey).ToHashSet();
        Assert.Empty(en.Except(ru));
        Assert.Empty(ru.Except(en));
        Assert.All(Strings.Table("en").Concat(Strings.Table("ru")), p => Assert.False(string.IsNullOrWhiteSpace(p.Value), p.Key));
    }

    [Fact]
    public void Plurals_have_every_form()
    {
        foreach (var key in Strings.Table("en").Keys.Where(k => k.EndsWith("_one")).Select(BaseKey))
        {
            Assert.True(Strings.Table("en").ContainsKey(key + "_other"), key);
            Assert.True(Strings.Table("ru").ContainsKey(key + "_few"), key);
            Assert.True(Strings.Table("ru").ContainsKey(key + "_many"), key);
        }
    }

    [Fact]
    public void Placeholders_match_between_languages()
    {
        foreach (var (key, en) in Strings.Table("en"))
        {
            var ruKey = Strings.Table("ru").ContainsKey(key) ? key : BaseKey(key) + "_many";
            var ru = Strings.Table("ru")[ruKey];
            var a = Placeholder.Matches(en).Select(m => m.Value).ToHashSet();
            var b = Placeholder.Matches(ru).Select(m => m.Value).ToHashSet();
            Assert.True(a.SetEquals(b), $"{key}: [{string.Join(",", a)}] vs [{string.Join(",", b)}]");
        }
    }

    [Fact]
    public void Russian_plural_forms()
    {
        Assert.Equal("one", Strings.PluralForm("ru", 1));
        Assert.Equal("one", Strings.PluralForm("ru", 21));
        Assert.Equal("few", Strings.PluralForm("ru", 3));
        Assert.Equal("many", Strings.PluralForm("ru", 11));
        Assert.Equal("many", Strings.PluralForm("ru", 25));
        Assert.Equal("other", Strings.PluralForm("en", 0));
    }

    /// <summary>Every key the app asks for exists (L.T / L.F / L.P in src\Orkestro).</summary>
    [Fact]
    public void Every_string_the_app_uses_exists()
    {
        var src = Path.Combine(TestFiles.RepoRoot(), "src", "Orkestro");
        var used = new HashSet<string>();
        foreach (var file in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories))
        {
            foreach (Match m in Regex.Matches(File.ReadAllText(file), @"L\.[TFP]\(""([A-Za-z_]+)"""))
                used.Add(m.Groups[1].Value);
        }
        Assert.NotEmpty(used);
        foreach (var lang in Strings.Languages)
        {
            var bases = Strings.Table(lang).Keys.Select(BaseKey).ToHashSet();
            var missing = used.Where(k => !bases.Contains(k)).ToList();
            Assert.True(missing.Count == 0, $"{lang}: {string.Join(", ", missing)}");
        }
    }

    [Fact]
    public void Formats_work()
    {
        Strings.Language = "ru";
        Assert.Equal("Удалить папку «A»?", Strings.Format("Tree_ConfirmDeleteFolder", "A"));
        Assert.Contains("3", Strings.Plural("Tree_DeleteInside", 3));
        Strings.Language = "en";
        Assert.Equal("Delete the folder “A”?", Strings.Format("Tree_ConfirmDeleteFolder", "A"));
    }
}
