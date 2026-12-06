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
    bool Fit);

/// <summary>
/// One Remote Desktop session with the client of Windows itself (mstscax.dll — the same as the
/// Remote Desktop Connection app): its child window lives in the app's window, over the tab.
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
    private bool _disposed;

    static RdpClient()
    {
        // WinForms would otherwise put its own SynchronizationContext on the window's thread when
        // its first control is made: the app's awaits would then go on inside a WinForms window's
        // message handler, where WinUI must not be called (it ends the app).
        WindowsFormsSynchronizationContext.AutoInstall = false;
    }

    public RdpClient(IntPtr parentWindow)
    {
        var clsid = ClassIds.FirstOrDefault(IsRegistered) ?? throw new NotSupportedException("the Remote Desktop client of Windows is not installed");
        Trace?.Invoke($"create {clsid}");
        var context = SynchronizationContext.Current;
        try
        {
            _host = new HostPanel(parentWindow);
            _ax = new RdpAxControl(clsid, this) { Dock = DockStyle.Fill };
            ((ISupportInitialize)_ax).BeginInit();
            _host.Controls.Add(_ax);
            ((ISupportInitialize)_ax).EndInit();
            _host.CreateControl();
            _ = _ax.Handle; // makes sure the control itself is created
            _host.Visible = false;
        }
        finally
        {
            // Whatever WinForms did, the thread keeps the app's own context.
            if (SynchronizationContext.Current != context) SynchronizationContext.SetSynchronizationContext(context);
        }
        Trace?.Invoke("created");
    }

    /// <summary>Steps of a session, for the app's log (never passwords).</summary>
    public static Action<string>? Trace { get; set; }

    public event Action? Connecting;
    public event Action? Connected;
    public event Action? LoginComplete;

    /// <summary>The reason code and Windows' own text for it.</summary>
    public event Action<int, string>? Disconnected;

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
        adv.EnableAutoReconnect = true;
        adv.SmartSizing = o.Fit;
        adv.BitmapPersistence = 1;
        adv.Compress = 1;
        // 0: connect without checking the server's certificate; 2: warn (Windows' own dialog).
        adv.AuthenticationLevel = o.CertCheck ? 2 : 0;
        adv.ConnectToAdministerServer = o.Console;
        adv.GrabFocusOnConnect = true;
        adv.EnableWindowsKey = 1;
        adv.ContainerHandledFullScreen = 1;

        dynamic secured = rdp.SecuredSettings2;
        secured.AudioRedirectionMode = o.Sound;
        secured.KeyboardHookMode = 1; // Windows key combinations go to the remote computer while it has focus

        var ns = (MSTSCLib.IMsRdpClientNonScriptable5)_ax.Ocx;
        ns.EnableCredSspSupport = o.Nla;
        ns.NegotiateSecurityLayer = true;
        ns.PromptForCredentials = false;
        ns.AllowPromptingForCredentials = string.IsNullOrEmpty(o.Password);
        ns.DisableConnectionBar = true;

        Trace?.Invoke($"connect {o.Width}x{o.Height} depth {o.ColorDepth} nla {o.Nla} scale {o.DesktopScale}");
        rdp.Connect();
    }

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

    /// <summary>Position in the parent window's client area, in physical pixels.</summary>
    public void SetBounds(int x, int y, int width, int height)
    {
        if (_disposed) return;
        SetWindowPos(_host.Handle, IntPtr.Zero, x, y, Math.Max(1, width), Math.Max(1, height), SwpNoActivate);
    }

    public bool Visible
    {
        get => _host.Visible;
        set
        {
            if (_disposed || _host.Visible == value) return;
            _host.Visible = value;
        }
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
        string text;
        try
        {
            text = (string)Rdp.GetErrorDescription((uint)reason, (uint)(int)Rdp.ExtendedDisconnectReason);
        }
        catch (Exception)
        {
            text = "";
        }
        Trace?.Invoke($"event disconnected {reason}");
        Disconnected?.Invoke(reason, text ?? "");
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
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

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

    /// <summary>A WinForms container whose window is a child of the app's window (not of a WinForms form).</summary>
    private sealed class HostPanel(IntPtr parent) : UserControl
    {
        private const int WsChild = 0x40000000;
        private const int WsClipChildren = 0x02000000;
        private const int WsClipSiblings = 0x04000000;
        private const int WsPopup = unchecked((int)0x80000000);

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.Parent = parent;
                cp.Style = (cp.Style & ~WsPopup) | WsChild | WsClipChildren | WsClipSiblings;
                cp.ExStyle = 0;
                return cp;
            }
        }
    }
}
