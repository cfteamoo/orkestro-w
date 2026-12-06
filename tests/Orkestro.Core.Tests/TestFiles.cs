using Orkestro.Core.Vault;

namespace Orkestro.Core.Tests;

/// <summary>A temporary folder laid out like Documents\Orkestro and %APPDATA%\Orkestro; removed afterwards.</summary>
public sealed class TestFiles : IDisposable
{
    public TestFiles()
    {
        Root = Path.Combine(Path.GetTempPath(), "orkestro-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        Paths = new VaultPaths(
            Path.Combine(Root, "Documents", "Orkestro", "Connections.orkestro"),
            Path.Combine(Root, "AppData", "Orkestro", "vault.key"),
            Path.Combine(Root, "Documents", "Orkestro", "Backups"),
            Path.Combine(Root, "AppData", "Orkestro", "WinUI", "last-version"));
    }

    public string Root { get; }

    public VaultPaths Paths { get; }

    public string OldKeysFile => Paths.KeyFile + ".old";

    public static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    /// <summary>Put a fixture in place as the connections file (and its key, if given).</summary>
    public void UseVault(string fixture, string? keyFixture = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Paths.Vault)!);
        File.WriteAllText(Paths.Vault, Fixture(fixture));
        if (keyFixture is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Paths.KeyFile)!);
            File.WriteAllText(Paths.KeyFile, Fixture(keyFixture));
        }
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // best effort
        }
    }

    /// <summary>The repository's root (for tests that read the app's sources).</summary>
    public static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Orkestro.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Orkestro.slnx not found above the test folder");
    }
}
