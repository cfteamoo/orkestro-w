using System.Diagnostics;

namespace Orkestro.Services;

/// <summary>
/// Is Orkestro Classic (the Electron app) open? Both apps work with the same connections file;
/// while Classic is open this app only reads it, so neither overwrites the other's changes.
/// Classic's program is also Orkestro.exe, but in another folder.
/// </summary>
public static class ClassicWatch
{
    public static bool IsClassicRunning()
    {
        var own = Environment.ProcessPath ?? "";
        var ownId = Environment.ProcessId;
        foreach (var p in Process.GetProcessesByName("Orkestro"))
        {
            try
            {
                if (p.Id == ownId) continue;
                var path = p.MainModule?.FileName;
                if (path is null) continue;
                if (!string.Equals(path, own, StringComparison.OrdinalIgnoreCase)) return true;
            }
            catch (Exception)
            {
                // another user's process, or it just ended
            }
            finally
            {
                p.Dispose();
            }
        }
        return false;
    }

    /// <summary>Another copy of this app (the same program file), if one is running.</summary>
    public static Process? FindOtherInstance()
    {
        var own = Environment.ProcessPath ?? "";
        foreach (var p in Process.GetProcessesByName("Orkestro"))
        {
            try
            {
                if (p.Id != Environment.ProcessId && string.Equals(p.MainModule?.FileName, own, StringComparison.OrdinalIgnoreCase)) return p;
            }
            catch (Exception)
            {
                // not ours
            }
            p.Dispose();
        }
        return null;
    }
}
