using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.UI;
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
/// its right end. The connections file, SSH and Remote Desktop are native (Host\*).
/// </summary>
public sealed partial class MainWindow : Window
{
    /// <summary>The page's own address (the Web folder next to the program, served by WebView2).</summary>
    private const string PageHost = "orkestro.example";

    private readonly Bridge _bridge;
    private readonly VaultApi _vault;
    private readonly SshApi _ssh;
    private readonly RdpApi _rdp;
    private bool _dialogOpen;
    private string? _tabBarColor;
    private bool _closeConfirmed;
    private bool _started;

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
        ApplyColors();

        Root.Loaded += async (_, _) => await StartAsync();
        // The Remote Desktop windows are separate windows: they follow this one.
        AppWindow.Changed += (_, e) =>
        {
            if (e.DidPositionChange || e.DidSizeChange || e.DidPresenterChange) _rdp.UpdateAll();
            if (e.DidSizeChange || e.DidPresenterChange) _bridge.Emit("app.caption", new { width = CaptionWidth });
            if (e.DidPresenterChange) _bridge.Emit("app.fullScreenChanged", AppWindow.Presenter.Kind == AppWindowPresenterKind.FullScreen);
        };
        AppWindow.Closing += OnClosing;
        Closed += OnClosed;
        AppApi.Settings.ColorValuesChanged += (_, _) => DispatcherQueue.TryEnqueue(() =>
        {
            ApplyColors();
            _bridge.Emit("app.accent", AppApi.AccentColor());
        });
    }

    public IntPtr Hwnd { get; }

    /// <summary>May the Remote Desktop pictures show now (no dialog of the page over them, not minimized)?</summary>
    public bool NativeAllowed => !_dialogOpen && AppWindow.Presenter is not OverlappedPresenter { State: OverlappedPresenterState.Minimized };

    // ---- the page ----

    private async Task StartAsync()
    {
        if (_started) return;
        _started = true;
        try
        {
            await Web.EnsureCoreWebView2Async();
        }
        catch (Exception e)
        {
            Log.Error("webview2", e);
            Win32.Error(Hwnd, L.T("Web_MissingTitle"), L.F("Web_MissingText", e.Message));
            Close();
            return;
        }
        var core = Web.CoreWebView2;
        var s = core.Settings;
        s.AreDefaultContextMenusEnabled = false;
        s.AreBrowserAcceleratorKeysEnabled = false;
        s.IsZoomControlEnabled = false;
        s.IsPinchZoomEnabled = false;
        s.IsSwipeNavigationEnabled = false;
        s.IsStatusBarEnabled = false;
        s.IsGeneralAutofillEnabled = false;
        s.IsPasswordAutosaveEnabled = false;
        s.AreDefaultScriptDialogsEnabled = false;
        s.AreDevToolsEnabled = Environment.GetEnvironmentVariable("ORKESTRO_DEVTOOLS") == "1";
        core.SetVirtualHostNameToFolderMapping(PageHost, Path.Combine(AppContext.BaseDirectory, "Web"), CoreWebView2HostResourceAccessKind.Allow);
        _bridge.Attach(core);

        // Links never open inside the window: web links go to the browser.
        core.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            OpenLink(e.Uri);
        };
        core.NavigationStarting += (_, e) =>
        {
            if (e.Uri.StartsWith($"https://{PageHost}/", StringComparison.OrdinalIgnoreCase)) return;
            e.Cancel = true;
            OpenLink(e.Uri);
        };
        core.ScriptDialogOpening += OnScriptDialog;
        // The terminal's paste (Ctrl+Shift+V) reads the clipboard: allowed for the app's own page.
        core.PermissionRequested += (_, e) =>
        {
            if (e.PermissionKind == CoreWebView2PermissionKind.ClipboardRead && e.Uri.StartsWith($"https://{PageHost}/", StringComparison.OrdinalIgnoreCase))
                e.State = CoreWebView2PermissionState.Allow;
        };
        core.ProcessFailed += (_, e) => Log.Error($"page process failed: {e.ProcessFailedKind} {e.Reason}");
        ApplyColors();
        core.Navigate($"https://{PageHost}/index.html");
    }

    private static void OpenLink(string uri)
    {
        if (uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            AppApi.OpenShell(uri);
    }

    /// <summary>The page's confirm() and alert(): Windows' own boxes, the pictures hidden meanwhile.</summary>
    private void OnScriptDialog(CoreWebView2 sender, CoreWebView2ScriptDialogOpeningEventArgs e)
    {
        var deferral = e.GetDeferral();
        DispatcherQueue.TryEnqueue(() =>
        {
            var was = _dialogOpen;
            SetDialogOpen(true);
            try
            {
                if (e.Kind == CoreWebView2ScriptDialogKind.Confirm)
                {
                    if (MessageBoxW(Hwnd, e.Message, "Orkestro", 0x21 /* MB_OKCANCEL | MB_ICONQUESTION */) == 1) e.Accept();
                }
                else if (e.Kind == CoreWebView2ScriptDialogKind.Alert)
                {
                    MessageBoxW(Hwnd, e.Message, "Orkestro", 0x40 /* MB_ICONINFORMATION */);
                }
            }
            finally
            {
                SetDialogOpen(was);
                deferral.Complete();
            }
        });
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hwnd, string text, string caption, uint type);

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

    /// <summary>A dialog of the page is open: the pictures hide and Windows' buttons darken with the rest.</summary>
    public void SetDialogOpen(bool open)
    {
        _dialogOpen = open;
        ApplyColors();
        _rdp.UpdateAll();
    }

    /// <summary>Settings were read or changed: light or dark, the colours of the title bar.</summary>
    public void ApplySettings() => ApplyColors();

    private bool Dark => _vault.Settings.Theme switch
    {
        "dark" => true,
        "light" => false,
        _ => AppApi.SystemDark(),
    };

    private void ApplyColors()
    {
        try
        {
            var dark = Dark;
            var bar = Parse(_tabBarColor ?? (dark ? "#1e1e1e" : "#e1e2e6"));
            var light = Luminance(bar) < 0.179;
            var symbol = light ? Colors.White : Colors.Black;
            if (_dialogOpen)
            {
                bar = Dim(bar);
                symbol = Dim(symbol);
            }
            var t = AppWindow.TitleBar;
            t.ButtonBackgroundColor = bar;
            t.ButtonInactiveBackgroundColor = bar;
            t.ButtonForegroundColor = symbol;
            t.ButtonInactiveForegroundColor = Color.FromArgb(255, (byte)((symbol.R + bar.R) / 2), (byte)((symbol.G + bar.G) / 2), (byte)((symbol.B + bar.B) / 2));
            t.ButtonHoverBackgroundColor = light ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(24, 0, 0, 0);
            t.ButtonHoverForegroundColor = symbol;
            t.ButtonPressedBackgroundColor = light ? Color.FromArgb(70, 255, 255, 255) : Color.FromArgb(48, 0, 0, 0);
            t.ButtonPressedForegroundColor = symbol;
            t.PreferredTheme = dark ? TitleBarTheme.Dark : TitleBarTheme.Light;

            var background = dark ? Color.FromArgb(255, 0x1e, 0x1e, 0x1e) : Colors.White;
            Root.Background = new SolidColorBrush(background);
            Web.DefaultBackgroundColor = background;
            if (Web.CoreWebView2 is { } core)
            {
                core.Profile.PreferredColorScheme = _vault.Settings.Theme switch
                {
                    "dark" => CoreWebView2PreferredColorScheme.Dark,
                    "light" => CoreWebView2PreferredColorScheme.Light,
                    _ => CoreWebView2PreferredColorScheme.Auto,
                };
            }
        }
        catch (Exception e)
        {
            Log.Error("colours", e);
        }
    }

    private static Color Parse(string hex)
    {
        var n = int.Parse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return Color.FromArgb(255, (byte)(n >> 16), (byte)(n >> 8), (byte)n);
    }

    /// <summary>Black at 25 % over the colour: the page's dialog backdrop.</summary>
    private static Color Dim(Color c) => Color.FromArgb(c.A, (byte)Math.Round(c.R * 0.75), (byte)Math.Round(c.G * 0.75), (byte)Math.Round(c.B * 0.75));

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
        _bridge.Emit("app.closeRequest", new { count = open });
        return true;
    }

    public void ConfirmClose(JsonObject texts)
    {
        var was = _dialogOpen;
        SetDialogOpen(true);
        var ok = Win32.Confirm(Hwnd, "Orkestro", (string?)texts["message"] ?? "", (string?)texts["detail"] ?? "", (string?)texts["ok"] ?? "OK", (string?)texts["cancel"] ?? "Cancel");
        SetDialogOpen(was);
        if (!ok) return;
        _closeConfirmed = true;
        Close();
    }

    private void OnClosed(object sender, WindowEventArgs args)
    {
        WindowPlacement.Save(AppWindow);
        try
        {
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
