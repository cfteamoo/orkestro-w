using System.Runtime.InteropServices;

namespace Orkestro.Rdp;

/// <summary>
/// The Remote Desktop client's own windows (the warning about the server's certificate and its other dialogs) in
/// the middle of the session's area (owner, 1.12-beta3). The client places them by the session's window, as
/// Windows places a dialog by its owner: near its top left corner. Each such window is moved once, as it
/// appears; one moved by hand afterwards stays where it was put.
/// Two ways to see them appear: a hook on the window's thread, before the dialog is shown (no jump), and, for a
/// dialog made on another thread of the app, Windows' event of a window being shown.
/// </summary>
internal static class ClientDialogs
{
    private const int WhCbt = 5;
    private const int HcbtActivate = 5;
    private const int HcbtDestroyWnd = 4;
    private const uint EventObjectDestroy = 0x8001;
    private const uint EventObjectShow = 0x8002;
    private const uint WinEventOutOfContext = 0x0000;
    private const uint WinEventSkipOwnThread = 0x0001;
    private const uint GwOwner = 4;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private const uint MonitorDefaultToNearest = 2;

    private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    private delegate void WinEventProc(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

    // Kept alive as long as the hooks are (Windows holds only the function pointers).
    private static HookProc? _cbt;
    private static WinEventProc? _shown;
    private static IntPtr _cbtHook;
    private static IntPtr _eventHook;

    /// <summary>Dialogs already moved (a dialog is moved once).</summary>
    private static readonly HashSet<IntPtr> Placed = [];

    /// <summary>Once, on the window's thread (where the sessions' controls are made).</summary>
    public static void Start()
    {
        if (_cbt is not null) return;
        _cbt = Cbt;
        _shown = Shown;
        _cbtHook = SetWindowsHookEx(WhCbt, _cbt, IntPtr.Zero, GetCurrentThreadId());
        if (_cbtHook == IntPtr.Zero) RdpClient.Trace?.Invoke($"client dialogs: thread hook refused ({Marshal.GetLastWin32Error()})");
        _eventHook = SetWinEventHook(EventObjectDestroy, EventObjectShow, IntPtr.Zero, _shown,
            (uint)Environment.ProcessId, 0, WinEventOutOfContext | WinEventSkipOwnThread);
        if (_eventHook == IntPtr.Zero) RdpClient.Trace?.Invoke("client dialogs: window events refused");
    }

    private static IntPtr Cbt(int code, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (code == HcbtActivate) Place(wParam);
            else if (code == HcbtDestroyWnd) Forget(wParam);
        }
        catch (Exception)
        {
            // Never in the way of a window being made.
        }
        return CallNextHookEx(_cbtHook, code, wParam, lParam);
    }

    private static void Shown(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (idObject != 0 || idChild != 0 || hwnd == IntPtr.Zero) return; // the window itself, not a part of it
        try
        {
            if (eventType == EventObjectShow) Place(hwnd);
            else Forget(hwnd);
        }
        catch (Exception)
        {
            // A window already gone.
        }
    }

    private static void Forget(IntPtr hwnd)
    {
        lock (Placed) Placed.Remove(hwnd);
    }

    /// <summary>A dialog of a session's window: into the middle of the session's area, kept on its screen.</summary>
    private static void Place(IntPtr dialog)
    {
        var owner = GetWindow(dialog, GwOwner);
        if (owner == IntPtr.Zero || !RdpClient.IsSessionWindow(owner) || !IsDialog(dialog)) return;
        lock (Placed)
        {
            if (!Placed.Add(dialog)) return;
        }
        // The session's area; not placed yet: the app's window (the session window's owner).
        Rect area;
        if (RdpClient.AreaOf(owner) is { } a) area = new Rect { Left = a.X, Top = a.Y, Right = a.X + a.W, Bottom = a.Y + a.H };
        else if (!GetWindowRect(GetWindow(owner, GwOwner), out area)) return;
        if (!GetWindowRect(dialog, out var d)) return;
        int w = d.Right - d.Left, h = d.Bottom - d.Top;
        var x = area.Left + (area.Right - area.Left - w) / 2;
        var y = area.Top + (area.Bottom - area.Top - h) / 2;
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (GetMonitorInfo(MonitorFromRect(ref area, MonitorDefaultToNearest), ref info))
        {
            var work = info.Work;
            x = Math.Max(work.Left, Math.Min(x, work.Right - w));
            y = Math.Max(work.Top, Math.Min(y, work.Bottom - h));
        }
        SetWindowPos(dialog, IntPtr.Zero, x, y, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);
        RdpClient.Trace?.Invoke($"client dialog {w}x{h} put in the middle of the session's area ({(RdpClient.AreaOf(owner) is null ? "the app's window" : "the tab")})");
    }

    private static bool IsDialog(IntPtr hwnd)
    {
        var name = new char[16];
        var length = GetClassName(hwnd, name, name.Length);
        return length > 0 && new string(name, 0, length) == "#32770";
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, HookProc proc, IntPtr module, uint threadId);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr module, WinEventProc proc, uint processId, uint threadId, uint flags);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hwnd, uint command);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, [Out] char[] name, int size);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromRect(ref Rect rect, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
}
