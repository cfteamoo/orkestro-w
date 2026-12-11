using System.Text;
using Orkestro.Core.Vault;

namespace Orkestro.Core.Tests;

/// <summary>
/// A password always (the default one until the user sets their own) and this computer's copy of its key
/// (master.key), as in Orkestro X.
/// </summary>
public class RememberedKeyTests
{
    /// <summary>Stands in for Windows' protection of 0.40-0.41's copy: it opens only what it protected itself.</summary>
    private sealed class FakeProtection(string user) : IKeyProtection
    {
        private readonly byte[] _mark = Encoding.UTF8.GetBytes(user + ":");

        public byte[] Protect(byte[] data) => [.. _mark, .. data.Select(b => (byte)(b ^ 0x5a))];

        public byte[]? Unprotect(byte[] data) =>
            data.Length > _mark.Length && data.AsSpan(0, _mark.Length).SequenceEqual(_mark)
                ? data.Skip(_mark.Length).Select(b => (byte)(b ^ 0x5a)).ToArray()
                : null;
    }

    private const string Own = "Own-Pass-1";

    /// <summary>A file from before 0.42 (key file, no password), moved to the default password.</summary>
    private static async Task<VaultStore> WithDefaultPasswordAsync(TestFiles t)
    {
        t.UseVault("classic.orkestro", "classic-key.txt");
        var store = new VaultStore(t.Paths);
        await store.OpenAsync();
        Assert.True(await store.EnsurePasswordAsync());
        return store;
    }

    private static async Task<VaultStore> WithOwnPasswordAsync(TestFiles t)
    {
        var store = await WithDefaultPasswordAsync(t);
        await store.SetOwnPasswordAsync(Own);
        return store;
    }

    [Fact]
    public async Task A_new_file_gets_the_default_password_and_this_computer_remembers_it()
    {
        using var t = new TestFiles();
        var store = new VaultStore(t.Paths);
        Assert.Equal(VaultStatus.Unlocked, await store.OpenAsync());
        Assert.True(await store.EnsurePasswordAsync());
        Assert.True(store.HasMasterPassword);
        Assert.True(store.UsesDefaultPassword);
        Assert.True(store.IsRemembered);
        Assert.False(File.Exists(t.Paths.KeyFile));
        Assert.False(await store.EnsurePasswordAsync());

        var reopened = new VaultStore(t.Paths);
        Assert.Equal(VaultStatus.Unlocked, await reopened.OpenAsync());
        Assert.Equal(RememberedKeyState.Opened, reopened.Remembered);
    }

    [Fact]
    public async Task A_file_without_a_password_moves_to_the_default_one()
    {
        using var t = new TestFiles();
        var store = await WithDefaultPasswordAsync(t);
        Assert.False(File.Exists(t.Paths.KeyFile));
        Assert.False(File.Exists(t.Paths.KeyFile + ".old"));
        Assert.True(await store.CheckPasswordAsync(store.DefaultPasswordText!));
        Assert.False(await store.CheckPasswordAsync(VaultStore.DefaultPassword));
        Assert.False(await store.CheckPasswordAsync("wrong"));
        Assert.Equal("Rdp-Secret-1", store.Decrypt(store.File.Find("c-office")!.Password!));
        // The copy holds the password's key, not the password.
        Assert.DoesNotContain(store.DefaultPasswordText!, File.ReadAllText(t.Paths.MasterKeyFile));
    }

    [Fact]
    public async Task Without_the_copy_the_default_password_opens_and_remembers_again()
    {
        using var t = new TestFiles();
        await WithDefaultPasswordAsync(t);
        // The folder in %APPDATA% was removed (or Windows reinstalled).
        Directory.Delete(Path.GetDirectoryName(t.Paths.MasterKeyFile)!, recursive: true);

        var store = new VaultStore(t.Paths);
        Assert.Equal(VaultStatus.Unlocked, await store.OpenAsync());
        Assert.Equal(RememberedKeyState.DefaultPassword, store.Remembered);
        Assert.True(store.IsRemembered);
    }

    [Fact]
    public async Task An_own_password_is_remembered_and_asked_once_without_the_copy()
    {
        using var t = new TestFiles();
        var store = await WithOwnPasswordAsync(t);
        Assert.False(store.UsesDefaultPassword);
        Assert.True(store.IsRemembered);
        Assert.Equal(VaultStatus.Unlocked, await new VaultStore(t.Paths).OpenAsync());

        File.Delete(t.Paths.MasterKeyFile);
        var asked = new VaultStore(t.Paths);
        Assert.Equal(VaultStatus.Locked, await asked.OpenAsync());
        Assert.Equal(RememberedKeyState.Missing, asked.Remembered);
        await Assert.ThrowsAsync<WrongPasswordException>(() => asked.UnlockAsync("wrong", remember: true));
        Assert.False(File.Exists(t.Paths.MasterKeyFile));
        await asked.UnlockAsync(Own, remember: true);
        Assert.Equal(VaultStatus.Unlocked, await new VaultStore(t.Paths).OpenAsync());
    }

