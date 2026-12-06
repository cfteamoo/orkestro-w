using System.Globalization;
using Microsoft.UI.Windowing;
using Windows.Graphics;

namespace Orkestro.Services;

/// <summary>The window's position and size between launches (%APPDATA%\Orkestro\WinUI\window.txt).</summary>
public static class WindowPlacement
{
    private static string FilePath => Path.Combine(AppPaths.OwnAppData, "window.txt");

    public static void Restore(AppWindow window)
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var p = File.ReadAllText(FilePath).Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (p.Length >= 5)
                {
                    var r = new RectInt32(
                        int.Parse(p[0], CultureInfo.InvariantCulture), int.Parse(p[1], CultureInfo.InvariantCulture),
                        int.Parse(p[2], CultureInfo.InvariantCulture), int.Parse(p[3], CultureInfo.InvariantCulture));
                    // Only where a screen still is (a monitor may have been unplugged).
                    var area = DisplayArea.GetFromRect(r, DisplayAreaFallback.None);
                    if (area is not null && r.Width >= 600 && r.Height >= 400)
                    {
                        window.MoveAndResize(r);
                        if (p[4] == "max" && window.Presenter is OverlappedPresenter op) op.Maximize();
                        return;
                    }
                }
            }
        }
        catch (Exception e)
        {
            Log.Error("restore window", e);
        }

        var display = DisplayArea.GetFromWindowId(window.Id, DisplayAreaFallback.Primary).WorkArea;
        var w = Math.Min(1280, display.Width - 80);
        var h = Math.Min(800, display.Height - 80);
        window.MoveAndResize(new RectInt32(display.X + (display.Width - w) / 2, display.Y + (display.Height - h) / 2, w, h));
    }

    public static void Save(AppWindow window)
    {
        try
        {
            var max = window.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Maximized };
            if (window.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized }) return;
            var pos = window.Position;
            var size = window.Size;
            Directory.CreateDirectory(AppPaths.OwnAppData);
            File.WriteAllText(FilePath, string.Create(CultureInfo.InvariantCulture, $"{pos.X} {pos.Y} {size.Width} {size.Height} {(max ? "max" : "normal")}"));
        }
        catch (Exception e)
        {
            Log.Error("save window", e);
        }
    }
}
