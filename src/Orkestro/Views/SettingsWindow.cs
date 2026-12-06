using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Orkestro.Services;
using Windows.Graphics;
using WinRT.Interop;

namespace Orkestro.Views;

/// <summary>
/// The settings in a small window of their own (about 660 × 480), owned by the main window: it
/// stays above it and has no taskbar button. One at a time.
/// </summary>
public sealed partial class SettingsWindow : Window
{
    private static SettingsWindow? _open;
    private readonly SettingsView _view;

    private SettingsWindow(MainWindow main)
    {
        Title = L.T("Settings_Title");
        _view = new SettingsView(main) { RequestedTheme = main.ActualTheme };
        Content = _view;
        try
        {
            AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Orkestro.ico"));
        }
        catch (Exception e)
        {
            Log.Error("settings icon", e);
        }
        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.IsMinimizable = false;
            p.IsMaximizable = false;
        }

        // Centred over the main window, in its screen's pixels.
        var scale = main.XamlRoot?.RasterizationScale ?? 1.0;
        var size = new SizeInt32((int)(660 * scale), (int)(480 * scale));
        var pos = main.AppWindow.Position;
        var mainSize = main.AppWindow.Size;
        AppWindow.MoveAndResize(new RectInt32(
            pos.X + Math.Max(0, (mainSize.Width - size.Width) / 2),
            pos.Y + Math.Max(0, (mainSize.Height - size.Height) / 3),
            size.Width,
            size.Height));

        SetWindowLongPtr(WindowNative.GetWindowHandle(this), GwlpHwndParent, main.Hwnd);
        Closed += (_, _) => _open = null;
    }

    public static void ShowFor(MainWindow main)
    {
        _open ??= new SettingsWindow(main);
        _open.Activate();
    }

    /// <summary>Show the file as it is now (after it was read again, the theme changed…).</summary>
    public static void RefreshOpen()
    {
        if (_open is null || App.Window is not { } main) return;
        _open._view.RequestedTheme = main.ActualTheme;
        _open._view.Refresh();
    }

    public static void CloseOpen() => _open?.Close();

    private const int GwlpHwndParent = -8;

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int index, IntPtr value);
}
