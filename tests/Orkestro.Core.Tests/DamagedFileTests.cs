using Orkestro.Core.Vault;

namespace Orkestro.Core.Tests;

/// <summary>1.16: the connections file can't be opened — a backup takes its place, and the damaged file is kept.</summary>
public class DamagedFileTests
{
    private static async Task<(VaultStore Store, string Backup)> WithBackupAsync(TestFiles t, string? own = null)
    {
        t.UseVault("classic.orkestro", "classic-key.txt");
        var store = new VaultStore(t.Paths);
        await store.OpenAsync();
        await store.EnsurePasswordAsync();
        if (own is not null) await store.SetOwnPasswordAsync(own);
        return (store, await store.BackupAsync("manual"));
    }

    private static string? Kept(TestFiles t) =>
        Directory.GetFiles(Path.GetDirectoryName(t.Paths.Vault)!, "Connections-damaged-*.orkestro").SingleOrDefault();

    [Theory]
    [InlineData("")]
    [InlineData("{\"app\":\"orkestro\",\"schema\":2,\"nodes\":[{\"id\":")]
    [InlineData("{}")]
    public async Task A_backup_opens_in_place_of_a_damaged_file_without_a_question(string damaged)
    {
        using var t = new TestFiles();
        var (_, backup) = await WithBackupAsync(t, "Own-1");
        File.WriteAllText(t.Paths.Vault, damaged);

        var store = new VaultStore(t.Paths);
        await Assert.ThrowsAsync<VaultFormatException>(store.OpenAsync);
        Assert.Single(await store.ListBackupsAsync());
        var kept = await store.PutBackupInPlaceAsync(backup);
        // This computer remembers the password: open at once.
        Assert.Equal(VaultStatus.Unlocked, await store.OpenAsync());
        Assert.Equal("Rdp-Secret-1", store.Decrypt(store.File.Find("c-office")!.Password!));
        await store.SaveAsync();
        Assert.Equal(damaged, File.ReadAllText(Kept(t)!));
        Assert.Equal(Path.GetFileName(Kept(t)), kept);
    }

    [Fact]
    public async Task Without_the_remembered_password_the_lock_screen_asks_for_it()
    {
        using var t = new TestFiles();
        var (_, backup) = await WithBackupAsync(t, "Own-1");
        File.Delete(t.Paths.MasterKeyFile);
        File.WriteAllText(t.Paths.Vault, "damaged");
        var store = new VaultStore(t.Paths);
        await store.PutBackupInPlaceAsync(backup);
        Assert.Equal(VaultStatus.Locked, await store.OpenAsync());
        await store.UnlockAsync("Own-1");
        Assert.NotNull(store.File.Find("c-office"));
    }

    [Fact]
    public async Task A_damaged_backup_or_one_of_an_unknown_key_changes_nothing()
    {
        using var t = new TestFiles();
        t.UseVault("classic.orkestro", "classic-key.txt");
        var store = new VaultStore(t.Paths);
        await store.OpenAsync();
        var backup = await store.BackupAsync("manual"); // no password: only the key file opens it
        File.WriteAllText(t.Paths.Vault, "damaged");
        File.WriteAllText(t.Paths.KeyFile, Convert.ToBase64String(VaultCrypto.NewKey()));
        var broken = Path.Combine(t.Root, "broken.orkestro");
        File.WriteAllText(broken, "{ not a file");

        store = new VaultStore(t.Paths);
        await Assert.ThrowsAsync<VaultFormatException>(() => store.PutBackupInPlaceAsync(broken));
        var e = await Assert.ThrowsAsync<VaultException>(() => store.PutBackupInPlaceAsync(backup));
        Assert.Equal("Backup_OtherKey", e.Key);
        Assert.Equal("damaged", File.ReadAllText(t.Paths.Vault));
        Assert.Null(Kept(t));
    }
}
