using Orkestro.Core.Vault;

namespace Orkestro.Core.Tests;

/// <summary>Another folder for the backups (Settings → Backups → Change…).</summary>
public class BackupFolderTests
{
    private static async Task<VaultStore> WithBackupsAsync(TestFiles t, int count)
    {
        t.UseVault("classic.orkestro", "classic-key.txt");
        var store = new VaultStore(t.Paths);
        await store.OpenAsync();
        for (var i = 0; i < count; i++)
        {
            await store.BackupAsync("manual");
            await Task.Delay(5);
        }
        return store;
    }

    [Fact]
    public async Task Backups_move_to_the_new_folder_and_are_made_there()
    {
        using var t = new TestFiles();
        var store = await WithBackupsAsync(t, 2);
        var old = t.Paths.BackupDir;
        File.WriteAllText(Path.Combine(old, "notes.txt"), "not a backup");
        var target = Path.Combine(Path.GetDirectoryName(old)!, "Elsewhere", "Backups of Orkestro");

        Assert.Equal(2, await store.MoveBackupsAsync(target));
        Assert.Equal(target, store.Paths.BackupDir);
        Assert.Equal(2, (await store.ListBackupsAsync()).Count);
        Assert.Equal(2, Directory.GetFiles(target, "Connections-*.orkestro").Length);
        Assert.Empty(Directory.GetFiles(old, "Connections-*.orkestro"));
        Assert.True(File.Exists(Path.Combine(old, "notes.txt")));

        var made = await store.BackupAsync("manual");
        Assert.Equal(target, Path.GetDirectoryName(made));
        Assert.Equal(VaultStatus.Unlocked, await store.RestoreBackupAsync(Path.GetFileName(made)));
    }

    [Fact]
    public async Task A_backup_already_in_the_new_folder_is_kept()
    {
        using var t = new TestFiles();
        var store = await WithBackupsAsync(t, 1);
        var name = (await store.ListBackupsAsync())[0].Name;
        var target = Path.Combine(Path.GetDirectoryName(t.Paths.BackupDir)!, "Elsewhere");
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, name), "already there");

        Assert.Equal(0, await store.MoveBackupsAsync(target));
        Assert.Equal("already there", File.ReadAllText(Path.Combine(target, name)));
        Assert.True(File.Exists(Path.Combine(t.Paths.BackupDir, name)));
    }

    [Fact]
    public async Task Backups_within_one_millisecond_get_their_own_names()
    {
        using var t = new TestFiles();
        var store = await WithBackupsAsync(t, 0);
        var names = new HashSet<string>();
        for (var i = 0; i < 5; i++) names.Add(Path.GetFileName(await store.BackupAsync("auto", keep: 10)));
        Assert.Equal(5, names.Count);
    }

    [Fact]
    public async Task The_same_folder_moves_nothing()
    {
        using var t = new TestFiles();
        var store = await WithBackupsAsync(t, 1);
        Assert.Equal(0, await store.MoveBackupsAsync(t.Paths.BackupDir + Path.DirectorySeparatorChar));
        Assert.Single(await store.ListBackupsAsync());
    }

    [Fact]
    public async Task Using_a_folder_lists_its_backups_without_moving_any()
    {
        using var t = new TestFiles();
        var store = await WithBackupsAsync(t, 1);
        var other = Path.Combine(Path.GetDirectoryName(t.Paths.BackupDir)!, "Empty");
        store.UseBackupDir(other);
        Assert.Empty(await store.ListBackupsAsync());
        Assert.Single(Directory.GetFiles(t.Paths.BackupDir, "Connections-*.orkestro"));
    }
}
