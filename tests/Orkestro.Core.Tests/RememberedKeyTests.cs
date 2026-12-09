using System.Text;
using Orkestro.Core.Vault;

namespace Orkestro.Core.Tests;

/// <summary>The master password remembered on this computer (a copy of its key, protected by Windows).</summary>
public class RememberedKeyTests
{
    /// <summary>Stands in for Windows' protection: one "computer and user" opens only what it protected itself.</summary>
    private sealed class FakeProtection(string user) : IKeyProtection
    {
        private readonly byte[] _mark = Encoding.UTF8.GetBytes(user + ":");

        public byte[] Protect(byte[] data) => [.. _mark, .. data.Select(b => (byte)(b ^ 0x5a))];

        public byte[]? Unprotect(byte[] data) =>
            data.Length > _mark.Length && data.AsSpan(0, _mark.Length).SequenceEqual(_mark)
                ? data.Skip(_mark.Length).Select(b => (byte)(b ^ 0x5a)).ToArray()
                : null;
    }

    private static readonly FakeProtection ThisComputer = new("this-computer");

    private static async Task<VaultStore> WithMasterPasswordAsync(TestFiles t, bool remember)
    {
        t.UseVault("classic.orkestro", "classic-key.txt");
        var store = new VaultStore(t.Paths, ThisComputer);
        await store.OpenAsync();
        await store.EnableMasterPasswordAsync("Master-1", remember);
        return store;
    }

    [Fact]
    public async Task A_remembered_password_opens_the_file_without_asking()
    {
        using var t = new TestFiles();
        var store = await WithMasterPasswordAsync(t, remember: true);
        Assert.True(store.IsRemembered);
        Assert.False(File.Exists(t.Paths.KeyFile));
        // The copy is protected: the key itself is not in the file.
        Assert.DoesNotContain(Convert.ToBase64String(VaultCrypto.DeriveKey("Master-1", store.File.Kdf!)), File.ReadAllText(t.Paths.RememberedKeyFile));

        var reopened = new VaultStore(t.Paths, ThisComputer);
        Assert.Equal(VaultStatus.Unlocked, await reopened.OpenAsync());
        Assert.Equal(RememberedKeyState.Opened, reopened.Remembered);
        Assert.Equal("Rdp-Secret-1", reopened.Decrypt(reopened.File.Find("c-office")!.Password!));
    }

    [Fact]
    public async Task Another_computer_or_user_is_asked_for_the_password()
    {
        using var t = new TestFiles();
        await WithMasterPasswordAsync(t, remember: true);
        var elsewhere = new VaultStore(t.Paths, new FakeProtection("another-computer"));
        Assert.Equal(VaultStatus.Locked, await elsewhere.OpenAsync());
        Assert.Equal(RememberedKeyState.DidNotFit, elsewhere.Remembered);
        await elsewhere.UnlockAsync("Master-1");
        Assert.Equal(VaultStatus.Unlocked, elsewhere.Status);
    }

    [Fact]
    public async Task Without_the_copy_the_password_is_asked_once_and_remembered_again()
    {
        using var t = new TestFiles();
        await WithMasterPasswordAsync(t, remember: true);
        // The folder in %APPDATA% was removed (or Windows reinstalled).
        Directory.Delete(Path.GetDirectoryName(t.Paths.RememberedKeyFile)!, recursive: true);

        var store = new VaultStore(t.Paths, ThisComputer);
        Assert.Equal(VaultStatus.Locked, await store.OpenAsync());
        Assert.Equal(RememberedKeyState.Missing, store.Remembered);
        await Assert.ThrowsAsync<WrongPasswordException>(() => store.UnlockAsync("wrong", remember: true));
        Assert.False(File.Exists(t.Paths.RememberedKeyFile));
        await store.UnlockAsync("Master-1", remember: true);
        Assert.True(store.IsRemembered);

        Assert.Equal(VaultStatus.Unlocked, await new VaultStore(t.Paths, ThisComputer).OpenAsync());
    }

