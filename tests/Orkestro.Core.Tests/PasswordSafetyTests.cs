using Orkestro.Core.Vault;

namespace Orkestro.Core.Tests;

/// <summary>
/// Password changes and writes never lose the servers' passwords (after Orkestro X 0.61, where a copy kept from
/// before a change was written over the file), and one password that doesn't open stops nothing.
/// </summary>
public class PasswordSafetyTests
{
    private static async Task<VaultStore> OpenAsync(TestFiles t)
    {
        t.UseVault("classic.orkestro", "classic-key.txt");
        var store = new VaultStore(t.Paths);
        await store.OpenAsync();
        return store;
    }

    private static Secret Foreign(string text) => VaultCrypto.Encrypt(text, VaultCrypto.NewKey());

    [Fact]
    public async Task Default_then_a_save_then_own_then_another_keeps_every_password()
    {
        using var t = new TestFiles();
        var store = await OpenAsync(t);
        await store.EnsurePasswordAsync();
        store.File.Find("c-office")!.Name = "Office renamed";
        await store.SaveAsync();
        await store.SetOwnPasswordAsync("First-1");
        await store.SaveAsync();
        await store.ChangeMasterPasswordAsync("First-1", "Second-2");

        File.Delete(t.Paths.MasterKeyFile);
        var reopened = new VaultStore(t.Paths);
        Assert.Equal(VaultStatus.Locked, await reopened.OpenAsync());
        await reopened.UnlockAsync("Second-2");
        Assert.Equal("Office renamed", reopened.File.Find("c-office")!.Name);
        Assert.Equal("Rdp-Secret-1", reopened.Decrypt(reopened.File.Find("c-office")!.Password!));
        Assert.Empty(reopened.UnreadablePasswordIds);
    }

    [Fact]
    public async Task A_password_that_would_not_open_is_not_written()
    {
        using var t = new TestFiles();
        var store = await OpenAsync(t);
        var before = File.ReadAllText(t.Paths.Vault);
        store.File.Find("c-office")!.Password = Foreign("stale");
        var e = await Assert.ThrowsAsync<VaultException>(store.SaveAsync);
        Assert.Equal("Vault_WouldBreak", e.Key);
        Assert.Equal(before, File.ReadAllText(t.Paths.Vault));
    }

    [Fact]
    public async Task A_password_that_did_not_open_stays_and_stops_no_change()
    {
        using var t = new TestFiles();
        var store = await OpenAsync(t);
        var bad = Foreign("lost");
        store.File.Find("c-office")!.Password = bad;
        File.WriteAllText(t.Paths.Vault, store.File.Serialize());

        var reopened = new VaultStore(t.Paths);
        await reopened.OpenAsync();
        Assert.Equal(new[] { "c-office" }, reopened.UnreadablePasswordIds);
        Assert.True(await reopened.EnsurePasswordAsync());
        await reopened.SetOwnPasswordAsync("Own-1");
        Assert.Equal(bad, reopened.File.Find("c-office")!.Password);
        Assert.Equal(new[] { "c-office" }, reopened.UnreadablePasswordIds);
        // It was there already: saving goes on.
        reopened.File.Find("c-office")!.Name = "Still saved";
        await reopened.SaveAsync();
    }

    [Fact]
    public async Task A_backup_with_a_password_that_does_not_open_is_left_as_it_is_and_marked()
    {
        using var t = new TestFiles();
        var store = await OpenAsync(t);
        var good = await store.BackupAsync("manual");
        var damaged = VaultFile.Parse(File.ReadAllText(good));
        damaged.Find("c-office")!.Password = Foreign("lost");
        var damagedPath = Path.Combine(t.Paths.BackupDir, "Connections-2026-01-01T00-00-00-000Z-manual.orkestro");
        File.WriteAllText(damagedPath, damaged.Serialize());
        var damagedText = File.ReadAllText(damagedPath);

        var listed = await store.ListBackupsAsync();
        Assert.Equal(1, listed.Single(b => b.Name == Path.GetFileName(damagedPath)).Unreadable);
        Assert.Equal(0, listed.Single(b => b.Name == Path.GetFileName(good)).Unreadable);

        Assert.True(await store.EnsurePasswordAsync());
        Assert.Equal(damagedText, File.ReadAllText(damagedPath));
        Assert.NotNull(VaultFile.Parse(File.ReadAllText(good)).Kdf);
        // Its key stays with the old ones, or it could never be opened again.
        Assert.False(File.Exists(t.Paths.KeyFile));
        Assert.True(File.Exists(t.Paths.KeyFile + ".old"));
    }

