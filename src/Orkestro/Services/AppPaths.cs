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

    /// <summary>Documents\Orkestro\Backups: where backups go unless another folder is chosen.</summary>
    public static string DefaultBackupFolder => Path.Combine(DocumentsFolder, "Backups");

    /// <summary>
    /// The folder chosen in Settings → Backups (owner, 0.43), kept on this computer only: a path of this computer
    /// means nothing in the connections file on another one, or on the Mac.
    /// </summary>
    public static string BackupFolderChoiceFile => Path.Combine(OwnAppData, "backup-folder");

    /// <summary>
    /// Settings → General → Documentation (1.14), kept on this computer only: its folders are paths of this
    /// computer (as the backup folder's).
    /// </summary>
    public static string DocsSettingsFile => Path.Combine(OwnAppData, "documentation.json");

    /// <summary>The folder chosen in Settings → Backups, or null for the default one.</summary>
    public static string? ChosenBackupFolder
    {
        get
        {
            try
            {
                return File.Exists(BackupFolderChoiceFile) && File.ReadAllText(BackupFolderChoiceFile).Trim() is { Length: > 0 } dir ? dir : null;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Where backups are made: the chosen folder, or the default one when none is chosen or the chosen one can't be
    /// reached now (a drive taken out, a network down), so a backup is never lost (owner, 0.43). Looked for away from
    /// the window and not for long (1.16): Windows waits for a network folder that doesn't answer half a minute or
    /// more, and the program showed no window at its start meanwhile.
    /// </summary>
    public static async Task<string> BackupFolderAsync()
    {
        if (ChosenBackupFolder is not { } chosen) return DefaultBackupFolder;
        try
        {
            if (await Task.Run(() => Reachable(chosen)).WaitAsync(TimeSpan.FromSeconds(5))) return chosen;
            Log.Info("backups: the chosen folder can't be reached, the default one is used");
        }
        catch (TimeoutException)
        {
            Log.Info("backups: the chosen folder doesn't answer, the default one is used");
        }
        return DefaultBackupFolder;
    }

    /// <summary>The folder is there, or can be made (its drive is there).</summary>
    private static bool Reachable(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Settings → Backups → Change…: the chosen folder, or null (the default one).</summary>
    public static void ChooseBackupFolder(string? dir)
    {
        if (dir is null || SamePath(dir, DefaultBackupFolder))
        {
            if (File.Exists(BackupFolderChoiceFile)) File.Delete(BackupFolderChoiceFile);
            return;
        }
        Directory.CreateDirectory(OwnAppData);
        File.WriteAllText(BackupFolderChoiceFile, dir);
    }

    public static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>%APPDATA%\Orkestro: vault.key and vault.key.old.</summary>
    public static string SharedAppData =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Orkestro");

    /// <summary>This app's own small files (version, window position).</summary>
    public static string OwnAppData => Path.Combine(SharedAppData, "WinUI");

    /// <summary>The log and the WebView2 data of the terminal.</summary>
    public static string OwnLocalData =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Orkestro", "WinUI");

    /// <summary>%TEMP%\Orkestro: files opened from servers, connection files for mstsc, the installer of an update.</summary>
    public static string TempFolder => Path.Combine(Path.GetTempPath(), "Orkestro");

    public static string TempFiles => Path.Combine(TempFolder, "Files");

    public static string TempMstsc => Path.Combine(TempFolder, "Mstsc");

    public static string TempUpdate => Path.Combine(TempFolder, "Update");

    /// <summary>The backups are in the default folder until a chosen one is found (<see cref="BackupFolderAsync"/>).</summary>
    public static VaultPaths Vault => new(
        VaultFile,
        Path.Combine(SharedAppData, "vault.key"),
        DefaultBackupFolder,
        Path.Combine(OwnAppData, "last-version"));

    /// <summary>
    /// This build's version as VERSION has it: "0.58", "1.1-beta2", "1.1" (the workflow passes it as the informational
    /// version; the assembly's own number has no room for "-beta2").
    /// </summary>
    public static string Version { get; } = ReadVersion();

    private static string ReadVersion()
    {
        var info = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (info is { Length: > 0 })
        {
            var plus = info.IndexOf('+');
            return plus >= 0 ? info[..plus] : info;
        }
        var v = Assembly.GetExecutingAssembly().GetName().Version;
        return v is null ? "0.0" : $"{v.Major}.{v.Minor}";
    }

    /// <summary>The version for people: "1.1 beta 2".</summary>
    public static string DisplayVersion => Orkestro.Core.Updates.Releases.Display(Version);

    public const string Repository = "cfteamoo/orkestro-w";

    public const string RepositoryUrl = "https://github.com/" + Repository;

    public const string ReleasesUrl = RepositoryUrl + "/releases";
}
