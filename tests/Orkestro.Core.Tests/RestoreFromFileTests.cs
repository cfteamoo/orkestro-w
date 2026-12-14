using Orkestro.Core.Vault;

namespace Orkestro.Core.Tests;

/// <summary>Settings → Backups → Restore from file… (1.3): a backup kept anywhere.</summary>
public class RestoreFromFileTests
{
    [Fact]
    public async Task A_backup_from_another_folder_is_restored_and_left_as_it_was()
    {
        using var t = new TestFiles();
        t.UseVault("classic.orkestro", "classic-key.txt");
        var store = new VaultStore(t.Paths);
        await store.OpenAsync();
        var made = await store.BackupAsync("manual");
        var elsewhere = Path.Combine(Path.GetDirectoryName(t.Paths.BackupDir)!, "Some other folder", "copy of connections.orkestro");
        Directory.CreateDirectory(Path.GetDirectoryName(elsewhere)!);
        File.Move(made, elsewhere);
        var before = File.ReadAllText(elsewhere);
        var name = store.File.Find("c-office")!.Name;
        store.File.Find("c-office")!.Name = "Renamed meanwhile";
        await store.SaveAsync();

        Assert.Equal(VaultStatus.Unlocked, await store.RestoreBackupFileAsync(elsewhere));
        Assert.Equal(name, store.File.Find("c-office")!.Name);
        Assert.Equal(before, File.ReadAllText(elsewhere));
        Assert.Contains((await store.ListBackupsAsync()), b => b.Kind == BackupKind.Restore);
    }

    [Fact]
    public async Task A_file_that_is_not_one_of_connections_changes_nothing()
    {
        using var t = new TestFiles();
        t.UseVault("classic.orkestro", "classic-key.txt");
        var store = new VaultStore(t.Paths);
        await store.OpenAsync();
        var vault = File.ReadAllText(t.Paths.Vault);
        var other = Path.Combine(Path.GetDirectoryName(t.Paths.BackupDir)!, "notes.orkestro");
        File.WriteAllText(other, "{\"app\":\"something-else\"}");

        var e = await Assert.ThrowsAsync<VaultFormatException>(() => store.RestoreBackupFileAsync(other));
        Assert.Equal("Vault_NotOrkestro", e.Key);
        Assert.Equal(vault, File.ReadAllText(t.Paths.Vault));
    }

    [Fact]
    public async Task A_backup_folder_from_another_computer_opens_with_its_password_file()
    {
        using var t = new TestFiles();
        t.UseVault("classic.orkestro", "classic-key.txt");
        var store = new VaultStore(t.Paths) { ComputerName = "PC-ONE" };
        await store.OpenAsync();
        Assert.True(await store.EnsurePasswordAsync());
        var first = store.DefaultPasswordText!;
        var underFirst = File.ReadAllText(await store.BackupAsync("manual"));
        await store.SetOwnPasswordAsync("Own-Pass-1");
        // "Another computer's" backup folder: a backup and its password file, somewhere else.
        var folder = Path.Combine(Path.GetDirectoryName(t.Paths.BackupDir)!, "Backups from another PC");
        Directory.CreateDirectory(folder);
        var backup = Path.Combine(folder, "Connections-2026-01-01T00-00-00-000Z-manual.orkestro");
        File.WriteAllText(backup, underFirst);
        var passwordFile = Path.Combine(folder, "Connections-password-PC-TWO.txt");
        File.WriteAllText(passwordFile, first);

        Assert.Equal(VaultStatus.Unlocked, await store.RestoreBackupFileAsync(backup));
        Assert.True(await store.CheckPasswordAsync("Own-Pass-1"));
        Assert.Equal("Rdp-Secret-1", store.Decrypt(store.File.Find("c-office")!.Password!));
        Assert.Equal(underFirst, File.ReadAllText(backup));
        Assert.Equal(first, File.ReadAllText(passwordFile));
        // Nothing of the other folder came along (only the copy made before restoring).
        Assert.DoesNotContain(Directory.GetFiles(t.Paths.BackupDir).Select(Path.GetFileName), n => n!.StartsWith("Connections-password-", StringComparison.Ordinal));

        // Without the password file next to it, it asks.
        File.Delete(passwordFile);
        var e = await Assert.ThrowsAsync<VaultException>(() => store.RestoreBackupFileAsync(backup));
        Assert.Equal("Backup_NeedsPassword", e.Key);
    }
}
