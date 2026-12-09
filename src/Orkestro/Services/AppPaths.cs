using System.Reflection;
using Orkestro.Core.Vault;

namespace Orkestro.Services;

/// <summary>
/// Where things are: Documents\Orkestro (connections file, backups), %APPDATA%\Orkestro (keys,
/// this app's small files in WinUI) and %LOCALAPPDATA%\Orkestro\WinUI (log, terminal data).
/// Orkestro Classic keeps its own folders (Orkestro Classic); the file formats are the same.
/// </summary>
public static class AppPaths
{
    public static string DocumentsFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Orkestro");

    public static string VaultFile => Path.Combine(DocumentsFolder, "Connections.orkestro");

    public static string BackupFolder => Path.Combine(DocumentsFolder, "Backups");

    /// <summary>%APPDATA%\Orkestro: vault.key and vault.key.old.</summary>
    public static string SharedAppData =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Orkestro");

    /// <summary>This app's own small files (version, window position).</summary>
    public static string OwnAppData => Path.Combine(SharedAppData, "WinUI");

    /// <summary>
    /// Written when the user turns the master password off in Settings → Security (0.40) or answers "Not now"
    /// when it is asked for at the start (0.41): then it is not asked for at the start any more.
    /// </summary>
    public static string MasterPasswordTurnedOffFile => Path.Combine(OwnAppData, "master-password-turned-off");

    /// <summary>The log and the WebView2 data of the terminal.</summary>
    public static string OwnLocalData =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Orkestro", "WinUI");

    public static VaultPaths Vault => new(
        VaultFile,
        Path.Combine(SharedAppData, "vault.key"),
        BackupFolder,
        Path.Combine(OwnAppData, "last-version"));

    /// <summary>"0.1" for 0.1.0.0.</summary>
    public static string Version
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v is null ? "0.0" : $"{v.Major}.{v.Minor}";
        }
    }

    public const string Repository = "cfteamoo/orkestro-w";

    public const string RepositoryUrl = "https://github.com/" + Repository;

    public const string ReleasesUrl = RepositoryUrl + "/releases";
}
