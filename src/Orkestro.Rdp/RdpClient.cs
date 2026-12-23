using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Orkestro.Rdp;

/// <summary>
/// What a connection needs. Sound: 0 = on this computer, 1 = on the remote computer, 2 = off.
/// Fit: a fixed desktop size scaled into the tab (otherwise the desktop is as big as the tab).
/// </summary>
public sealed record RdpConnectOptions(
    string Host,
    int Port,
    string Username,
    string Domain,
    string? Password,
    int Width,
    int Height,
    int ColorDepth,
    bool Clipboard,
    int Sound,
    bool Nla,
    bool CertCheck,
    bool Console,
    int DesktopScale,
    int DeviceScale,
    bool Fit,
    int PerformanceFlags = -1);

/// <summary>
/// One Remote Desktop session with the client of Windows itself (mstscax.dll — the same as the
/// Remote Desktop Connection app). Its window is a borderless window owned by the app's window and
/// kept exactly over the tab: a child window inside a WinUI window isn't drawn at all (WinUI draws
/// its windows through composition, without the surface a child window paints on), it stayed black.
/// Everything runs on the window's thread.
/// </summary>
public sealed class RdpClient : IDisposable
{
    // Newest first: MsRdpClient10/9/8/7 NotSafeForScripting.
    private static readonly string[] ClassIds =
    [
        "A0C63C30-F08D-4AB4-907C-34905D770C7D",
        "8B918B82-7985-4C24-89DF-C33AD2BBFBCD",
        "A3BC03A0-041D-42E3-AD22-882B7865C9C5",
        "54D38BF7-B1EF-4479-9674-1BD6EA465258",
    ];

    private readonly HostPanel _host;
    private readonly RdpAxControl _ax;
    private readonly IntPtr _owner;
    private (int X, int Y, int W, int H) _screenBounds;
    private bool _disposed;

    static RdpClient()
    {
        // WinForms would otherwise put its own SynchronizationContext on the window's thread when
        // its first control is made: the app's awaits would then go on inside a WinForms window's
        // message handler, where WinUI must not be called (it ends the app).
        WindowsFormsSynchronizationContext.AutoInstall = false;
    }

    // What CoCreateInstance says for a class this Windows lists but its mstscax.dll doesn't make (Server 2019
    // lists MsRdpClient10 and makes only 9 and older, owner 11 Dec 2026), or doesn't know at all.
    private const int ClassNotAvailable = unchecked((int)0x80040111);
    private const int ClassNotRegistered = unchecked((int)0x80040154);

    public RdpClient(IntPtr parentWindow)
    {
        _owner = parentWindow;
        ClientDialogs.Start();
        var made = System.Diagnostics.Stopwatch.StartNew();
        var context = SynchronizationContext.Current;
        try
        {
            // Newest first, each tried for real: a class in the registry is no proof the client makes it.
            foreach (var clsid in ClassIds.Where(IsRegistered))
            {
                Trace?.Invoke($"create {clsid}");
                HostPanel? host = null;
                RdpAxControl? ax = null;
                try
                {
                    host = new HostPanel(parentWindow);
                    ax = new RdpAxControl(clsid, this) { Dock = DockStyle.Fill };
                    ((ISupportInitialize)ax).BeginInit();
                    host.Controls.Add(ax);
                    ((ISupportInitialize)ax).EndInit();
                    host.CreateControl();
                    _ = ax.Handle; // makes sure the control itself is created
                }
                catch (COMException e) when (e.HResult is ClassNotAvailable or ClassNotRegistered)
                {
                    Trace?.Invoke($"{clsid}: not made by this Windows (0x{e.HResult:X8}), trying an older one");
                    try
                    {
                        ax?.Dispose();
                        host?.Dispose();
                    }
                    catch (Exception)
                    {
                        // Half made: nothing more to free.
                    }
                    continue;
                }
                _host = host;
                _ax = ax;
                _host.Visible = false;
                lock (SessionWindows) SessionWindows[_host.Handle] = this;
                Trace?.Invoke($"created in {made.ElapsedMilliseconds} ms");
                return;
            }
        }
        finally
        {
            // Whatever WinForms did, the thread keeps the app's own context.
            if (SynchronizationContext.Current != context) SynchronizationContext.SetSynchronizationContext(context);
        }
        throw new NotSupportedException("the Remote Desktop client of Windows makes none of its controls (MsRdpClient10, 9, 8, 7)");
    }

