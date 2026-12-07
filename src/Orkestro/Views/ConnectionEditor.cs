using Orkestro.Core.Model;

namespace Orkestro.Views;

/// <summary>The properties of a folder or connection. Changes go into the given node only on Save.</summary>
public static class ConnectionEditor
{
    public static readonly string[] Resolutions = ["window", "1280x720", "1366x768", "1600x900", "1920x1080", "2560x1440"];
    public static readonly int[] Zooms = [50, 75, 90, 100, 110, 125, 150, 175, 200];

    /// <summary>The connection window (inside the main window); true when saved.</summary>
    public static Task<bool> EditAsync(MainWindow w, Node node, bool isNew)
    {
        var sheet = new ConnectionSheet(w, node, isNew);
        return w.ShowSheet(sheet) ? sheet.Result : Task.FromResult(false);
    }

    public static string ResolutionText(string r) => r == "window" ? L.T("Resolution_Window") : r.Replace("x", " × ");

    public static string SoundText(string s) => s switch
    {
        "local" => L.T("Sound_Local"),
        "remote" => L.T("Sound_Remote"),
        _ => L.T("Sound_Off"),
    };

    public static string TerminalThemeText(string t) => t switch
    {
        "light" => L.T("Terminal_Light"),
        "app" => L.T("Terminal_App"),
        _ => L.T("Terminal_Dark"),
    };
}
