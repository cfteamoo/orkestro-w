using System.Text;
using System.Text.Json.Nodes;
using Orkestro.Core.Docs;

namespace Orkestro.Core.Tests;

/// <summary>Settings → General → Documentation (1.14): finding a server's file by its password, then by its address.</summary>
public sealed class DocSearchTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "orkestro-docs-" + Guid.NewGuid().ToString("N"));

    public DocSearchTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, true);
        }
        catch (Exception)
        {
            // A temp folder.
        }
    }

    private static readonly string[] TxtMd = ["txt", "md"];

    private string Write(string relative, string text, DateTime? modified = null) => WriteBytes(relative, Encoding.UTF8.GetBytes(text), modified);

    private string WriteBytes(string relative, byte[] bytes, DateTime? modified = null)
    {
        var path = Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
        if (modified is { } m) File.SetLastWriteTimeUtc(path, m);
        return path;
    }

    /// <summary>A link to a folder: a junction on Windows (a symbolic link needs a right there that not every user has).</summary>
    private static void Link(string path, string target)
    {
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(path, target);
            return;
        }
        var start = new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{path}\" \"{target}\"") { UseShellExecute = false, RedirectStandardOutput = true };
        using var p = System.Diagnostics.Process.Start(start)!;
        p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
    }

    private DocSearchResult Find(string? password, string address, IReadOnlyList<string>? types = null, params string[] folders) =>
        DocSearch.Search(folders.Length > 0 ? folders : [_root], types ?? TxtMd, password, address);

    private static string[] Names(DocSearchResult r) => r.Files.Select(f => Path.GetFileName(f.Path)).ToArray();

    [Theory]
    [InlineData("Ab#1@x$9%\\\"*")]
    [InlineData("pass word 42")]
    public void A_password_with_any_characters_is_found_exactly(string password)
    {
        Write("alpha.txt", $"host: example-host\nlogin: admin\npassword: {password}\n");
        Write("beta.txt", "password: something else\n");
        var r = Find(password, "");
        Assert.Equal(new[] { "alpha.txt" }, Names(r));
        Assert.True(r.OpenAtOnce);
        Assert.Equal(DocMatch.PasswordOnly, r.Files[0].Match);
    }

    [Fact]
    public void A_password_that_begins_other_passwords_finds_them_all_and_the_address_narrows()
    {
        Write("one.txt", "Secret12 for 10.0.0.1");
        Write("two.txt", "Secret123 for 10.0.0.2");
        var r = Find("Secret12", "10.0.0.1");
        Assert.Equal(new[] { "one.txt" }, Names(r));
        Assert.Equal(DocMatch.PasswordAndAddress, r.Files[0].Match);
        Assert.True(r.OpenAtOnce);
    }

    [Fact]
    public void An_address_is_a_whole_value()
    {
        Assert.True(DocSearch.HasAddress("server 10.0.0.1, port 22", "10.0.0.1"));
        Assert.False(DocSearch.HasAddress("server 10.0.0.15", "10.0.0.1"));
        Assert.False(DocSearch.HasAddress("srv10.example.test", "srv1"));
        Assert.True(DocSearch.HasAddress("SRV-APP01 is down", "srv-app01"));
        Assert.True(DocSearch.HasAddress("Сервер:srv-app01", "srv-app01"));
        Assert.False(DocSearch.HasAddress("anything", ""));
    }

    [Fact]
    public void The_address_is_also_found_in_folder_and_file_names()
    {
        Write("Servers/10.0.0.21/notes.txt", "login: admin");
        Write("Servers/10.0.0.215/notes.txt", "login: admin");
        Write("srv-app01.md", "nothing here");
        var byFolder = Find(null, "10.0.0.21");
        Assert.Single(byFolder.Files);
        Assert.Contains("10.0.0.21" + Path.DirectorySeparatorChar, byFolder.Files[0].Path);
        Assert.Equal(DocMatch.Address, byFolder.Files[0].Match);
        Assert.Equal(new[] { "srv-app01.md" }, Names(Find(null, "SRV-APP01")));
    }

    [Fact]
    public void Files_with_both_win_over_the_others()
    {
        Write("both.txt", "10.0.0.5 Pa55");
        Write("pw.txt", "Pa55");
        Write("addr.txt", "10.0.0.5");
        var r = Find("Pa55", "10.0.0.5");
        Assert.Equal(new[] { "both.txt" }, Names(r));
        Assert.True(r.OpenAtOnce);
    }

    [Fact]
    public void One_password_for_several_servers_lists_them_password_first_then_address()
    {
        var old = new DateTime(2024, 5, 1, 0, 0, 0, DateTimeKind.Utc);
        var recent = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        Write("shared-a.txt", "Common#Pass", old);
        Write("shared-b.txt", "Common#Pass", recent);
        Write("host.txt", "srv-db02", recent);
        var r = Find("Common#Pass", "srv-db02");
        Assert.Equal(new[] { "shared-b.txt", "shared-a.txt", "host.txt" }, Names(r));
        Assert.False(r.OpenAtOnce);
        Assert.Equal(new[] { DocMatch.PasswordOnly, DocMatch.PasswordOnly, DocMatch.Address }, r.Files.Select(f => f.Match).ToArray());
    }

    [Fact]
    public void A_lone_password_only_file_with_address_files_is_a_list_and_alone_opens_at_once()
    {
        Write("pw.txt", "Only#Pw");
        Write("addr.txt", "srv-web03");
        var r = Find("Only#Pw", "srv-web03");
        Assert.Equal(new[] { "pw.txt", "addr.txt" }, Names(r));
        Assert.False(r.OpenAtOnce);
        File.Delete(Path.Combine(_root, "addr.txt"));
        Assert.True(Find("Only#Pw", "srv-web03").OpenAtOnce);
    }

    [Fact]
    public void Without_a_saved_password_the_address_decides()
    {
        Write("a.txt", "srv-mail01");
        Write("b.txt", "srv-mail01 again");
        var r = Find(null, "srv-mail01");
        Assert.Equal(2, r.Files.Count);
        Assert.False(r.OpenAtOnce);
        Assert.Empty(Find("", "nothing-like-it").Files);
    }

    [Fact]
    public void Encodings_utf8_utf16_with_and_without_mark_and_1251()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        const string text = "Сервер srv-ru01, пароль: Пароль№1";
        WriteBytes("utf8.txt", Encoding.UTF8.GetBytes(text));
        WriteBytes("utf8bom.txt", [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text)]);
        WriteBytes("le-mark.txt", [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(text)]);
        WriteBytes("le.txt", Encoding.Unicode.GetBytes(text));
        WriteBytes("be-mark.txt", [.. Encoding.BigEndianUnicode.GetPreamble(), .. Encoding.BigEndianUnicode.GetBytes(text)]);
        WriteBytes("be.txt", Encoding.BigEndianUnicode.GetBytes(text));
        WriteBytes("cp1251.txt", Encoding.GetEncoding(1251).GetBytes(text));
        var r = Find("Пароль№1", "srv-ru01");
        Assert.Equal(7, r.Files.Count);
        Assert.All(r.Files, f => Assert.Equal(DocMatch.PasswordAndAddress, f.Match));
    }

    [Fact]
    public void Several_folders_a_folder_twice_one_inside_another_and_a_missing_one()
    {
        Write("first/a.txt", "srv-x1");
        Write("second/inner/b.txt", "srv-x1");
        var first = Path.Combine(_root, "first");
        var second = Path.Combine(_root, "second");
        var inner = Path.Combine(second, "inner");
        var r = Find(null, "srv-x1", null, first, second, second + Path.DirectorySeparatorChar, inner, Path.Combine(_root, "missing"));
        Assert.Equal(new[] { "a.txt", "b.txt" }, Names(r).Order().ToArray());
        Assert.Equal(2, DocSearch.Roots([first, second, inner, second]).Count);
    }

    [Fact]
    public void Hidden_too_big_binary_and_not_text_files_are_left_out()
    {
        Write(".hidden.txt", "srv-y1");
        Write(".git/config.txt", "srv-y1");
        WriteBytes("big.txt", Encoding.ASCII.GetBytes("srv-y1 " + new string('x', (int)DocSearch.MaxSize)));
        WriteBytes("binary.txt", [0x73, 0x00, 0x00, 0x72, 0x76, 0x00, 0x01, 0x00, 0x00, 0x00]);
        Write("empty.txt", "");
        Write("report.pdf", "srv-y1");
        Write("ok.txt", "srv-y1");
        Assert.Equal(new[] { "ok.txt" }, Names(Find(null, "srv-y1", [])));
    }

    [Fact]
    public void Types_choose_the_files_and_empty_means_every_text_file()
    {
        Write("a.txt", "srv-z9");
        Write("b.log", "srv-z9");
        Write("c.conf", "srv-z9");
        Write("noext", "srv-z9");
        Write("d.docx", "srv-z9");
        Assert.Equal(new[] { "a.txt" }, Names(Find(null, "srv-z9")));
        Assert.Equal(new[] { "b.log", "c.conf" }, Names(Find(null, "srv-z9", ["log", "conf"])).Order().ToArray());
        Assert.Equal(new[] { "a.txt", "b.log", "c.conf", "noext" }, Names(Find(null, "srv-z9", [])).Order().ToArray());
    }

    [Theory]
    [InlineData(".txt, *.MD; log  txt", "txt, md, log")]
    [InlineData("  ", "")]
    [InlineData("conf", "conf")]
    public void The_types_setting_is_read_freely_and_kept_tidy(string typed, string kept)
    {
        Assert.Equal(kept, DocSearch.FormatTypes(DocSearch.ParseTypes(typed)));
        var s = new DocsSettings { Types = typed };
        Assert.Equal(kept, s.Types);
    }

    [Fact]
    public void Three_hundred_files_newest_first()
    {
        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        for (var i = 0; i < 300; i++) Write($"dir{i % 7}/file{i:000}.txt", $"host srv-many\n{i}", start.AddMinutes(i));
        var r = Find(null, "srv-many");
        Assert.Equal(300, r.Files.Count);
        Assert.Equal("file299.txt", Path.GetFileName(r.Files[0].Path));
        Assert.True(r.Files.Zip(r.Files.Skip(1)).All(p => p.First.ModifiedUtc >= p.Second.ModifiedUtc));
    }

    [Fact]
    public void Deep_and_uneven_folders_are_all_walked()
    {
        // Almost everything in one first-level folder, many levels down (1.14-beta2: every folder is a job).
        var deep = "one";
        for (var level = 0; level < 12; level++)
        {
            deep += $"/level{level}";
            for (var i = 0; i < 5; i++) Write($"{deep}/side{i}/note.txt", i == 0 && level == 11 ? "srv-deep7" : "nothing");
        }
        Write("one/.hidden/deeper/note.txt", "srv-deep7");
        Write("two/note.txt", "nothing");
        var r = Find(null, "srv-deep7");
        Assert.Single(r.Files);
        Assert.EndsWith(Path.Combine("level11", "side0", "note.txt"), r.Files[0].Path);
    }

    /// <summary>1.16: links back to a folder above gave each file many times, and two of them a search without an end.</summary>
    [Fact]
    public void Folders_linked_in_a_circle_are_walked_once()
    {
        Write("a/b/srv.txt", "host srv-loop");
        Link(Path.Combine(_root, "a", "up"), _root);
        Link(Path.Combine(_root, "a", "up2"), _root);
        Link(Path.Combine(_root, "a", "b", "self"), Path.Combine(_root, "a"));
        Link(Path.Combine(_root, "broken"), Path.Combine(_root, "not there"));
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var r = DocSearch.Search([_root], ["txt"], null, "srv-loop", limit.Token);
        Assert.Single(r.Files);
    }

    /// <summary>A link to a folder elsewhere is still followed, once however many links lead there.</summary>
    [Fact]
    public void A_link_to_a_folder_elsewhere_is_followed_once()
    {
        var inside = Path.Combine(_root, "docs");
        var elsewhere = Path.Combine(_root, "elsewhere");
        Directory.CreateDirectory(inside);
        Write("elsewhere/deep/srv.txt", "host srv-far");
        Write("elsewhere/note.txt", "host srv-far");
        Link(Path.Combine(inside, "one"), elsewhere);
        Link(Path.Combine(inside, "two"), Path.Combine(elsewhere, "deep"));
        Link(Path.Combine(elsewhere, "back"), inside);
        Assert.Equal(2, DocSearch.Search([inside], ["txt"], null, "srv-far").Files.Count);
        // The chosen folder is itself a link: the links in it lead back to it all the same.
        Link(Path.Combine(_root, "chosen"), elsewhere);
        Assert.Equal(2, DocSearch.Search([Path.Combine(_root, "chosen")], ["txt"], null, "srv-far").Files.Count);
    }

    [Fact]
    public void The_log_line_has_numbers_only()
    {
        Write("secret-name.txt", "Top#Secret srv-log1");
        var r = Find("Top#Secret", "srv-log1");
        Assert.DoesNotContain("Top#Secret", r.LogLine);
        Assert.DoesNotContain("secret-name", r.LogLine);
        Assert.DoesNotContain("srv-log1", r.LogLine);
        Assert.Matches(@"^docs: 1 found in \d+\.\d\d s$", r.LogLine);
    }

    [Fact]
    public void The_settings_out_of_the_box_and_kept_in_a_file()
    {
        var s = new DocsSettings();
        Assert.False(s.Enabled);
        Assert.Empty(s.Folders);
        Assert.Equal("txt, md", s.Types);
        s.Enabled = true;
        Assert.True(s.AddFolder(@"D:\Docs\Servers"));
        Assert.False(s.AddFolder(@"d:\docs\servers"));
        s.AddFolder(@"\\nas01\share\docs");
        s.Types = "";
        var file = Path.Combine(_root, "docs.json");
        s.Save(file);
        var back = DocsSettings.Load(file);
        Assert.True(back.Enabled);
        Assert.Equal(new[] { @"D:\Docs\Servers", @"\\nas01\share\docs" }, back.Folders);
        Assert.Equal("", back.Types);
        back.RemoveFolder(@"D:\Docs\Servers");
        Assert.Equal(new[] { @"\\nas01\share\docs" }, back.Folders);
        var json = new JsonObject { ["docsEnabled"] = true, ["somethingNew"] = 5 };
        var kept = new DocsSettings(json) { Types = "md" };
        Assert.Equal(5, (int?)json["somethingNew"]);
        Assert.True(kept.Enabled);
    }
}

