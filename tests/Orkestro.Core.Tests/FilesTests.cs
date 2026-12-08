using System.Globalization;
using Orkestro.Core.Files;
using Xunit;

namespace Orkestro.Core.Tests;

public class RemotePathTests
{
    [Theory]
    [InlineData("/var/www", "site", "/var/www/site")]
    [InlineData("/var/www/", "site", "/var/www/site")]
    [InlineData("/", "etc", "/etc")]
    [InlineData("", "notes.txt", "notes.txt")]
    [InlineData("/home", "/etc", "/etc")]
    [InlineData("/Общие папки", "Отчёт 2026.pdf", "/Общие папки/Отчёт 2026.pdf")]
    public void Combine(string dir, string name, string path) => Assert.Equal(path, RemotePath.Combine(dir, name));

    [Theory]
    [InlineData("/var/www/site", "/var/www")]
    [InlineData("/var/www/site/", "/var/www")]
    [InlineData("/var", "/")]
    [InlineData("/", "/")]
    [InlineData("docs/2026", "docs")]
    [InlineData("docs", "")]
    public void Parent(string path, string parent) => Assert.Equal(parent, RemotePath.Parent(path));

    [Theory]
    [InlineData("/var/www/index.html", "index.html")]
    [InlineData("/var/www/", "www")]
    [InlineData("readme", "readme")]
    public void Name(string path, string name) => Assert.Equal(name, RemotePath.Name(path));

    [Theory]
    [InlineData("Новая папка", true)]
    [InlineData("  ", false)]
    [InlineData("a/b", false)]
    [InlineData("..", false)]
    [InlineData(".env", true)]
    public void Valid_names(string name, bool valid) => Assert.Equal(valid, RemotePath.IsValidName(name));
}

public class FileFormatTests
{
    private static readonly string[] Units = ["B", "KB", "MB", "GB", "TB"];

    [Theory]
    [InlineData(0x1ed, "rwxr-xr-x")]
    [InlineData(0x1a4, "rw-r--r--")]
    [InlineData(0x180, "rw-------")]
    [InlineData(0x1ff, "rwxrwxrwx")]
    public void Permissions(int mode, string text) => Assert.Equal(text, FileFormat.Permissions(mode));

    [Fact]
    public void Unknown_permissions_are_empty() => Assert.Equal("", FileFormat.Permissions(null));

    [Theory]
    [InlineData("644", 0x1a4)]
    [InlineData("0755", 0x1ed)]
    [InlineData("4755", 0x9ed)]
    [InlineData(" 600 ", 0x180)]
    public void Typed_modes(string text, int mode) => Assert.Equal(mode, FileFormat.ParseMode(text));

    [Theory]
    [InlineData("64")]
    [InlineData("12345")]
    [InlineData("648")]
    [InlineData("rwx")]
    [InlineData("")]
    public void Wrong_modes(string text) => Assert.Null(FileFormat.ParseMode(text));

    [Fact]
    public void Chmod_numbers_both_ways()
    {
        Assert.Equal(755, FileFormat.ChmodNumber(0x1ed));
        Assert.Equal(644, FileFormat.ChmodNumber(0x1a4));
        Assert.Equal(0x1ed, FileFormat.FromChmodNumber(755));
        Assert.Equal(0x1c0, FileFormat.FromChmodNumber(700));
        Assert.Null(FileFormat.FromChmodNumber(0));
        Assert.Null(FileFormat.FromChmodNumber(789));
        Assert.Equal("644", FileFormat.Octal(0x1a4));
        Assert.Equal("4755", FileFormat.Octal(0x9ed));
    }

    [Theory]
    [InlineData(-1, "")]
    [InlineData(0, "0 B")]
    [InlineData(512, "512 B")]
    [InlineData(12 * 1024, "12 KB")]
    [InlineData(3_355_443, "3.2 MB")]
    [InlineData(1_503_238_554, "1.4 GB")]
    public void Sizes(long bytes, string text) => Assert.Equal(text, FileFormat.Size(bytes, Units, CultureInfo.InvariantCulture));

    [Fact]
    public void Sizes_in_the_users_language()
    {
        string[] units = ["Б", "КБ", "МБ", "ГБ", "ТБ"];
        Assert.Equal("1,4 ГБ", FileFormat.Size(1_503_238_554, units, CultureInfo.GetCultureInfo("ru-RU")));
    }

    private static RemoteEntry E(string name, bool dir = false) => new(name, "/x/" + name, dir, false, 1, null, null, "");

    [Fact]
    public void Folders_first_names_in_natural_order_hidden_left_out()
    {
        var list = FileFormat.Sorted([E("file10.txt"), E("b", true), E("File2.txt"), E(".env"), E("A", true), E("."), E(".."), E("file1.txt")], showHidden: false);
        Assert.Equal(new[] { "A", "b", "file1.txt", "File2.txt", "file10.txt" }, list.Select(e => e.Name));
    }

    [Fact]
    public void Hidden_files_shown_when_asked()
    {
        var list = FileFormat.Sorted([E("notes"), E(".env"), E(".config", true)], showHidden: true);
        Assert.Equal(new[] { ".config", ".env", "notes" }, list.Select(e => e.Name));
    }

    private static RemoteEntry F(string name, long size, int day, bool dir = false, string owner = "web") =>
        new(name, "/x/" + name, dir, false, dir ? -1 : size, new DateTime(2026, 12, day), dir ? 0x1ed : 0x1a4, owner);

