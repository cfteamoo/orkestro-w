using System.Text.Json.Nodes;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Orkestro.Host;
using Orkestro.Services;
using Windows.Graphics;
using Windows.UI;
using WinRT.Interop;

namespace Orkestro;

/// <summary>
/// Settings in a window of their own, as in Windows programs: the same page as the main window
/// (index.html#settings), owned by it (above it, minimized with it), Windows' own title bar.
/// </summary>
public sealed class SettingsWindow : Window, IHostWindow
{
    private readonly MainWindow _main;
    private readonly Bridge _bridge;
    private readonly WebView2 _web = new();
    private readonly Grid _root = new();
    private bool _shown;

    public SettingsWindow(MainWindow main, Bridge bridge, string? section)
    {
        _main = main;
        _bridge = bridge;
        Hwnd = WindowNative.GetWindowHandle(this);
        Win32.Cloak(Hwnd, true);
        Mica = MicaController.IsSupported();
        if (Mica) SystemBackdrop = new MicaBackdrop();
        _root.Children.Add(_web);
        Content = _root;
        Title = "Orkestro";
        try
        {
            AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Orkestro.ico"));
        }
        catch (Exception e)
        {
            Log.Error("icon", e);
        }
        Win32.SetOwner(Hwnd, main.Hwnd);
        if (AppWindow.Presenter is OverlappedPresenter op)
        {
            op.IsMinimizable = false;
            op.IsMaximizable = false;
            op.PreferredMinimumWidth = 560;
            op.PreferredMinimumHeight = 420;
        }
        PlaceOverMain();
        ApplyColors();

        var started = false;
        _root.Loaded += async (_, _) =>
        {
            if (started) return;
            started = true;
            var hash = "#settings" + (section is { Length: > 0 } ? ":" + section : "");
            if (!await PageSetup.StartAsync(_web, this, bridge, DispatcherQueue, hash)) Close();
            else ApplyColors();
        };
        // Shown even if the page never says it's ready.
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(3);
        timer.IsRepeating = false;
        timer.Tick += (_, _) => PageReady();
        timer.Start();
        Closed += (_, _) => _bridge.Detach(this);
    }

    public IntPtr Hwnd { get; }

    public bool IsMain => false;

    public bool Mica { get; }

    public double CaptionWidth => 0;

    /// <summary>Asked for again: to the front, at this section.</summary>
    public void Show(string? section)
    {
        _bridge.EmitTo(this, "settings.section", section);
        Activate();
    }

    /// <summary>620 × 650 like the dialog it replaces, centred over the main window.</summary>
    private void PlaceOverMain()
    {
        try
        {
            var scale = Math.Max(1, GetDpiForWindow(_main.Hwnd)) / 96.0;
            int w = (int)(660 * scale), h = (int)(700 * scale);
            var m = _main.AppWindow.Position;
            var ms = _main.AppWindow.Size;
            AppWindow.MoveAndResize(new RectInt32(m.X + (ms.Width - w) / 2, m.Y + Math.Max(0, (ms.Height - h) / 2), w, h));
        }
        catch (Exception e)
        {
            Log.Error("settings window place", e);
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    public void ApplyColors()
    {
        try
        {
            var dark = _main.Dark;
            AppWindow.TitleBar.PreferredTheme = dark ? TitleBarTheme.Dark : TitleBarTheme.Light;
            _root.RequestedTheme = dark ? ElementTheme.Dark : ElementTheme.Light;
            var background = dark ? Color.FromArgb(255, 0x1e, 0x1e, 0x1e) : Colors.White;
            _root.Background = Mica ? null : new SolidColorBrush(background);
            _web.DefaultBackgroundColor = Mica ? Colors.Transparent : background;
            if (_web.CoreWebView2 is { } core) core.Profile.PreferredColorScheme = MainWindow.ColorScheme(_main.ThemeSetting);
        }
        catch (Exception e)
        {
            Log.Error("settings colours", e);
        }
    }

    public void PageReady()
    {
        if (_shown) return;
        _shown = true;
        Win32.Cloak(Hwnd, false);
    }

    public void SetTitleText(string title) => Title = title;

    public void SetRegions(JsonObject regions)
    {
        // Windows' own title bar: nothing of the page moves this window.
    }

    public void SetDialogOpen(bool open)
    {
        // No Remote Desktop pictures here.
    }

    public void SystemDialog(bool open)
    {
    }

    public void SetTabBarColor(string? color)
    {
    }

    public void ToggleMaximize()
    {
    }

    public void ToggleFullScreen()
    {
    }

    public void RequestClose() => Close();
}