    private static readonly Dictionary<IntPtr, RdpClient> SessionWindows = [];

    /// <summary>A session's window (the one that has the keyboard while one works in a session).</summary>
    public static bool IsSessionWindow(IntPtr hwnd)
    {
        lock (SessionWindows) return SessionWindows.ContainsKey(hwnd);
    }

    /// <summary>Where a session's window has been placed, on the screen in physical pixels (null: not placed yet).</summary>
    internal static (int X, int Y, int W, int H)? AreaOf(IntPtr hwnd)
    {
        lock (SessionWindows)
        {
            if (!SessionWindows.TryGetValue(hwnd, out var client)) return null;
            var b = client._screenBounds;
            return b.W > 1 && b.H > 1 ? b : null;
        }
    }

    /// <summary>
    /// A session's window gave the keyboard to <c>window</c> (Windows' WM_ACTIVATE: another app's
    /// window, the main window, another session's window or none): the main window, which keeps the
    /// look of an active window while its own session has the keyboard, learns when to stop.
    /// </summary>
    public static event Action<IntPtr>? SessionWindowLeft;

    /// <summary>A session's window took the keyboard (Windows' WM_ACTIVATE).</summary>
    public static event Action? SessionWindowEntered;

    /// <summary>Steps of a session, for the app's log (never passwords).</summary>
    public static Action<string>? Trace { get; set; }

    public event Action? Connecting;
    public event Action? Connected;
    public event Action? LoginComplete;

    /// <summary>The reason code, the extended reason (ExtendedDisconnectReason) and Windows' own text for them.</summary>
    public event Action<int, int, string>? Disconnected;


    public IntPtr Handle => _host.Handle;

    private dynamic Rdp => _ax.Ocx;

    /// <summary>0 = not connected, 1 = connected, 2 = connecting.</summary>
    public int State
    {
        get
        {
            try
            {
                return (int)Rdp.Connected;
            }
            catch (Exception)
            {
                return 0;
            }
        }
    }