/// <summary>"Copy Address" in the tree's menu (1.15): ":port" only when the port is not the usual one.</summary>
public class AddressToCopyTests
{
    [Theory]
    [InlineData("rdp", null, "10.0.0.5", null, "10.0.0.5")]
    [InlineData("rdp", null, " srv-app01 ", 3390, "srv-app01:3390")]
    [InlineData("rdp", null, "10.0.0.5", 3389, "10.0.0.5")]
    [InlineData("ssh", null, "srv-lin02", 2222, "srv-lin02:2222")]
    [InlineData("ssh", null, "srv-lin02", 22, "srv-lin02")]
    [InlineData("ftp", null, "ftp.example.test", 21, "ftp.example.test")]
    [InlineData("ftp", "implicit", "ftp.example.test", 990, "ftp.example.test")]
    [InlineData("ftp", "implicit", "ftp.example.test", 21, "ftp.example.test:21")]
    [InlineData("ftp", "sftp", "ftp.example.test", 22, "ftp.example.test")]
    [InlineData("rdp", null, "2001:db8::5", 3390, "[2001:db8::5]:3390")]
    [InlineData("rdp", null, "2001:db8::5", null, "2001:db8::5")]
    [InlineData("rdp", null, "", 3390, "")]
    public void The_port_only_when_it_is_not_the_usual_one(string kind, string? encryption, string host, int? port, string expected)
    {
        var json = new JsonObject { ["id"] = "c1", ["kind"] = kind, ["name"] = "Test", ["host"] = host };
        if (encryption is not null) json["encryption"] = encryption;
        if (port is not null) json["port"] = port;
        Assert.Equal(expected, new Orkestro.Core.Model.Node(json).AddressToCopy);
    }
}
