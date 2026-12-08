using System.Text.Json.Nodes;
using Orkestro.Core.Model;
using Orkestro.Core.Vault;

namespace Orkestro.Core.Tests;

public class VaultStoreTests
{
    [Fact]
    public async Task Opens_classic_file_with_classic_key_and_reads_passwords()
    {
        using var t = new TestFiles();
        t.UseVault("classic.orkestro", "classic-key.txt");
        var store = new VaultStore(t.Paths);
        Assert.Equal(VaultStatus.Unlocked, await store.OpenAsync());
        Assert.Equal("Rdp-Secret-1", store.Decrypt(store.File.Find("c-office")!.Password!));
        Assert.Equal("Ssh-Secret-2", store.Decrypt(store.File.Find("c-web")!.Password!));
        Assert.Null(store.File.Find("c-files")!.Password);
        var trust = store.GetTrust();
        Assert.Single(trust);
        Assert.Equal("SHA256:AAAAexampleFingerprint", Json.Str(trust[0], "fingerprint"));
    }

    [Fact]
    public async Task A_file_with_a_master_password_stays_locked_until_the_password()
    {
        using var t = new TestFiles();
        t.UseVault("classic-master.orkestro");
        var store = new VaultStore(t.Paths);
        Assert.Equal(VaultStatus.Locked, await store.OpenAsync());
        Assert.True(store.HasMasterPassword);
        await Assert.ThrowsAsync<WrongPasswordException>(() => store.UnlockAsync("wrong"));
        await store.UnlockAsync("Master-Pass-3");
        Assert.Equal(VaultStatus.Unlocked, store.Status);
        Assert.Equal("Inner-4", store.Decrypt(store.File.Find("c-db")!.Password!));
        store.Lock();
        Assert.Equal(VaultStatus.Locked, store.Status);
    }

    [Fact]
    public async Task Without_a_file_a_new_one_is_made_with_this_computers_key()
    {
        using var t = new TestFiles();
        var store = new VaultStore(t.Paths);
        Assert.Equal(VaultStatus.Unlocked, await store.OpenAsync());
        Assert.True(File.Exists(t.Paths.Vault));
        Assert.True(File.Exists(t.Paths.KeyFile));
        var key = Convert.FromBase64String(File.ReadAllText(t.Paths.KeyFile));
        Assert.True(VaultCrypto.CheckKey(VaultFile.Parse(File.ReadAllText(t.Paths.Vault)).Sentinel, key));
    }

    [Fact]
    public async Task A_new_file_keeps_the_key_this_computer_already_has()
    {
        using var t = new TestFiles();
        Directory.CreateDirectory(Path.GetDirectoryName(t.Paths.KeyFile)!);
        File.WriteAllText(t.Paths.KeyFile, TestFiles.Fixture("classic-key.txt"));
        var store = new VaultStore(t.Paths);
        await store.OpenAsync();
        Assert.Equal(TestFiles.Fixture("classic-key.txt"), File.ReadAllText(t.Paths.KeyFile));
    }

    [Fact]
    public async Task Saves_changes_and_reads_them_back()
    {
        using var t = new TestFiles();
        t.UseVault("classic.orkestro", "classic-key.txt");
        var store = new VaultStore(t.Paths);
        await store.OpenAsync();
        var node = Node.NewConnection(NodeKind.Ssh, "db-02", "f-acme", 5);
        node.Host = "db-02.example.test";
        node.Password = store.Encrypt("New-Secret");
        store.File.AddNode(node);
        await store.SaveAsync();

        var again = new VaultStore(t.Paths);
        await again.OpenAsync();
        Assert.Equal("New-Secret", again.Decrypt(again.File.Find(node.Id)!.Password!));
        Assert.Equal(6, again.File.Nodes.Count);
    }

    [Fact]
    public async Task A_change_made_by_another_program_is_not_overwritten()
    {
        using var t = new TestFiles();
        t.UseVault("classic.orkestro", "classic-key.txt");
        var store = new VaultStore(t.Paths);
        await store.OpenAsync();
        // Orkestro Classic saves meanwhile.
        File.WriteAllText(t.Paths.Vault, File.ReadAllText(t.Paths.Vault).Replace("Office PC", "Office PC 2"));
        Assert.True(await store.ChangedOnDiskAsync());
        store.File.Find("c-web")!.Name = "web-02";
        await Assert.ThrowsAsync<VaultChangedOnDiskException>(() => store.SaveAsync());
        Assert.Contains("Office PC 2", File.ReadAllText(t.Paths.Vault));

        await store.ReloadAsync();
        Assert.False(await store.ChangedOnDiskAsync());
        Assert.Equal("Office PC 2", store.File.Find("c-office")!.Name);
        Assert.Equal(VaultStatus.Unlocked, store.Status);
        store.File.Find("c-web")!.Name = "web-02";
        await store.SaveAsync();
        Assert.Contains("web-02", File.ReadAllText(t.Paths.Vault));
    }