    [Fact]
    public void Sorted_by_size_folders_stay_first()
    {
        var all = new[] { F("b.log", 300, 3), F("logs", 0, 9, dir: true), F("a.txt", 10, 5), F("c.tar.gz", 9000, 1), F("assets", 0, 2, dir: true) };
        Assert.Equal(new[] { "assets", "logs", "a.txt", "b.log", "c.tar.gz" }, FileFormat.Sorted(all, true, FileSort.Size).Select(e => e.Name));
        Assert.Equal(new[] { "assets", "logs", "c.tar.gz", "b.log", "a.txt" }, FileFormat.Sorted(all, true, FileSort.Size, descending: true).Select(e => e.Name));
    }

    [Fact]
    public void Sorted_by_date_newest_first_when_asked()
    {
        var all = new[] { F("old.log", 1, 1), F("new.log", 1, 8), F("mid.log", 1, 4) };
        Assert.Equal(new[] { "new.log", "mid.log", "old.log" }, FileFormat.Sorted(all, true, FileSort.Modified, descending: true).Select(e => e.Name));
        Assert.Equal(new[] { "old.log", "mid.log", "new.log" }, FileFormat.Sorted(all, true, FileSort.Modified).Select(e => e.Name));
    }

    [Fact]
    public void Equal_values_keep_names_in_order()
    {
        var all = new[] { F("b", 5, 1, owner: "root"), F("a", 5, 1, owner: "root"), F("c", 5, 1, owner: "admin") };
        Assert.Equal(new[] { "c", "a", "b" }, FileFormat.Sorted(all, true, FileSort.Owner).Select(e => e.Name));
        Assert.Equal(new[] { "a", "b", "c" }, FileFormat.Sorted(all, true, FileSort.Size, descending: true).Select(e => e.Name));
        Assert.Equal(new[] { "c", "b", "a" }, FileFormat.Sorted(all, true, FileSort.Name, descending: true).Select(e => e.Name));
    }

    [Fact]
    public void Natural_order_of_numbers_and_letters()
    {
        var names = new[] { "отчёт 10", "Отчёт 9", "отчёт 009b", "report", "Report2" }.OrderBy(n => n, NaturalOrder.Instance).ToList();
        Assert.Equal(new[] { "report", "Report2", "Отчёт 9", "отчёт 009b", "отчёт 10" }, names);
    }
}

public class FileSettingsTests
{
    [Theory]
    [InlineData("backup.tar.gz", true)]
    [InlineData("Фото.JPG", true)]
    [InlineData("report.pdf", true)]
    [InlineData("nginx.conf", false)]
    [InlineData("deploy.sh", false)]
    [InlineData("README", false)]
    [InlineData(".env", false)]
    public void Binary_or_text(string name, bool binary) => Assert.Equal(binary, FileFormat.IsBinary(name));

    [Fact]
    public void Out_of_the_box_as_the_owner_chose()
    {
        var s = new Orkestro.Core.Model.AppSettings(new System.Text.Json.Nodes.JsonObject());
        Assert.True(s.FilesShowHidden);
        Assert.Equal(4, s.FilesParallel);
        Assert.Equal("ask", s.FilesConflict);
        Assert.Equal("downloads", s.FilesDownloadMode);
        Assert.Equal("open", s.FilesDoubleClick);
        Assert.Equal("explicit", s.FtpDefaultProtocol);
        Assert.Equal("", s.FilesEditor);
        Assert.False(s.FtpsCertCheck);
    }

    [Fact]
    public void Unknown_values_fall_back()
    {
        var s = new Orkestro.Core.Model.AppSettings(new System.Text.Json.Nodes.JsonObject
        {
            ["filesParallel"] = 9, ["filesConflict"] = "merge", ["filesDoubleClick"] = "auto", ["ftpDefaultProtocol"] = "sftp",
        });
        Assert.Equal(4, s.FilesParallel);
        Assert.Equal("ask", s.FilesConflict);
        Assert.Equal("auto", s.FilesDoubleClick);
        Assert.Equal("sftp", s.FtpDefaultProtocol);
    }
}

public class LocalNamesTests
{
    [Theory]
    [InlineData("report.pdf", "report.pdf")]
    [InlineData("a:b*c?.txt", "a_b_c_.txt")]
    [InlineData("name. ", "name")]
    [InlineData("CON", "_CON")]
    [InlineData("nul.txt", "_nul.txt")]
    [InlineData("...", "_")]
    [InlineData("Отчёт <2026>.xlsx", "Отчёт _2026_.xlsx")]
    public void Safe(string name, string safe) => Assert.Equal(safe, LocalNames.Safe(name));

    [Fact]
    public void Free_names()
    {
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "report.pdf", "report (1).pdf", ".bashrc" };
        Assert.Equal("report (2).pdf", LocalNames.Free("report.pdf", taken.Contains));
        Assert.Equal("notes.txt", LocalNames.Free("notes.txt", taken.Contains));
        Assert.Equal(".bashrc (1)", LocalNames.Free(".bashrc", taken.Contains));
    }
}

public class TrustFingerprintTests
{
    [Fact]
    public void Certificate_fingerprint_as_orkestro_classic_keeps_it()
    {
        // SHA-256 of the three bytes "abc".
        var f = TrustFingerprint.Certificate("abc"u8.ToArray());
        Assert.Equal("BA:78:16:BF:8F:01:CF:EA:41:41:40:DE:5D:AE:22:23:B0:03:61:A3:96:17:7A:9C:B4:10:FF:61:F2:00:15:AD", f);
    }
}
