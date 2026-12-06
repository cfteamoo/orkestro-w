using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.Web.WebView2.Core;
using Orkestro.Host;
using Orkestro.Services;
using Windows.Graphics;
using Windows.UI;
using WinRT.Interop;

namespace Orkestro;

/// <summary>
/// The window: the interface is a page (web\, shared with Orkestro Classic) in WebView2 filling the
/// whole window; the tab bar is also the title bar, with Windows' minimize / maximize / close over
/// its right end. On Windows 11 the window has Windows' Mica background, which shows through the
/// sidebar and the tab bar. The connections file, SSH and Remote Desktop are native (Host\*).
/// </summary>
public sealed partial class MainWindow : Window, IHostWindow
{
    private readonly Bridge _bridge;
    private readonly VaultApi _vault;
    private readonly SshApi _ssh;
    private readonly RdpApi _rdp;
    private readonly DispatcherQueueTimer _showTimer;
    private readonly DispatcherQueueTimer _hideTimer;
    private SettingsWindow? _settings;
    private bool _pageDialog;
    private int _systemDialogs;
    private string? _tabBarColor;
    private bool _closeConfirmed;
    private bool _started;
    private bool _shown;

    public MainWindow()
    {
        InitializeComponent();
        Hwnd = WindowNative.GetWindowHandle(this);
        Title = "Orkestro";
        try
        {
            AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Orkestro.ico"));
        }
        catch (Exception e)
        {
            Log.Error("icon", e);
        }

        // Unseen until the page has drawn itself: no empty window at start.
        Win32.Cloak(Hwnd, true);
        _showTimer = DispatcherQueue.CreateTimer();
        _showTimer.Interval = TimeSpan.FromSeconds(4);
        _showTimer.IsRepeating = false;
        _showTimer.Tick += (_, _) => PageReady();
        _showTimer.Start();

        // Windows 11's Mica background (Windows 10: the page's own colours).
        Mica = MicaController.IsSupported();
        if (Mica) SystemBackdrop = new MicaBackdrop();

        // No title bar of Windows: the page's tab bar is it (like Chrome).
        AppWindow.TitleBar.ExtendsContentIntoTitleBar = true;
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Standard;
        if (AppWindow.Presenter is OverlappedPresenter op)
        {
            op.PreferredMinimumWidth = 760;
            op.PreferredMinimumHeight = 480;
        }
        WindowPlacement.Restore(AppWindow);

        _bridge = new Bridge(DispatcherQueue);
        _vault = new VaultApi(this, _bridge);
        _ssh = new SshApi(_vault, _bridge, DispatcherQueue);
        _rdp = new RdpApi(this, _vault, _bridge);
        _ = new AppApi(this, _bridge);

        // A dialog of the page: the Remote Desktop pictures hide a moment after their snapshot is in the page.
        _hideTimer = DispatcherQueue.CreateTimer();
        _hideTimer.Interval = TimeSpan.FromMilliseconds(60);
        _hideTimer.IsRepeating = false;
        _hideTimer.Tick += (_, _) => _rdp.UpdateAll();
        ApplyColors();

        Root.Loaded += async (_, _) =>
        {
            if (_started) return;
            _started = true;
            if (!await PageSetup.StartAsync(Web, this, _bridge, DispatcherQueue)) Close();
            else ApplyColors();
        };
        // The Remote Desktop windows are separate windows: they follow this one.
        AppWindow.Changed += (_, e) =>
        {
            if (e.DidPositionChange || e.DidSizeChange || e.DidPresenterChange) _rdp.UpdateAll(moved: true);
            if (e.DidSizeChange || e.DidPresenterChange) _bridge.EmitTo(this, "app.caption", new { width = CaptionWidth });
            if (e.DidPresenterChange) _bridge.EmitTo(this, "app.fullScreenChanged", AppWindow.Presenter.Kind == AppWindowPresenterKind.FullScreen);
        };
        AppWindow.Closing += OnClosing;
        Closed += OnClosed;
        AppApi.Settings.ColorValuesChanged += (_, _) => DispatcherQueue.TryEnqueue(() =>
        {
            ApplySettings();
            _bridge.Emit("app.accent", AppApi.AccentColor());
        });
    }

    public IntPtr Hwnd { get; }

    public bool IsMain => true;

    public bool Mica { get; }

