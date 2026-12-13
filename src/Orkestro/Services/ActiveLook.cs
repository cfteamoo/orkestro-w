using System.Runtime.InteropServices;
using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Orkestro.Rdp;

namespace Orkestro.Services;

/// <summary>
/// The main window keeps the look of an active window (its frame, its title bar buttons, the Mica
/// material) while one of its own Remote Desktop sessions has the keyboard. A session draws in a
/// window of its own over the main window, and that window must be the active one for the keys
/// (Ctrl+V, Alt+Tab inside the server…) to go to the server; Windows then drew Orkestro as a
/// window in the background. Only the look changes: the keyboard stays in the session.
///
/// Windows tells the main window it is no longer active with WM_NCACTIVATE (its frame), then
/// WM_ACTIVATE, which names the window that becomes active. When that is a session's window,
/// WM_ACTIVATE is kept from WinUI and the frame is drawn active again when the session's window
/// takes the keyboard (also when it takes it straight from another app). When the session's window
/// gives the keyboard to another app, the main window is told then, as Windows would have told it.
/// The Mica material follows <see cref="SessionHasKeyboard"/> too (<see cref="OrkestroMica"/>).
/// </summary>
public static class ActiveLook
{
    private const uint WmNcActivate = 0x0086;
    private const uint WmActivate = 0x0006;
    private const int WaInactive = 0;

    private static IntPtr _main;
    private static bool _keptFromWinUi;
    private static bool _loggedKeep;
    private static bool _loggedLeave;
    private static SubclassProc? _proc; // kept alive while the window lives
    private static long _watchUntil;
    private static string _watchWhat = "";

    /// <summary>For a second: the window losing its active state is written to the log, with what took it (0.66).</summary>
    public static void Watch(string what)
    {
        _watchWhat = what;
        _watchUntil = Environment.TickCount64 + 1000;
    }

    /// <summary>One of Orkestro's sessions has the keyboard.</summary>
    public static bool SessionHasKeyboard { get; private set; }

    /// <summary><see cref="SessionHasKeyboard"/> changed.</summary>
    public static event Action? Changed;

    public static void Attach(IntPtr mainWindow)
    {
        _main = mainWindow;
        _proc = WindowProc;
        RdpClient.SessionWindowEntered += SessionEntered;
        RdpClient.SessionWindowLeft += SessionLeft;
        if (!SetWindowSubclass(mainWindow, _proc, 1, 0)) Log.Info($"active look: no subclass ({Marshal.GetLastWin32Error()})");
    }

    private static IntPtr WindowProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr data)
    {
        if (msg == WmActivate)
        {
            var inactive = (wParam.ToInt64() & 0xFFFF) == WaInactive;
            if (inactive && !RdpClient.IsSessionWindow(lParam) && Environment.TickCount64 < _watchUntil)
                Log.Info($"active look: the window lost its active state while {_watchWhat}, to {ClassOf(lParam)}");
            if (inactive && RdpClient.IsSessionWindow(lParam))
            {
                // WinUI does not hear of it: the window stays active for it.
                _keptFromWinUi = true;
                return 0;
            }
            if (!inactive) _keptFromWinUi = false;
        }
        return DefSubclassProc(hwnd, msg, wParam, lParam);
    }

    private static void SessionEntered()
    {
        if (_main == IntPtr.Zero) return;
        if (!_loggedKeep)
        {
            _loggedKeep = true;
            Log.Info($"active look: a session has the keyboard, the window stays active{(_keptFromWinUi ? "" : " (from another app)")}");
        }
        // The frame was told "inactive" when the session's window took the keyboard: active again.
        SendMessage(_main, WmNcActivate, 1, 0);
        Set(true);
    }

    /// <summary>A session's window gave the keyboard to <paramref name="window"/>.</summary>
    private static void SessionLeft(IntPtr window)
    {
        if (_main == IntPtr.Zero || RdpClient.IsSessionWindow(window)) return; // another session takes it
        if (window != _main)
        {
            if (!_loggedLeave)
            {
                _loggedLeave = true;
                Log.Info("active look: the keyboard left Orkestro, the window is inactive");
            }
            // What Windows told the main window when the session took the keyboard, now true.
            SendMessage(_main, WmNcActivate, 0, 0);
            if (_keptFromWinUi)
            {
                _keptFromWinUi = false;
                SendMessage(_main, WmActivate, WaInactive, window);
            }
        }
        Set(false);
    }

    private static void Set(bool value)
    {
        if (SessionHasKeyboard == value) return;
        SessionHasKeyboard = value;
        Changed?.Invoke();
    }

    private static string ClassOf(IntPtr window)
    {
        if (window == IntPtr.Zero) return "no window";
        var name = new System.Text.StringBuilder(256);
        return GetClassName(window, name, name.Capacity) > 0 ? $"a window of class {name}" : "a window";
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name, int size);

    private delegate IntPtr SubclassProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr data);

    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern bool SetWindowSubclass(IntPtr hwnd, SubclassProc proc, nuint id, nuint data);

    [DllImport("comctl32.dll")]
    private static extern IntPtr DefSubclassProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
}

/// <summary>
/// Windows' Mica material (BaseAlt, as File Explorer's tab bar) that stays active while one of
/// Orkestro's sessions has the keyboard (<see cref="ActiveLook"/>); otherwise it follows the
/// window, as WinUI's own MicaBackdrop does.
/// </summary>
public sealed class OrkestroMica : SystemBackdrop
{
    private MicaController? _controller;
    private SystemBackdropConfiguration? _config;
    private ICompositionSupportsSystemBackdrop? _target;
    private XamlRoot? _root;

    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop connectedTarget, XamlRoot xamlRoot)
    {
        base.OnTargetConnected(connectedTarget, xamlRoot);
        _target = connectedTarget;
        _root = xamlRoot;
        _config = new SystemBackdropConfiguration();
        _controller = new MicaController { Kind = MicaKind.BaseAlt };
        _controller.AddSystemBackdropTarget(connectedTarget);
        Update();
        _controller.SetSystemBackdropConfiguration(_config);
        ActiveLook.Changed += Update;
    }

    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop disconnectedTarget)
    {
        base.OnTargetDisconnected(disconnectedTarget);
        ActiveLook.Changed -= Update;
        _controller?.RemoveSystemBackdropTarget(disconnectedTarget);
        _controller?.Dispose();
        _controller = null;
        _target = null;
        _root = null;
    }

    protected override void OnDefaultSystemBackdropConfigurationChanged(ICompositionSupportsSystemBackdrop target, XamlRoot xamlRoot) => Update();

    /// <summary>The window's own state (active, theme, high contrast), active also while a session has the keyboard.</summary>
    private void Update()
    {
        if (_config is null || _target is null || _root is null) return;
        var window = GetDefaultSystemBackdropConfiguration(_target, _root);
        _config.Theme = window.Theme;
        _config.IsHighContrast = window.IsHighContrast;
        _config.HighContrastBackgroundColor = window.HighContrastBackgroundColor;
        _config.IsInputActive = window.IsInputActive || ActiveLook.SessionHasKeyboard;
    }
}