    public void Connect(RdpConnectOptions o)
    {
        dynamic rdp = Rdp;
        rdp.Server = o.Host;
        rdp.UserName = o.Username;
        rdp.Domain = o.Domain;
        rdp.DesktopWidth = Math.Clamp(o.Width, 200, 8192);
        rdp.DesktopHeight = Math.Clamp(o.Height, 200, 8192);
        rdp.ColorDepth = o.ColorDepth;

        dynamic adv = rdp.AdvancedSettings9;
        adv.RDPPort = o.Port;
        if (!string.IsNullOrEmpty(o.Password)) adv.ClearTextPassword = o.Password;
        adv.RedirectClipboard = o.Clipboard;
        adv.RedirectPrinters = false;
        adv.RedirectDrives = false;
        adv.RedirectPorts = false;
        adv.RedirectSmartCards = true;
        // The control's own reconnection is off (owner, 0.55): it showed Microsoft's window and did not keep to the
        // documented manual mode (0.53). A dropped session comes as a disconnect and the tab brings it back itself.
        adv.EnableAutoReconnect = false;
        // For servers that send no heartbeat of their own (old ones). A newer server sends one every couple of seconds, and
        // the client drops a line gone silent after some 20 s by itself: measured with Server 2025, the same with and
        // without this. 10 s is the client's least. Not checked with an old server.
        adv.keepAliveInterval = 10000;
        adv.SmartSizing = o.Fit;
        adv.BitmapPersistence = 1;
        adv.Compress = 1;
        // 0: connect without checking the server's certificate; 2: warn (Windows' own dialog).
        adv.AuthenticationLevel = o.CertCheck ? 2 : 0;
        adv.ConnectToAdministerServer = o.Console;
        adv.GrabFocusOnConnect = true;
        adv.EnableWindowsKey = 1;
        adv.ContainerHandledFullScreen = 1;
        // Wallpaper, themes, animations, font smoothing… (TS_PERF_* flags); -1 = the client's own.
        // Windows takes them only with a fixed connection type: LAN (6), as Orkestro Classic does.
        if (o.PerformanceFlags >= 0)
        {
            adv.NetworkConnectionType = 6;
            adv.PerformanceFlags = o.PerformanceFlags;
        }

        dynamic secured = rdp.SecuredSettings2;
        secured.AudioRedirectionMode = o.Sound;
        secured.KeyboardHookMode = 1; // Windows key combinations go to the remote computer while it has focus

        var ns = (MSTSCLib.IMsRdpClientNonScriptable5)_ax.Ocx;
        ns.EnableCredSspSupport = o.Nla;
        ns.NegotiateSecurityLayer = true;
        ns.PromptForCredentials = false;
        ns.AllowPromptingForCredentials = string.IsNullOrEmpty(o.Password);
        ns.DisableConnectionBar = true;

        // The scale goes with the connection itself (as Remote Desktop Connection does), so the first
        // picture already has it: telling the server afterwards made it build its picture again.
        ScaleWithConnection = false;
        try
        {
            var extended = (MSTSCLib.IMsRdpExtendedSettings)_ax.Ocx!;
            object desktop = (uint)Math.Clamp(o.DesktopScale, 100, 500);
            object device = (uint)(o.DeviceScale is 140 or 180 ? o.DeviceScale : 100);
            extended.set_Property("DesktopScaleFactor", ref desktop);
            extended.set_Property("DeviceScaleFactor", ref device);
            ScaleWithConnection = true;
        }
        catch (Exception e)
        {
            Trace?.Invoke($"scale with the connection refused ({e.GetType().Name}): sent after signing in");
        }

        Trace?.Invoke($"connect {o.Width}x{o.Height} depth {o.ColorDepth} nla {o.Nla} scale {o.DesktopScale}{(ScaleWithConnection ? " (with the connection)" : "")}");
        rdp.Connect();
    }

    /// <summary>The client took the scale together with the connection (nothing to send after signing in).</summary>
    public bool ScaleWithConnection { get; private set; }

    public void Disconnect()
    {
        try
        {
            if (State != 0) Rdp.Disconnect();
        }
        catch (Exception)
        {
            // already gone
        }
    }

    /// <summary>
    /// Position in the app window's client area, in physical pixels; call again when that window
    /// moves (the client's window is a separate window, placed in screen coordinates).
    /// </summary>
    public void SetBounds(int x, int y, int width, int height)
    {
        if (_disposed) return;
        var p = new Point { X = x, Y = y };
        ClientToScreen(_owner, ref p);
        var b = (p.X, p.Y, Math.Max(1, width), Math.Max(1, height));
        if (b == _screenBounds) return;
        _screenBounds = b;
        SetWindowPos(_host.Handle, IntPtr.Zero, b.Item1, b.Item2, b.Item3, b.Item4, SwpNoActivate | SwpNoZOrder);
    }

    /// <summary>The window exists on the desktop (false: hidden for good, as after a disconnect).</summary>
    public bool Visible
    {
        get => _host.Visible;
        set
        {
            if (_disposed || _host.Visible == value) return;
            if (value) Cloak(!_onScreen);
            _host.Visible = value;
            // Shown off the screen (a session that connected behind another tab): the keyboard stays where it was.
            if (value && !_onScreen && GetForegroundWindow() == _host.Handle) SetForegroundWindow(_owner);
        }
    }

    private bool _onScreen;
    private bool _cloakFailed;

