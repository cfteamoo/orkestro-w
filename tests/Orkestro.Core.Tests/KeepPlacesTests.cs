using System.Text.Json.Nodes;
using Orkestro.Core.Model;
using Orkestro.Core.Vault;

namespace Orkestro.Core.Tests;

/// <summary>A restored backup, maybe of another computer, keeps this computer's download folder and editor (1.17).</summary>
public class KeepPlacesTests
{
    private static AppSettings Settings(string dir = "", string mode = "", string editor = "")
    {
        var json = new JsonObject();
        if (dir.Length > 0) json["filesDownloadDir"] = dir;
        if (mode.Length > 0) json["filesDownloadMode"] = mode;
        if (editor.Length > 0) json["filesEditor"] = editor;
        return new AppSettings(json);
    }

    [Fact]
    public void What_is_chosen_here_stays()
    {
        var backup = Settings(@"D:\Other", "custom", @"C:\Other\editor.exe");
        backup.KeepPlaces(Settings(@"C:\Mine", "ask", @"C:\Mine\editor.exe"), _ => true, _ => true);
        Assert.Equal((@"C:\Mine", "ask", @"C:\Mine\editor.exe"), (backup.FilesDownloadDir, backup.FilesDownloadMode, backup.FilesEditor));
    }

    [Fact]
    public void Nothing_chosen_here_the_backup_s_are_taken_when_they_are_here()
    {
        var backup = Settings(@"D:\Other", "custom", @"C:\Other\editor.exe");
        backup.KeepPlaces(Settings(), _ => true, _ => true);
        Assert.Equal((@"D:\Other", "custom", @"C:\Other\editor.exe"), (backup.FilesDownloadDir, backup.FilesDownloadMode, backup.FilesEditor));
    }

    [Fact]
    public void Places_that_are_not_here_are_dropped()
    {
        var backup = Settings(@"D:\Other", "custom", @"C:\Other\editor.exe");
        backup.KeepPlaces(Settings(), _ => false, _ => false);
        Assert.Equal(("", "downloads", ""), (backup.FilesDownloadDir, backup.FilesDownloadMode, backup.FilesEditor));

        // "Ask every time" names no place: it stays.
        var asks = Settings(@"D:\Other", "ask");
        asks.KeepPlaces(Settings(), _ => false, _ => false);
        Assert.Equal(("", "ask"), (asks.FilesDownloadDir, asks.FilesDownloadMode));
    }

    [Fact]
    public async Task A_restore_keeps_this_computer_s_places_and_takes_the_other_settings()
    {
        using var t = new TestFiles();
        t.UseVault("classic.orkestro", "classic-key.txt");
        var store = new VaultStore(t.Paths);
        await store.OpenAsync();
        store.File.Settings.FilesEditor = @"C:\Other\editor.exe";
        store.File.Settings.FilesDownloadDir = @"D:\Other";
        store.File.Settings.FilesDownloadMode = "custom";
        store.File.Settings.SshFontSize = 17;
        await store.SaveAsync();
        var backup = Path.GetFileName(await store.BackupAsync("manual"));
        store.File.Settings.FilesEditor = @"C:\Mine\editor.exe";
        store.File.Settings.FilesDownloadDir = @"C:\Mine";
        store.File.Settings.SshFontSize = 12;
        await store.SaveAsync();

        Assert.Equal(VaultStatus.Unlocked, await store.RestoreBackupAsync(backup));
        var s = VaultFile.Parse(File.ReadAllText(t.Paths.Vault)).Settings;
        Assert.Equal((@"C:\Mine\editor.exe", @"C:\Mine", "custom", 17), (s.FilesEditor, s.FilesDownloadDir, s.FilesDownloadMode, s.SshFontSize));
    }
}