    [Fact]
    public async Task A_copy_that_does_not_open_the_file_asks_for_the_password()
    {
        using var t = new TestFiles();
        await WithOwnPasswordAsync(t);
        File.WriteAllText(t.Paths.MasterKeyFile, Convert.ToBase64String(VaultCrypto.NewKey()));
        var store = new VaultStore(t.Paths);
        Assert.Equal(VaultStatus.Locked, await store.OpenAsync());
        Assert.Equal(RememberedKeyState.DidNotFit, store.Remembered);
    }

    [Fact]
    public async Task Turning_remembering_off_removes_the_copy_and_asks_at_every_start()
    {
        using var t = new TestFiles();
        var store = await WithOwnPasswordAsync(t);
        await store.SetRememberedAsync(false);
        Assert.False(File.Exists(t.Paths.MasterKeyFile));
        Assert.True(store.RememberTurnedOff);
        var reopened = new VaultStore(t.Paths);
        Assert.Equal(VaultStatus.Locked, await reopened.OpenAsync());
        Assert.Equal(RememberedKeyState.TurnedOff, reopened.Remembered);
        await reopened.UnlockAsync(Own, remember: false);
        Assert.False(File.Exists(t.Paths.MasterKeyFile));

        await reopened.SetRememberedAsync(true);
        Assert.False(reopened.RememberTurnedOff);
        Assert.Equal(VaultStatus.Unlocked, await new VaultStore(t.Paths).OpenAsync());
    }

    [Fact]
    public async Task The_default_password_is_remembered_even_after_remembering_was_turned_off()
    {
        using var t = new TestFiles();
        var store = new VaultStore(t.Paths);
        await store.OpenAsync();
        File.WriteAllText(t.Paths.RememberOffFile, "off");
        Assert.True(await store.EnsurePasswordAsync());
        Assert.True(store.IsRemembered);
        Assert.Equal(VaultStatus.Unlocked, await new VaultStore(t.Paths).OpenAsync());
    }

    [Fact]
    public async Task The_copy_of_0_40_becomes_master_key()
    {
        using var t = new TestFiles();
        await WithOwnPasswordAsync(t);
        var key = Convert.FromBase64String(File.ReadAllText(t.Paths.MasterKeyFile));
        File.Delete(t.Paths.MasterKeyFile);
        var protection = new FakeProtection("this-computer");
        File.WriteAllText(t.Paths.OldRememberedKeyFile, Convert.ToBase64String(protection.Protect(key)));

        var reopened = new VaultStore(t.Paths, protection);
        Assert.Equal(VaultStatus.Unlocked, await reopened.OpenAsync());
        Assert.False(File.Exists(t.Paths.OldRememberedKeyFile));
        Assert.True(reopened.IsRemembered);
    }

    [Fact]
    public async Task Not_remembering_in_0_40_stays_off()
    {
        using var t = new TestFiles();
        await WithOwnPasswordAsync(t);
        File.Delete(t.Paths.MasterKeyFile);
        File.WriteAllText(t.Paths.OldRememberedKeyFile, "off");
        var store = new VaultStore(t.Paths, new FakeProtection("this-computer"));
        Assert.Equal(VaultStatus.Locked, await store.OpenAsync());
        Assert.Equal(RememberedKeyState.TurnedOff, store.Remembered);
        Assert.False(File.Exists(t.Paths.OldRememberedKeyFile));
    }

    [Fact]
    public async Task Locked_by_hand_stays_locked_when_another_program_writes_the_file()
    {
        using var t = new TestFiles();
        var store = await WithOwnPasswordAsync(t);
        store.Lock();
        Assert.Equal(RememberedKeyState.NotUsed, store.Remembered);
        File.SetLastWriteTimeUtc(t.Paths.Vault, DateTime.UtcNow);
        Assert.Equal(VaultStatus.Locked, await store.ReloadAsync());
    }

    [Fact]
    public async Task A_restored_backup_opens_with_the_copy()
    {
        using var t = new TestFiles();
        var store = await WithOwnPasswordAsync(t);
        var backup = await store.BackupAsync("manual");
        Assert.Equal(VaultStatus.Unlocked, await store.RestoreBackupAsync(Path.GetFileName(backup)));
        var reopened = new VaultStore(t.Paths);
        Assert.Equal(VaultStatus.Unlocked, await reopened.OpenAsync());
        Assert.Equal(RememberedKeyState.Opened, reopened.Remembered);
    }

    [Fact]
    public void Windows_protects_for_this_user_only()
    {
        if (!OperatingSystem.IsWindows()) return;
        var protection = new WindowsKeyProtection();
        var key = VaultCrypto.NewKey();
        var locked = protection.Protect(key);
        Assert.DoesNotContain(Convert.ToHexString(key), Convert.ToHexString(locked));
        Assert.Equal(key, protection.Unprotect(locked));
        Assert.Null(protection.Unprotect([1, 2, 3, 4]));
    }
}
