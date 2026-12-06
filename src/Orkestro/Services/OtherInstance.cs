using System.Diagnostics;

namespace Orkestro.Services;

/// <summary>Another copy of this app: a second launch brings the first one forward.</summary>
public static class OtherInstance
{
    /// <summary>The other copy (the same program file), if one is running.</summary>
    public static Process? Find()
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
                // another user's process, or it just ended
            }
            p.Dispose();
        }
        return null;
    }
}