    [Fact]
    public async Task Not_remembering_is_recorded_and_the_password_is_asked()
    {
        using var t = new TestFiles();
        var store = await WithMasterPasswordAsync(t, remember: false);
        Assert.False(store.IsRemembered);
        Assert.True(store.RememberTurnedOff);
        Assert.Equal("off", File.ReadAllText(t.Paths.RememberedKeyFile));

        var reopened = new VaultStore(t.Paths, ThisComputer);
        Assert.Equal(VaultStatus.Locked, await reopened.OpenAsync());
        Assert.Equal(RememberedKeyState.TurnedOff, reopened.Remembered);
    }

    [Fact]
    public async Task The_setting_turns_remembering_on_and_off()
    {
        using var t = new TestFiles();
        var store = await WithMasterPasswordAsync(t, remember: true);
        await store.SetRememberedAsync(false);
        Assert.False(store.IsRemembered);
        Assert.Equal(VaultStatus.Locked, await new VaultStore(t.Paths, ThisComputer).OpenAsync());

        await store.SetRememberedAsync(true);
        Assert.True(store.IsRemembered);
        Assert.Equal(VaultStatus.Unlocked, await new VaultStore(t.Paths, ThisComputer).OpenAsync());
    }

    [Fact]
    public async Task Locking_by_hand_asks_for_the_password_even_when_remembered()
    {
        using var t = new TestFiles();
        var store = await WithMasterPasswordAsync(t, remember: true);
        store.Lock();
        Assert.Equal(VaultStatus.Locked, store.Status);
        Assert.Equal(RememberedKeyState.NotUsed, store.Remembered);
        Assert.True(store.IsRemembered);
    }

    [Fact]
    public async Task Locked_by_hand_stays_locked_when_another_program_writes_the_file()
    {
        using var t = new TestFiles();
        var store = await WithMasterPasswordAsync(t, remember: true);
        store.Lock();
        File.SetLastWriteTimeUtc(t.Paths.Vault, DateTime.UtcNow);
        Assert.Equal(VaultStatus.Locked, await store.ReloadAsync());
    }

    [Fact]
    public async Task A_new_password_is_remembered_and_turning_it_off_removes_the_copy()
    {
        using var t = new TestFiles();
        var store = await WithMasterPasswordAsync(t, remember: true);
        await store.ChangeMasterPasswordAsync("Master-1", "Next-2");
        var reopened = new VaultStore(t.Paths, ThisComputer);
        Assert.Equal(VaultStatus.Unlocked, await reopened.OpenAsync());

        await reopened.DisableMasterPasswordAsync("Next-2");
        Assert.False(File.Exists(t.Paths.RememberedKeyFile));
        Assert.True(File.Exists(t.Paths.KeyFile));
        var plain = new VaultStore(t.Paths, ThisComputer);
        Assert.Equal(VaultStatus.Unlocked, await plain.OpenAsync());
        Assert.Equal(RememberedKeyState.NotUsed, plain.Remembered);
    }

    [Fact]
    public async Task A_restored_backup_opens_with_the_remembered_password()
    {
        using var t = new TestFiles();
        var store = await WithMasterPasswordAsync(t, remember: true);
        var backup = await store.BackupAsync("manual");
        Assert.Equal(VaultStatus.Unlocked, await store.RestoreBackupAsync(Path.GetFileName(backup)));
        Assert.Equal(RememberedKeyState.Opened, store.Remembered);
    }

    [Fact]
    public async Task Without_protection_nothing_is_remembered()
    {
        using var t = new TestFiles();
        t.UseVault("classic.orkestro", "classic-key.txt");
        var store = new VaultStore(t.Paths);
        await store.OpenAsync();
        await store.EnableMasterPasswordAsync("Master-1", remember: true);
        Assert.False(store.CanRemember);
        Assert.False(File.Exists(t.Paths.RememberedKeyFile));
        Assert.Equal(VaultStatus.Locked, await new VaultStore(t.Paths).OpenAsync());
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