    /// <summary>May the Remote Desktop pictures show now (no dialog over them, not minimized)?</summary>
    public bool NativeAllowed =>
        !_pageDialog && _systemDialogs == 0 && AppWindow.Presenter is not OverlappedPresenter { State: OverlappedPresenterState.Minimized };

    /// <summary>The page has drawn itself: the window appears.</summary>
    public void PageReady()
    {
        _showTimer.Stop();
        if (_shown) return;
        _shown = true;
        Win32.Cloak(Hwnd, false);
    }

    public void SetTitleText(string title)
    {
        // The main window keeps its name.
    }

    // ---- the settings window ----

    public void OpenSettings(string? section)
    {
        if (_settings is { } open)
        {
            open.Show(section);
            return;
        }
        _settings = new SettingsWindow(this, _bridge, section);
        _settings.Closed += (_, _) => _settings = null;
        _settings.Activate();
    }

    // ---- title bar: Windows' buttons over the tab bar ----

    /// <summary>Room for minimize / maximize / close at the right, in the page's pixels.</summary>
    public double CaptionWidth
    {
        get
        {
            var scale = Math.Max(1, GetDpiForWindow(Hwnd)) / 96.0;
            return Math.Round(AppWindow.TitleBar.RightInset / scale);
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    /// <summary>
    /// The parts of the page that move the window (the tab bar's empty space), the controls inside
    /// them, and floating menus (they show over the Remote Desktop pictures).
    /// </summary>
    public void SetRegions(JsonObject regions)
    {
        static RectInt32[] Rects(JsonNode? list) => (list as JsonArray ?? new JsonArray())
            .OfType<JsonArray>()
            .Where(r => r.Count == 4)
            .Select(r => new RectInt32((int)(double)r[0]!, (int)(double)r[1]!, (int)(double)r[2]!, (int)(double)r[3]!))
            .ToArray();
        try
        {
            var source = InputNonClientPointerSource.GetForWindowId(AppWindow.Id);
            source.SetRegionRects(NonClientRegionKind.Caption, Rects(regions["caption"]));
            source.SetRegionRects(NonClientRegionKind.Passthrough, Rects(regions["passthrough"]));
        }
        catch (Exception e)
        {
            Log.Error("title bar regions", e);
        }
        _rdp.SetOverlays(Rects(regions["overlays"]).Select(r => (r.X, r.Y, r.Width, r.Height)).ToList());
    }

    public void SetTabBarColor(string? color)
    {
        _tabBarColor = color is { Length: 7 } && color[0] == '#' ? color : null;
        ApplyColors();
    }

    /// <summary>A dialog of the page is open: the pictures give way to their snapshots, Windows' buttons darken.</summary>
    public void SetDialogOpen(bool open)
    {
        if (open == _pageDialog) return;
        _pageDialog = open;
        ApplyColors();
        HideOrShowSessions(open);
    }

    public void SystemDialog(bool open)
    {
        _systemDialogs = Math.Max(0, _systemDialogs + (open ? 1 : -1));
        HideOrShowSessions(open);
    }

    private void HideOrShowSessions(bool hide)
    {
        if (hide)
        {
            _rdp.SnapshotShown();
            _hideTimer.Stop();
            _hideTimer.Start();
        }
        else
        {
            _hideTimer.Stop();
            _rdp.UpdateAll();
        }
    }

    /// <summary>Settings were read or changed: light or dark, the colours of the title bars.</summary>
    public void ApplySettings()
    {
        ApplyColors();
        _settings?.ApplyColors();
    }

    /// <summary>Light or dark, as in Settings → Appearance (System: as Windows).</summary>
    public bool Dark => _vault.Settings.Theme switch
    {
        "dark" => true,
        "light" => false,
        _ => AppApi.SystemDark(),
    };

    public string ThemeSetting => _vault.Settings.Theme;

    private void ApplyColors()
    {
        try
        {
            var dark = Dark;
            var t = AppWindow.TitleBar;
            // Mica: the buttons show the window's background, as in Windows' own programs.
            var bar = _tabBarColor is null && Mica ? Colors.Transparent : Parse(_tabBarColor ?? (dark ? "#1e1e1e" : "#e1e2e6"));
            var light = bar.A == 0 ? dark : Luminance(bar) < 0.179;
            var symbol = light ? Colors.White : Colors.Black;
            if (_pageDialog)
            {
                // The page's dialog darkens everything under it, these buttons too.
                bar = Dim(bar.A == 0 ? Parse(dark ? "#202020" : "#f0f0f0") : bar);
                symbol = Dim(symbol);
            }
            t.ButtonBackgroundColor = bar;
            t.ButtonInactiveBackgroundColor = bar;
            t.ButtonForegroundColor = symbol;
            t.ButtonInactiveForegroundColor = Color.FromArgb(255, 0x80, 0x80, 0x80);
            t.ButtonHoverBackgroundColor = light ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(24, 0, 0, 0);
            t.ButtonHoverForegroundColor = symbol;
            t.ButtonPressedBackgroundColor = light ? Color.FromArgb(70, 255, 255, 255) : Color.FromArgb(48, 0, 0, 0);
            t.ButtonPressedForegroundColor = symbol;
            t.PreferredTheme = dark ? TitleBarTheme.Dark : TitleBarTheme.Light;
            Root.RequestedTheme = dark ? ElementTheme.Dark : ElementTheme.Light;

            var background = dark ? Color.FromArgb(255, 0x1e, 0x1e, 0x1e) : Colors.White;
            Root.Background = Mica ? null : new SolidColorBrush(background);
            Web.DefaultBackgroundColor = Mica ? Colors.Transparent : background;
            if (Web.CoreWebView2 is { } core) core.Profile.PreferredColorScheme = ColorScheme(_vault.Settings.Theme);
        }
        catch (Exception e)
        {
            Log.Error("colours", e);
        }
    }

    public static CoreWebView2PreferredColorScheme ColorScheme(string theme) => theme switch
    {
        "dark" => CoreWebView2PreferredColorScheme.Dark,
        "light" => CoreWebView2PreferredColorScheme.Light,
        _ => CoreWebView2PreferredColorScheme.Auto,
    };

    private static Color Parse(string hex)
    {
        var n = int.Parse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return Color.FromArgb(255, (byte)(n >> 16), (byte)(n >> 8), (byte)n);
    }

    /// <summary>Black at 25 % over the colour: the page's dialog backdrop.</summary>
    private static Color Dim(Color c) => Color.FromArgb(255, (byte)Math.Round(c.R * 0.75), (byte)Math.Round(c.G * 0.75), (byte)Math.Round(c.B * 0.75));

    private static double Luminance(Color c)
    {
        static double Lin(byte v)
        {
            var x = v / 255.0;
            return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
    }

    public void ToggleMaximize()
    {
        if (AppWindow.Presenter is not OverlappedPresenter op) return;
        if (op.State == OverlappedPresenterState.Maximized) op.Restore();
        else op.Maximize();
    }

    public void ToggleFullScreen()
    {
        var full = AppWindow.Presenter.Kind == AppWindowPresenterKind.FullScreen;
        AppWindow.SetPresenter(full ? AppWindowPresenterKind.Overlapped : AppWindowPresenterKind.FullScreen);
    }

    // ---- closing ----

    /// <summary>Closing with connections open: the page asks (its texts), then <see cref="ConfirmClose"/>.</summary>
    private void OnClosing(AppWindow sender, AppWindowClosingEventArgs e)
    {
        if (!AskBeforeClosing()) return;
        e.Cancel = true;
    }

    /// <summary>☰ → Exit: the same question as the window's close button.</summary>
    public void RequestClose()
    {
        if (!AskBeforeClosing()) Close();
    }

    private bool AskBeforeClosing()
    {
        var open = _ssh.Count + _rdp.Count;
        if (_closeConfirmed || open == 0) return false;
        _bridge.EmitTo(this, "app.closeRequest", new { count = open });
        return true;
    }

    public void ConfirmClose(JsonObject texts)
    {
        SystemDialog(true);
        var ok = Win32.Confirm(Hwnd, "Orkestro", (string?)texts["message"] ?? "", (string?)texts["detail"] ?? "", (string?)texts["ok"] ?? "OK", (string?)texts["cancel"] ?? "Cancel");
        SystemDialog(false);
        if (!ok) return;
        _closeConfirmed = true;
        Close();
    }

    private void OnClosed(object sender, WindowEventArgs args)
    {
        WindowPlacement.Save(AppWindow);
        try
        {
            _settings?.Close();
            _rdp.CloseAll();
            _ssh.CloseAll();
        }
        catch (Exception e)
        {
            Log.Error("close sessions", e);
        }
        Log.Info("quit");
    }
}