    [Fact]
    public async Task Nothing_is_written_while_read_only()
    {
        using var t = new TestFiles();
        t.UseVault("classic.orkestro", "classic-key.txt");
        var store = new VaultStore(t.Paths) { ReadOnly = true };
        await store.OpenAsync();
        var before = File.ReadAllText(t.Paths.Vault);
        store.File.Find("c-web")!.Name = "changed";
        await Assert.ThrowsAsync<VaultReadOnlyException>(() => store.SaveAsync());
        await Assert.ThrowsAsync<VaultReadOnlyException>(() => store.EnableMasterPasswordAsync("pass"));
        Assert.Equal(before, File.ReadAllText(t.Paths.Vault));
    }

    [Fact]
    public async Task A_file_made_with_an_old_key_makes_that_key_current_again()
    {
        using var t = new TestFiles();
        t.UseVault("classic.orkestro");
        var other = VaultCrypto.NewKey();
        Directory.CreateDirectory(Path.GetDirectoryName(t.Paths.KeyFile)!);
        File.WriteAllText(t.Paths.KeyFile, Convert.ToBase64String(other));
        File.WriteAllText(t.OldKeysFile, $"2026-01-01T00:00:00.000Z {TestFiles.Fixture("classic-key.txt")}\n");

        var store = new VaultStore(t.Paths);
        Assert.Equal(VaultStatus.Unlocked, await store.OpenAsync());
        Assert.Equal(TestFiles.Fixture("classic-key.txt"), File.ReadAllText(t.Paths.KeyFile));
        var old = File.ReadAllText(t.OldKeysFile);
        Assert.Contains(Convert.ToBase64String(other), old);
        Assert.DoesNotContain(TestFiles.Fixture("classic-key.txt"), old);
    }

    [Fact]
    public async Task No_key_opens_the_file_reports_it()
    {
        using var t = new TestFiles();
        t.UseVault("classic.orkestro");
        Directory.CreateDirectory(Path.GetDirectoryName(t.Paths.KeyFile)!);
        File.WriteAllText(t.Paths.KeyFile, Convert.ToBase64String(VaultCrypto.NewKey()));
        var e = await Assert.ThrowsAsync<VaultException>(() => new VaultStore(t.Paths).OpenAsync());
        Assert.Equal("Vault_NoKey", e.Key);
    }

    [Fact]
    public async Task Master_password_on_reencrypts_backups_and_removes_the_keys()
    {
        using var t = new TestFiles();
        t.UseVault("classic.orkestro", "classic-key.txt");
        var store = new VaultStore(t.Paths);
        await store.OpenAsync();
        var backup = await store.BackupAsync("manual");

        await store.EnableMasterPasswordAsync("Master-1");
        Assert.False(File.Exists(t.Paths.KeyFile));
        Assert.False(File.Exists(t.OldKeysFile));
        Assert.True(store.HasMasterPassword);
        Assert.True(store.File.Settings.MasterPassword);

        var reopened = new VaultStore(t.Paths);
        Assert.Equal(VaultStatus.Locked, await reopened.OpenAsync());
        await reopened.UnlockAsync("Master-1");
        Assert.Equal("Rdp-Secret-1", reopened.Decrypt(reopened.File.Find("c-office")!.Password!));
        Assert.NotEmpty(reopened.GetTrust());

        var b = VaultFile.Parse(File.ReadAllText(backup));
        Assert.NotNull(b.Kdf);
        var key = VaultCrypto.DeriveKey("Master-1", b.Kdf!);
        Assert.Equal("Ssh-Secret-2", VaultCrypto.Decrypt(b.Find("c-web")!.Password!, key));
        Assert.Equal(BackupAccess.Master, (await reopened.ListBackupsAsync()).First(x => x.Name == Path.GetFileName(backup)).Access);
    }

    [Fact]
    public async Task Master_password_change_and_off()
    {
        using var t = new TestFiles();
        t.UseVault("classic-master.orkestro");
        var store = new VaultStore(t.Paths);
        await store.OpenAsync();
        await store.UnlockAsync("Master-Pass-3");
        await Assert.ThrowsAsync<WrongPasswordException>(() => store.ChangeMasterPasswordAsync("wrong", "Next-2"));
        await store.ChangeMasterPasswordAsync("Master-Pass-3", "Next-2");

        var reopened = new VaultStore(t.Paths);
        await reopened.OpenAsync();
        await reopened.UnlockAsync("Next-2");
        // Turning it off asks for it: a wrong one changes nothing (the open file alone is not enough).
        await Assert.ThrowsAsync<WrongPasswordException>(() => reopened.DisableMasterPasswordAsync("wrong"));
        Assert.True(reopened.HasMasterPassword);
        Assert.False(File.Exists(t.Paths.KeyFile));
        Assert.Equal(VaultStatus.Locked, await new VaultStore(t.Paths).OpenAsync());
        await reopened.DisableMasterPasswordAsync("Next-2");
        Assert.False(reopened.HasMasterPassword);
        Assert.True(File.Exists(t.Paths.KeyFile));

        var plain = new VaultStore(t.Paths);
        Assert.Equal(VaultStatus.Unlocked, await plain.OpenAsync());
        Assert.Equal("Inner-4", plain.Decrypt(plain.File.Find("c-db")!.Password!));
        Assert.False(plain.File.Settings.MasterPassword);
    }