    /// <summary>1.16: one password whose nonce had another length kept the whole file from opening.</summary>
    [Theory]
    [InlineData("AAAA")]
    [InlineData("")]
    [InlineData("not base64!")]
    public async Task A_damaged_password_does_not_stop_the_file_from_opening(string iv)
    {
        using var t = new TestFiles();
        var store = await OpenAsync(t);
        var password = store.File.Find("c-office")!.Password!;
        store.File.Find("c-office")!.Password = password with { Iv = iv };
        File.WriteAllText(t.Paths.Vault, store.File.Serialize());

        var reopened = new VaultStore(t.Paths);
        Assert.Equal(VaultStatus.Unlocked, await reopened.OpenAsync());
        Assert.Equal(new[] { "c-office" }, reopened.UnreadablePasswordIds);
        await reopened.SaveAsync();
    }

    /// <summary>1.16: a refused write left the backups with the new password and the file with the old one.</summary>
    [Fact]
    public async Task A_password_change_that_is_refused_changes_no_backup()
    {
        using var t = new TestFiles();
        var store = await OpenAsync(t);
        await store.EnsurePasswordAsync();
        await store.SetOwnPasswordAsync("First-1");
        var backup = await store.BackupAsync("manual");
        var before = File.ReadAllText(backup);
        // Another program writes the file meanwhile.
        File.WriteAllText(t.Paths.Vault, File.ReadAllText(t.Paths.Vault) + "\n");

        await Assert.ThrowsAsync<VaultChangedOnDiskException>(() => store.ChangeMasterPasswordAsync("First-1", "Second-2"));
        Assert.Equal(before, File.ReadAllText(backup));
        Assert.Empty(Directory.GetFiles(t.Paths.BackupDir, "*.tmp"));
        Assert.True(await store.CheckPasswordAsync("First-1"));

        // Read again, the change goes through, for the file and its backup.
        await store.ReloadAsync();
        Assert.Equal(0, await store.ChangeMasterPasswordAsync("First-1", "Second-2"));
        var changed = VaultFile.Parse(File.ReadAllText(backup));
        Assert.True(VaultCrypto.CheckKey(changed.Sentinel, VaultCrypto.DeriveKey("Second-2", changed.Kdf!)));
        Assert.True(await store.CheckPasswordAsync("Second-2"));
    }

    [Fact]
    public async Task Backups_before_an_update_are_kept_apart_from_the_others()
    {
        using var t = new TestFiles();
        var store = await OpenAsync(t);
        store.File.Settings.BackupKeep = 3;
        await store.SaveAsync();
        for (var i = 0; i < 4; i++)
        {
            await store.BackupAsync("auto");
            await Task.Delay(5);
        }
        // Five versions in a day: the daily backups stay, and the last three of these.
        for (var i = 1; i <= 5; i++)
        {
            await store.BackupIfNewVersionAsync($"9.{i}");
            await Task.Delay(5);
        }
        var list = await store.ListBackupsAsync();
        Assert.Equal(3, list.Count(b => b.Kind == BackupKind.Auto));
        Assert.Equal(new[] { "9.5", "9.4", "9.3" }, list.Where(b => b.Kind == BackupKind.Update).Select(b => b.Version));

        // The one made before a restore counts with the daily ones.
        Assert.Equal(VaultStatus.Unlocked, await store.RestoreBackupAsync(list.First(b => b.Kind == BackupKind.Auto).Name));
        list = await store.ListBackupsAsync();
        Assert.Equal(BackupKind.Restore, list[0].Kind);
        Assert.Equal(2, list.Count(b => b.Kind == BackupKind.Auto));
        Assert.Equal(3, list.Count(b => b.Kind == BackupKind.Update));
    }
}
