using Orkestro.Core.Vault;

namespace Orkestro.Core.Tests;

/// <summary>
/// Each file's own default password (0.47), kept in a text file next to the backups (Connections-password-&lt;computer&gt;.txt),
/// instead of the one password everybody had (cloudforest).
/// </summary>
public class PasswordFileTests
{
    private static async Task<VaultStore> NewAsync(TestFiles t, string computer = "PC-ONE")
    {
        var store = new VaultStore(t.Paths) { ComputerName = computer };
        await store.OpenAsync();
        Assert.True(await store.EnsurePasswordAsync());
        return store;
    }

    private static VaultStore Reopened(TestFiles t, string computer = "PC-ONE") => new(t.Paths) { ComputerName = computer };

    private static string PasswordFile(TestFiles t, string computer = "PC-ONE") =>
        Path.Combine(t.Paths.BackupDir, $"Connections-password-{computer}.txt");

    private static Secret Foreign(string text) => VaultCrypto.Encrypt(text, VaultCrypto.NewKey());

    [Fact]
    public async Task A_new_file_gets_a_default_password_of_its_own_written_next_to_the_backups()
    {
        using var t = new TestFiles();
        var store = await NewAsync(t);
        var text = store.DefaultPasswordText;
        Assert.NotNull(text);
        Assert.Matches("^[a-hjkmnp-z2-9]{5}(-[a-hjkmnp-z2-9]{5}){3}$", text);
        Assert.True(store.UsesDefaultPassword);
        Assert.False(store.UsesOldDefaultPassword);
        Assert.False(await store.CheckPasswordAsync(VaultStore.DefaultPassword));
        Assert.True(await store.CheckPasswordAsync(text!));
        // Only the password, nothing more.
        Assert.Equal(text, File.ReadAllText(PasswordFile(t)));
        Assert.True(store.IsRemembered);
        Assert.False(await store.EnsurePasswordAsync());

        using var t2 = new TestFiles();
        Assert.NotEqual(text, (await NewAsync(t2)).DefaultPasswordText);
    }

    [Fact]
    public async Task Without_master_key_the_password_file_opens_the_file_and_everything_comes_back()
    {
        using var t = new TestFiles();
        var text = (await NewAsync(t)).DefaultPasswordText;
        Directory.Delete(Path.GetDirectoryName(t.Paths.MasterKeyFile)!, recursive: true);

        var store = Reopened(t);
        Assert.Equal(VaultStatus.Unlocked, await store.OpenAsync());
        Assert.Equal(RememberedKeyState.DefaultPassword, store.Remembered);
        Assert.Equal(text, store.DefaultPasswordText);
        Assert.True(store.IsRemembered);
        Assert.Equal(text, File.ReadAllText(t.Paths.DefaultPasswordFile));
        Assert.Equal(VaultStatus.Unlocked, await Reopened(t).OpenAsync());
    }

    [Fact]
    public async Task The_password_file_is_written_again_when_it_is_gone_or_edited()
    {
        using var t = new TestFiles();
        var text = (await NewAsync(t)).DefaultPasswordText!;
        File.Delete(PasswordFile(t));
        var store = Reopened(t);
        await store.OpenAsync();
        await store.EnsurePasswordFileAsync();
        Assert.Equal(text, File.ReadAllText(PasswordFile(t)));

        // Edited by hand: written again.
        File.WriteAllText(PasswordFile(t), "not a password at all");
        await store.EnsurePasswordFileAsync();
        Assert.Equal(text, File.ReadAllText(PasswordFile(t)));

        // Another default password under this computer's name (an earlier installation's): kept aside for its backups.
        File.WriteAllText(PasswordFile(t), "aaaaa-bbbbb-ccccc-ddddd");
        await store.BackupAsync("manual");
        Assert.Equal(text, File.ReadAllText(PasswordFile(t)));
        Assert.Equal("aaaaa-bbbbb-ccccc-ddddd", File.ReadAllText(Path.Combine(t.Paths.BackupDir, "Connections-password-PC-ONE-2.txt")));
    }

    [Fact]
    public async Task A_renamed_computer_leaves_one_password_file_and_others_stay()
    {
        using var t = new TestFiles();
        var text = (await NewAsync(t, "OLD-NAME")).DefaultPasswordText!;
        File.WriteAllText(PasswordFile(t, "SOMEONE-ELSE"), "zzzzz-yyyyy-xxxxx-wwwww");

        var store = Reopened(t, "NEW-NAME");
        await store.OpenAsync();
        await store.EnsurePasswordFileAsync();
        Assert.Equal(text, File.ReadAllText(PasswordFile(t, "NEW-NAME")));
        Assert.False(File.Exists(PasswordFile(t, "OLD-NAME")));
        Assert.True(File.Exists(PasswordFile(t, "SOMEONE-ELSE")));
    }

