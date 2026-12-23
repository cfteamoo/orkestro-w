using System.Runtime.InteropServices;
using System.Text;

namespace Orkestro.Services;

/// <summary>Which of the window's parts Windows sends the keys to; WinUI's own focus can say otherwise.</summary>
public static class KeyboardFocus
{
    /// <summary>Do the keys go to a WebView2's page?</summary>
    public static bool InWebPage()
    {
        var window = GetFocus();
        if (window == IntPtr.Zero) return false;
        var name = new StringBuilder(64);
        return GetClassName(window, name, name.Capacity) > 0 && name.ToString().StartsWith("Chrome_", StringComparison.Ordinal);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetFocus();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int size);
}