    [Fact]
    public async Task Backups_are_listed_newest_first_and_pruned()
    {
        using var t = new TestFiles();
        t.UseVault("classic.orkestro", "classic-key.txt");
        var store = new VaultStore(t.Paths);
        await store.OpenAsync();
        for (var i = 0; i < 4; i++)
        {
            await store.BackupAsync("auto", keep: 2);
            await Task.Delay(5);
        }
        await store.BackupAsync("before-0.1");
        var list = await store.ListBackupsAsync();
        Assert.Equal(2, list.Count(b => b.Kind == BackupKind.Auto));
        var update = Assert.Single(list, b => b.Kind == BackupKind.Update);
        Assert.Equal("0.1", update.Version);
        Assert.Equal(BackupKind.Update, list[0].Kind);
        Assert.All(list, b => Assert.Equal(BackupAccess.Key, b.Access));
        Assert.Matches(@"^Connections-\d{4}-\d{2}-\d{2}T\d{2}-\d{2}-\d{2}-\d{3}Z-auto\.orkestro$", list[1].Name);
    }

    [Fact]
    public async Task Automatic_backup_only_when_due()
    {
        using var t = new TestFiles();
        t.UseVault("classic.orkestro", "classic-key.txt");
        var store = new VaultStore(t.Paths);
        await store.OpenAsync();
        Assert.NotNull(await store.AutoBackupIfDueAsync("daily", 7));
        Assert.Null(await store.AutoBackupIfDueAsync("daily", 7));
        Assert.NotNull(await store.AutoBackupIfDueAsync("daily", 7, DateTimeOffset.UtcNow.AddDays(2)));
        Assert.NotNull(await store.AutoBackupIfDueAsync("launch", 7));
    }

    [Fact]
    public async Task Backup_before_a_new_version_once()
    {
        using var t = new TestFiles();
        t.UseVault("classic.orkestro", "classic-key.txt");
        var store = new VaultStore(t.Paths);
        await store.OpenAsync();
        Assert.NotNull(await store.BackupIfNewVersionAsync("0.1"));
        Assert.Null(await store.BackupIfNewVersionAsync("0.1"));
        Assert.NotNull(await store.BackupIfNewVersionAsync("0.2"));
    }

    [Fact]
    public async Task Restore_keeps_a_copy_of_the_current_file()
    {
        using var t = new TestFiles();
        t.UseVault("classic.orkestro", "classic-key.txt");
        var store = new VaultStore(t.Paths);
        await store.OpenAsync();
        var backup = Path.GetFileName(await store.BackupAsync("manual"));
        store.File.Find("c-web")!.Name = "renamed";
        await store.SaveAsync();

        Assert.Equal(VaultStatus.Unlocked, await store.RestoreBackupAsync(backup));
        Assert.Equal("web-01", store.File.Find("c-web")!.Name);
        var list = await store.ListBackupsAsync();
        Assert.Contains(list, b => b.Kind == BackupKind.Restore);
    }

    [Fact]
    public async Task A_backup_with_an_unknown_key_is_refused_and_nothing_changes()
    {
        using var t = new TestFiles();
        t.UseVault("classic.orkestro", "classic-key.txt");
        var store = new VaultStore(t.Paths);
        await store.OpenAsync();
        Directory.CreateDirectory(t.Paths.BackupDir);
        var foreign = VaultFile.CreateNew(VaultCrypto.NewKey());
        const string name = "Connections-2026-01-01T00-00-00-000Z-manual.orkestro";
        File.WriteAllText(Path.Combine(t.Paths.BackupDir, name), foreign.Serialize());
        var before = File.ReadAllText(t.Paths.Vault);

        Assert.Equal(BackupAccess.OtherKey, (await store.ListBackupsAsync()).Single(b => b.Name == name).Access);
        var e = await Assert.ThrowsAsync<VaultException>(() => store.RestoreBackupAsync(name));
        Assert.Equal("Backup_OtherKey", e.Key);
        Assert.Equal(before, File.ReadAllText(t.Paths.Vault));
        await Assert.ThrowsAsync<ArgumentException>(() => store.RestoreBackupAsync("../Connections.orkestro"));
    }

    [Fact]
    public async Task Remembered_server_keys_are_saved_encrypted()
    {
        using var t = new TestFiles();
        var store = new VaultStore(t.Paths);
        await store.OpenAsync();
        await store.SaveTrustAsync([new JsonObject { ["kind"] = "ssh", ["host"] = "srv.example.test", ["port"] = 22, ["fingerprint"] = "SHA256:x" }]);
        Assert.DoesNotContain("srv.example.test", File.ReadAllText(t.Paths.Vault));
        var again = new VaultStore(t.Paths);
        await again.OpenAsync();
        Assert.Equal("srv.example.test", Json.Str(again.GetTrust().Single(), "host"));
    }
}