    [Fact]
    public void A_computer_name_becomes_a_good_file_name()
    {
        using var t = new TestFiles();
        var store = new VaultStore(t.Paths) { ComputerName = "Room 1/2: \"Mac\"" };
        Assert.Equal(Path.Combine("dir", "Connections-password-Room 1_2_ _Mac_.txt"), store.PasswordFileIn("dir"));
    }

    [Fact]
    public async Task The_password_file_moves_with_the_backups_and_comes_back_with_the_gathered_ones()
    {
        using var t = new TestFiles();
        var store = await NewAsync(t);
        var text = store.DefaultPasswordText!;
        await store.BackupAsync("manual");
        var defaultDir = t.Paths.BackupDir;
        var chosen = Path.Combine(t.Root, "Chosen");

        Assert.Equal(1, await store.MoveBackupsAsync(chosen));
        Assert.Equal(text, File.ReadAllText(Path.Combine(chosen, "Connections-password-PC-ONE.txt")));
        Assert.Empty(VaultStore.PasswordFilesIn(defaultDir));

        // The chosen folder couldn't be reached: a backup (and the password file) went to the default one meanwhile.
        store.UseBackupDir(defaultDir);
        await Task.Delay(5);
        await store.BackupAsync("auto");
        Assert.Single(VaultStore.PasswordFilesIn(defaultDir));
        store.UseBackupDir(chosen);
        Assert.Equal(1, await store.GatherBackupsAsync(defaultDir));
        Assert.Equal(2, (await store.ListBackupsAsync()).Count);
        Assert.Equal(0, VaultStore.CountBackupsIn(defaultDir));
        Assert.Empty(VaultStore.PasswordFilesIn(defaultDir));
        Assert.Single(VaultStore.PasswordFilesIn(chosen));
    }

    [Fact]
    public async Task Keep_never_deletes_the_password_file()
    {
        using var t = new TestFiles();
        var store = await NewAsync(t);
        for (var i = 0; i < 3; i++) await store.BackupAsync("auto", keep: 1);
        Assert.Single(await store.ListBackupsAsync());
        Assert.True(File.Exists(PasswordFile(t)));
    }

    [Fact]
    public async Task Own_password_removes_the_password_file_when_every_backup_is_re_encrypted()
    {
        using var t = new TestFiles();
        var store = await NewAsync(t);
        var text = store.DefaultPasswordText!;
        await store.BackupAsync("manual");

        var (old, skipped) = await store.SetOwnPasswordAsync("Own-Pass-1");
        Assert.Equal(text, old);
        Assert.Equal(0, skipped);
        Assert.False(File.Exists(PasswordFile(t)));
        Assert.False(File.Exists(t.Paths.DefaultPasswordFile));
        Assert.Null(store.DefaultPasswordText);
        Assert.False(store.UsesDefaultPassword);
        Assert.True(store.IsRemembered);
        // No password file comes back with one's own password.
        await store.EnsurePasswordFileAsync();
        await store.BackupAsync("manual");
        Assert.False(File.Exists(PasswordFile(t)));
    }

    [Fact]
    public async Task Own_password_keeps_the_password_file_while_a_skipped_backup_needs_it()
    {
        using var t = new TestFiles();
        t.UseVault("classic.orkestro", "classic-key.txt");
        var store = new VaultStore(t.Paths) { ComputerName = "PC-ONE" };
        await store.OpenAsync();
        Assert.True(await store.EnsurePasswordAsync());
        var good = await store.BackupAsync("manual");
        var damaged = VaultFile.Parse(File.ReadAllText(good));
        damaged.Find("c-office")!.Password = Foreign("lost");
        File.WriteAllText(Path.Combine(t.Paths.BackupDir, "Connections-2026-01-01T00-00-00-000Z-manual.orkestro"), damaged.Serialize());

        var (_, skipped) = await store.SetOwnPasswordAsync("Own-Pass-1");
        Assert.Equal(1, skipped);
        Assert.True(File.Exists(PasswordFile(t)));
    }