    /// <summary>
    /// On the screen or not, without hiding the window: a window shown again is drawn empty for a
    /// moment (that blinked), so it stays shown and Windows only leaves it out of the screen
    /// (DWM cloaking, as for a window on another virtual desktop): it goes on drawing and comes
    /// back at once with its picture. If Windows refuses, the window is hidden and shown as before.
    /// </summary>
    public bool OnScreen
    {
        get => _onScreen;
        set
        {
            if (_disposed || _onScreen == value) return;
            _onScreen = value;
            if (_cloakFailed)
            {
                _host.Visible = value;
                return;
            }
            if (value)
            {
                if (!_host.Visible)
                {
                    Cloak(true);
                    _host.Visible = true;
                }
                Cloak(false);
            }
            else
            {
                // The keyboard does not stay in a window nobody sees.
                if (GetForegroundWindow() == _host.Handle) SetForegroundWindow(_owner);
                Cloak(true);
            }
            if (_cloakFailed) _host.Visible = value;
        }
    }

    private void Cloak(bool on)
    {
        var value = on ? 1 : 0;
        var hr = DwmSetWindowAttribute(_host.Handle, DwmwaCloak, ref value, sizeof(int));
        if (hr == 0 || _cloakFailed) return;
        _cloakFailed = true;
        Trace?.Invoke($"cloak refused 0x{hr:X8}: hiding the window instead");
    }

    public void Focus()
    {
        if (_disposed) return;
        try
        {
            _ax.Focus();
        }
        catch (Exception)
        {
            // not focusable yet
        }
    }

    /// <summary>
    /// Ctrl+Alt+Del on the server. The keys go straight into the session through the client
    /// (IMsRdpClientNonScriptable.SendKeys: Ctrl, Alt, Del down, then up); if the client refuses,
    /// Ctrl+Alt+End is pressed, the client's own key for it (the real Ctrl+Alt+Del always stays
    /// with this computer).
    /// </summary>
    public void SendCtrlAltDel()
    {
        if (_disposed || State != 1) return;
        SetForegroundWindow(_host.Handle);
        Focus();
        try
        {
            var keys = (IMsRdpClientNonScriptable)_ax.Ocx!;
            short[] keyUp = [0, 0, 0, -1, -1, -1]; // VARIANT_BOOL: 0 = down, -1 = up
            int[] scan = [0x1d, 0x38, 0x53, 0x53, 0x38, 0x1d]; // Ctrl, Alt, Del
            keys.SendKeys(scan.Length, keyUp, scan);
            return;
        }
        catch (Exception)
        {
            // an older client: press the keys instead
        }
        const byte ctrl = 0x11, alt = 0x12, end = 0x23;
        const uint extended = 0x0001, up = 0x0002;
        keybd_event(ctrl, 0x1d, 0, 0);
        keybd_event(alt, 0x38, 0, 0);
        keybd_event(end, 0x4f, extended, 0);
        keybd_event(end, 0x4f, extended | up, 0);
        keybd_event(alt, 0x38, up, 0);
        keybd_event(ctrl, 0x1d, up, 0);
    }