    [Fact]
    public async Task A_file_on_the_old_shared_password_moves_to_one_of_its_own()
    {
        using var t = new TestFiles();
        t.UseVault("classic.orkestro", "classic-key.txt");
        var store = new VaultStore(t.Paths) { ComputerName = "PC-ONE" };
        await store.OpenAsync();
        // As 0.42-0.46 left it: cloudforest, remembered.
        await store.EnableMasterPasswordAsync(VaultStore.DefaultPassword, remember: true);
        var backup = await store.BackupAsync("manual");
        Assert.True(store.UsesOldDefaultPassword);
        Assert.Empty(VaultStore.PasswordFilesIn(t.Paths.BackupDir));

        var next = Reopened(t);
        Assert.Equal(VaultStatus.Unlocked, await next.OpenAsync());
        Assert.True(await next.EnsurePasswordAsync());
        var text = next.DefaultPasswordText!;
        Assert.False(next.UsesOldDefaultPassword);
        Assert.False(await next.CheckPasswordAsync(VaultStore.DefaultPassword));
        Assert.Equal(text, File.ReadAllText(PasswordFile(t)));
        // The backup no longer opens with the shared password.
        var b = VaultFile.Parse(File.ReadAllText(backup));
        Assert.False(VaultCrypto.CheckKey(b.Sentinel, VaultCrypto.DeriveKey(VaultStore.DefaultPassword, b.Kdf!)));
        Assert.True(VaultCrypto.CheckKey(b.Sentinel, VaultCrypto.DeriveKey(text, b.Kdf!)));
        Assert.Equal("Rdp-Secret-1", next.Decrypt(next.File.Find("c-office")!.Password!));
    }

    [Fact]
    public async Task Restoring_a_backup_never_changes_the_file_password()
    {
        using var t = new TestFiles();
        t.UseVault("classic.orkestro", "classic-key.txt");
        var store = new VaultStore(t.Paths) { ComputerName = "PC-ONE" };
        await store.OpenAsync();
        Assert.True(await store.EnsurePasswordAsync());
        var first = store.DefaultPasswordText!;
        var made = await store.BackupAsync("manual");
        var underFirst = File.ReadAllText(made);
        await store.SetOwnPasswordAsync("Own-Pass-1");
        // A backup only the first default password opens, which the program no longer knows.
        const string name = "Connections-2026-01-01T00-00-00-000Z-manual.orkestro";
        File.WriteAllText(Path.Combine(t.Paths.BackupDir, name), underFirst);

        var e = await Assert.ThrowsAsync<VaultException>(() => store.RestoreBackupAsync(name));
        Assert.Equal("Backup_NeedsPassword", e.Key);
        e = await Assert.ThrowsAsync<VaultException>(() => store.RestoreBackupAsync(name, "wrong"));
        Assert.Equal("Backup_WrongPassword", e.Key);
        Assert.Equal(VaultStatus.Unlocked, await store.RestoreBackupAsync(name, first));

        Assert.True(await store.CheckPasswordAsync("Own-Pass-1"));
        Assert.Equal("Rdp-Secret-1", store.Decrypt(store.File.Find("c-office")!.Password!));
        var reopened = Reopened(t);
        Assert.Equal(VaultStatus.Unlocked, await reopened.OpenAsync());
        Assert.Equal("Rdp-Secret-1", reopened.Decrypt(reopened.File.Find("c-office")!.Password!));
        // The other backups still open with the file's password.
        Assert.All((await reopened.ListBackupsAsync()).Where(b => b.Name != name), b =>
        {
            var f = VaultFile.Parse(File.ReadAllText(Path.Combine(t.Paths.BackupDir, b.Name)));
            Assert.True(VaultCrypto.CheckKey(f.Sentinel, VaultCrypto.DeriveKey("Own-Pass-1", f.Kdf!)));
        });
    }

    [Fact]
    public async Task Another_computers_backup_opens_with_its_password_file()
    {
        using var other = new TestFiles();
        other.UseVault("classic.orkestro", "classic-key.txt");
        var theirs = new VaultStore(other.Paths) { ComputerName = "PC-TWO" };
        await theirs.OpenAsync();
        Assert.True(await theirs.EnsurePasswordAsync());
        var backup = await theirs.BackupAsync("manual");

        using var t = new TestFiles();
        var store = await NewAsync(t);
        var mine = store.DefaultPasswordText;
        File.Copy(backup, Path.Combine(t.Paths.BackupDir, Path.GetFileName(backup)));
        File.Copy(PasswordFile(other, "PC-TWO"), PasswordFile(t, "PC-TWO"));

        Assert.Equal(VaultStatus.Unlocked, await store.RestoreBackupAsync(Path.GetFileName(backup)));
        Assert.Equal("Rdp-Secret-1", store.Decrypt(store.File.Find("c-office")!.Password!));
        Assert.Equal(mine, store.DefaultPasswordText);
        Assert.True(File.Exists(PasswordFile(t, "PC-TWO")));
    }
}