    /// <summary>Tell the server the new size and scale (Windows 8.1 / Server 2012 R2 and newer).</summary>
    public bool UpdateDisplay(int width, int height, int desktopScale, int deviceScale)
    {
        if (State != 1) return false;
        try
        {
            Rdp.UpdateSessionDisplaySettings(
                (uint)Math.Clamp(width, 200, 8192), (uint)Math.Clamp(height, 200, 8192),
                (uint)width, (uint)height, 0u, (uint)desktopScale, (uint)deviceScale);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    internal void RaiseConnecting()
    {
        Trace?.Invoke("event connecting");
        Connecting?.Invoke();
    }

    internal void RaiseConnected()
    {
        Trace?.Invoke("event connected");
        Connected?.Invoke();
    }

    internal void RaiseLoginComplete()
    {
        Trace?.Invoke("event login complete");
        LoginComplete?.Invoke();
    }

    internal void RaiseDisconnected(int reason)
    {
        var extended = 0;
        string text;
        try
        {
            extended = (int)Rdp.ExtendedDisconnectReason;
            text = (string)Rdp.GetErrorDescription((uint)reason, (uint)extended);
        }
        catch (Exception)
        {
            text = "";
        }
        Trace?.Invoke($"event disconnected {reason}, extended {extended}");
        Disconnected?.Invoke(reason, extended, text ?? "");
    }

    /// <summary>Should the control still try to bring a session back (its reconnection is off): logged, left to it.</summary>
    internal void RaiseAutoReconnecting(int reason, int attempt) =>
        Trace?.Invoke($"event auto-reconnecting {reason}, attempt {attempt} (its reconnection should be off)");

    internal void RaiseAutoReconnected() => Trace?.Invoke("event auto-reconnected");

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        lock (SessionWindows) SessionWindows.Remove(_host.Handle);
        Disconnect();
        try
        {
            _ax.Dispose();
        }
        catch (Exception)
        {
            // the control may already be torn down
        }
        _host.Dispose();
    }

    private static bool IsRegistered(string clsid)
    {
        using var key = Registry.ClassesRoot.OpenSubKey($@"CLSID\{{{clsid}}}");
        return key is not null;
    }

    private const uint SwpNoActivate = 0x0010;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoSize = 0x0001;

    /// <summary>
    /// The client's IMsRdpClientNonScriptable (mstscax.idl), declared here because the imported
    /// type library passes SendKeys' arrays as single values. Methods in the interface's order.
    /// </summary>
    [ComImport]
    [Guid("2F079C4C-87B2-4AFD-97AB-20CDB43038AE")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMsRdpClientNonScriptable
    {
        // IMsTscNonScriptable
        void SetClearTextPassword([MarshalAs(UnmanagedType.BStr)] string value);
        void SetPortablePassword([MarshalAs(UnmanagedType.BStr)] string value);
        [return: MarshalAs(UnmanagedType.BStr)] string GetPortablePassword();
        void SetPortableSalt([MarshalAs(UnmanagedType.BStr)] string value);
        [return: MarshalAs(UnmanagedType.BStr)] string GetPortableSalt();
        void SetBinaryPassword([MarshalAs(UnmanagedType.BStr)] string value);
        [return: MarshalAs(UnmanagedType.BStr)] string GetBinaryPassword();
        void SetBinarySalt([MarshalAs(UnmanagedType.BStr)] string value);
        [return: MarshalAs(UnmanagedType.BStr)] string GetBinarySalt();
        void ResetPassword();

        // IMsRdpClientNonScriptable
        void NotifyRedirectDeviceChange(nuint wParam, nint lParam);
        void SendKeys(int numKeys, [MarshalAs(UnmanagedType.LPArray)] short[] keyUp, [MarshalAs(UnmanagedType.LPArray)] int[] keyData);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr hWnd, ref Point point);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    private const int DwmwaCloak = 13;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte vk, byte scan, uint flags, nuint extraInfo);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

    /// <summary>
    /// A WinForms container whose window is a borderless popup owned by the app's window: it stays
    /// above it, moves to the taskbar with it, hides when it is minimized, and has no taskbar button.
    /// </summary>
    private sealed class HostPanel(IntPtr owner) : UserControl
    {
        private const int WsChild = 0x40000000;
        private const int WsClipChildren = 0x02000000;
        private const int WsClipSiblings = 0x04000000;
        private const int WsPopup = unchecked((int)0x80000000);
        private const int WsExToolWindow = 0x00000080;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.Parent = owner; // for a popup: its owner
                cp.Style = (cp.Style & ~WsChild) | WsPopup | WsClipChildren | WsClipSiblings;
                cp.ExStyle = WsExToolWindow;
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            const int wmActivate = 0x0006, waInactive = 0;
            base.WndProc(ref m);
            if (m.Msg != wmActivate) return;
            if ((m.WParam.ToInt64() & 0xFFFF) == waInactive) SessionWindowLeft?.Invoke(m.LParam);
            else SessionWindowEntered?.Invoke();
        }
    }
}
