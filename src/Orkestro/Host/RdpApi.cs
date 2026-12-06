using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Microsoft.UI.Dispatching;
using Orkestro.Core.Model;
using Orkestro.Rdp;
using Orkestro.Services;

namespace Orkestro.Host;

/// <summary>
/// Remote Desktop sessions: Windows' own client (mstscax.dll) in a window of its own, kept exactly
/// over the place the page keeps for it (rdp.place). It hides while a dialog of the page is open,
/// and floating menus of the page cut holes in it so they show through.
/// </summary>
public sealed class RdpApi
{
    private readonly MainWindow _window;
    private readonly VaultApi _vault;
    private readonly Bridge _bridge;
    private readonly Dictionary<string, Session> _sessions = new();
    private List<(int X, int Y, int W, int H)> _overlays = [];

    private sealed class Session(string id)
    {
        public string Id { get; } = id;
        public RdpClient? Client;
        public string NodeId = "";
        public bool Connected;
        public bool Closing;
        public bool FixedSize;
        public (int X, int Y, int W, int H)? Place;
        public (int W, int H) SentSize;
        public DispatcherQueueTimer? ResizeTimer;
        public DispatcherQueueTimer? HideTimer;
        public string Holes = "";

        /// <summary>Signed in: the server takes a new size and scale from now on.</summary>
        public bool LoginDone;

        /// <summary>The tab's size and the scale went to the server after signing in.</summary>
        public bool ScaleSent;
        public int ScaleTries;

        /// <summary>What the client's window is now (to touch it only when something changes).</summary>
        public bool Shown;
        public (int X, int Y, int W, int H)? Bounds;
    }

    public RdpApi(MainWindow window, VaultApi vault, Bridge bridge)
    {
        _window = window;
        _vault = vault;
        _bridge = bridge;
        bridge.Call("rdp.open", a => Open(Bridge.Obj(a, 0)));
        bridge.Send("rdp.place", a =>
        {
            if (!_sessions.TryGetValue(Bridge.Str(a, 0), out var s)) return;
            var r = Bridge.Obj(a, 1);
            s.Place = r.Count == 0 ? null : (Int(r, "x"), Int(r, "y"), Int(r, "w"), Int(r, "h"));
            if (s.Place is null)
            {
                // Another tab: the picture goes to the page first, the window hides a moment later
                // (after the next tab's window is up), so nothing blinks in between.
                if (s.Shown)
                {
                    Snapshot(s);
                    s.HideTimer?.Stop();
                    s.HideTimer?.Start();
                }
                return;
            }
            s.HideTimer?.Stop();
            Update(s);
            if (s.Shown) HidePending(s);
            if (s.LoginDone && !s.ScaleSent) SendSize(s, force: true);
            else QueueResize(s);
        });
        bridge.Send("rdp.focus", a =>
        {
            if (Bridge.Bool(a, 1) && _sessions.TryGetValue(Bridge.Str(a, 0), out var s) && s.Client is { Visible: true } c) c.Focus();
        });
        bridge.Send("rdp.close", a => Close(Bridge.Str(a, 0)));
        bridge.Send("rdp.sendCad", a =>
        {
            if (_sessions.TryGetValue(Bridge.Str(a, 0), out var s)) s.Client?.SendCtrlAltDel();
        });
    }

    private static int Int(JsonObject o, string key) => (int)Math.Round((double?)o[key] ?? 0);

    public int Count => _sessions.Count;

    // ---- opening ----

    private object Open(JsonObject req)
    {
        var id = (string?)req["sessionId"] ?? "";
        var node = _vault.FindNode((string?)req["nodeId"]);
        if (node is null || node.Kind != NodeKind.Rdp) return new { ok = false, error = "@main.connectionNotFound" };
        var user = (string?)req["username"] is { Length: > 0 } u ? u : node.Username;
        if (user.Length == 0) return new { ok = false, error = "@main.needUser" };
        var domain = (string?)req["domain"] ?? node.Domain;
        var slash = user.IndexOf('\\');
        if (slash >= 0)
        {
            domain = user[..slash];
            user = user[(slash + 1)..];
        }
        var password = (string?)req["password"] ?? _vault.DecryptPassword(node);

        Close(id);
        var s = new Session(id) { NodeId = node.Id };
        _sessions[id] = s;
        s.ResizeTimer = _window.DispatcherQueue.CreateTimer();
        s.ResizeTimer.Interval = TimeSpan.FromMilliseconds(400);
        s.ResizeTimer.IsRepeating = false;
        s.ResizeTimer.Tick += (_, _) => SendSize(s, force: !s.ScaleSent);
        s.HideTimer = _window.DispatcherQueue.CreateTimer();
        s.HideTimer.Interval = TimeSpan.FromMilliseconds(80);
        s.HideTimer.IsRepeating = false;
        s.HideTimer.Tick += (_, _) => Update(s);
        Log.Info($"rdp {Short(id)} open {node.Host}:{node.Port}");
        Status(id, "connecting");

        try
        {
            s.Client = new RdpClient(_window.Hwnd);
        }
        catch (Exception e)
        {
            Log.Error("rdp client", e);
            _sessions.Remove(id);
            return new { ok = false, error = $"@native.rdpNoClient|{Bridge.Arg(e.Message)}" };
        }
        var q = _window.DispatcherQueue;
        // The client's events come from inside the control: handled a moment later, on the window's queue.
        s.Client.Connected += () => q.TryEnqueue(() => OnConnected(s));
        s.Client.LoginComplete += () => q.TryEnqueue(() =>
        {
            s.LoginDone = true;
            SendSize(s, force: true);
        });
        s.Client.Disconnected += (reason, text) => q.TryEnqueue(() => OnDisconnected(s, reason, text));

        var settings = _vault.Settings;
        string Own(string key, bool global) => node.Get(key) switch
        {
            "on" => "on",
            "off" => "off",
            _ => global ? "on" : "off",
        };
        var resolution = node.Get("resolution") ?? settings.RdpResolution;
        var (w, h) = ((int)((double?)req["width"] ?? 1280), (int)((double?)req["height"] ?? 800));
        s.FixedSize = resolution != "window" && TryParseSize(resolution, out _, out _);
        if (s.FixedSize && TryParseSize(resolution, out var fw, out var fh)) (w, h) = (fw, fh);
        var (desktopScale, deviceScale) = Scales(node);
        var sound = (node.Get("sound") ?? settings.RdpSound) switch
        {
            "local" => 0,
            "remote" => 1,
            _ => 2,
        };
        var depth = node.GetInt("colorDepth") ?? settings.RdpColorDepth;
        s.SentSize = (w, h);
        try
        {
            s.Client.Connect(new RdpConnectOptions(
                node.Host,
                node.Port,
                user,
                domain,
                password,
                w,
                h,
                depth is 15 or 16 or 24 or 32 ? depth : 32,
                Own("clipboard", settings.RdpClipboard) == "on",
                sound,
                Own("nla", settings.RdpNla) == "on",
                Own("certCheck", settings.RdpCertCheck) == "on",
                node.GetBool("console") == true,
                desktopScale,
                deviceScale,
                s.FixedSize,
                PerformanceFlags(node)));
        }
        catch (Exception e)
        {
            Log.Error("rdp connect", e);
            Close(id);
            return new { ok = false, error = e.Message };
        }
        return new { ok = true };
    }

    /// <summary>
    /// Settings → RDP → Performance (and the connection's own choices): what the server draws.
    /// The defaults, as in Orkestro Classic: font smoothing on, the rest off.
    /// </summary>
    private int PerformanceFlags(Node node)
    {
        var global = _vault.Store.IsOpen ? _vault.Store.File.Root["settings"]?["rdpPerf"] as JsonObject : null;
        var own = node.Json["perf"] as JsonObject;
        bool On(string key, bool fallback) => (string?)own?[key] switch
        {
            "on" => true,
            "off" => false,
            _ => global?[key] is JsonValue v && v.TryGetValue<bool>(out var b) ? b : fallback,
        };
        var flags = 0;
        if (!On("wallpaper", false)) flags |= 0x01; // TS_PERF_DISABLE_WALLPAPER
        if (!On("fulldrag", false)) flags |= 0x02; // TS_PERF_DISABLE_FULLWINDOWDRAG
        if (!On("menuanim", false)) flags |= 0x04; // TS_PERF_DISABLE_MENUANIMATIONS
        if (!On("themes", false)) flags |= 0x08; // TS_PERF_DISABLE_THEMING
        if (On("font", true)) flags |= 0x80; // TS_PERF_ENABLE_FONT_SMOOTHING
        if (On("comp", false)) flags |= 0x100; // TS_PERF_ENABLE_DESKTOP_COMPOSITION
        return flags;
    }

    private static bool TryParseSize(string text, out int w, out int h)
    {
        w = h = 0;
        var parts = text.Split('x');
        return parts.Length == 2 && int.TryParse(parts[0], out w) && int.TryParse(parts[1], out h) && w > 0 && h > 0;
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    /// <summary>Windows' scale on the server: the screen's own with High DPI, times the picture scale.</summary>
    private (int Desktop, int Device) Scales(Node? node)
    {
        var s = _vault.Settings;
        var highDpi = (node?.Get("highDpi") ?? (s.RdpHighDpi ? "on" : "off")) == "on";
        var zoom = node?.GetInt("zoom") ?? s.RdpZoom;
        var raster = Math.Max(1, GetDpiForWindow(_window.Hwnd)) / 96.0;
        var desktop = Math.Clamp((int)Math.Round((highDpi ? raster : 1.0) * zoom), 100, 500);
        var device = desktop >= 180 ? 180 : desktop >= 140 ? 140 : 100;
        return (desktop, device);
    }

    // ---- events ----

    private void OnConnected(Session s)
    {
        if (s.Closing) return;
        s.Connected = true;
        Log.Info($"rdp {Short(s.Id)} ready");
        Status(s.Id, "ready");
        Update(s);
    }

    private void OnDisconnected(Session s, int reason, string text)
    {
        var was = s.Connected;
        s.Connected = false;
        Update(s);
        if (s.Closing) return;
        Log.Info($"rdp {Short(s.Id)} disconnected {reason}");
        // 1: closed here, 2: by the user on the server, 3: by the server.
        if (was || reason is 1 or 2 or 3)
            Status(s.Id, "closed", reason is 1 or 2 or 3 ? null : Describe(reason, text));
        else
            Status(s.Id, "error", Describe(reason, text));
    }

    /// <summary>
    /// The reason for the tab: a word the page explains in plain language (as Orkestro Classic's
    /// FreeRDP errors), then Windows' own text and the code.
    /// </summary>
    private static string Describe(int reason, string text)
    {
        var word = reason switch
        {
            260 => "DNS_NAME_NOT_FOUND",
            516 or 264 or 520 => "ERRCONNECT_CONNECT_FAILED",
            2055 => "LOGON_FAILURE",
            3335 => "ACCOUNT_LOCKED_OUT",
            3591 => "ACCOUNT_EXPIRED",
            3847 or 4615 => "PASSWORD_EXPIRED",
            2823 => "ACCOUNT_DISABLED",
            2567 => "ACCOUNT_RESTRICTION",
            _ => null,
        };
        var lines = new List<string>();
        if (word is not null) lines.Add(word);
        if (text.Length > 0) lines.Add(text);
        lines.Add($"[{reason}]");
        return string.Join("\n", lines);
    }

    // ---- placing the picture ----

    private bool _moved;

    /// <summary>A dialog of the page or the window's state changed: show or hide every picture.</summary>
    public void UpdateAll() => UpdateAll(moved: false);

    /// <summary>The main window moved or changed size: the windows follow it.</summary>
    public void UpdateAll(bool moved)
    {
        _moved = moved;
        try
        {
            foreach (var s in _sessions.Values) Update(s);
        }
        finally
        {
            _moved = false;
        }
    }

    public void SetOverlays(List<(int X, int Y, int W, int H)> overlays)
    {
        _overlays = overlays;
        UpdateAll();
    }

    private void Update(Session s)
    {
        if (s.Client is not { } c) return;
        try
        {
            var show = s.Connected && !s.Closing && s.Place is { W: > 1, H: > 1 } && _window.NativeAllowed;
            if (show)
            {
                var p = s.Place!.Value;
                // Moving the window when nothing moved makes it blink: only when it did.
                if (s.Bounds != p || !s.Shown || _moved)
                {
                    c.SetBounds(p.X, p.Y, p.W, p.H);
                    s.Bounds = p;
                }
                // Floating menus over the picture: holes, so they show through.
                var holes = _overlays
                    .Select(o => (X: o.X - p.X, Y: o.Y - p.Y, o.W, o.H))
                    .Where(o => o.X < p.W && o.Y < p.H && o.X + o.W > 0 && o.Y + o.H > 0)
                    .ToList();
                var key = string.Join(";", holes) + $"|{p.W}x{p.H}";
                if (key != s.Holes)
                {
                    s.Holes = key;
                    Win32.SetHoles(c.Handle, p.W, p.H, holes);
                }
            }
            if (show != s.Shown)
            {
                c.Visible = show;
                s.Shown = show;
            }
        }
        catch (Exception e)
        {
            Log.Error("rdp place", e);
        }
    }

    /// <summary>Hide at once the windows waiting to hide: another session's window is up now.</summary>
    private void HidePending(Session except)
    {
        foreach (var other in _sessions.Values)
        {
            if (other == except || other.HideTimer is not { IsRunning: true } t) continue;
            t.Stop();
            Update(other);
        }
    }

    /// <summary>The picture of a shown session goes to its tab (shown there while its window is hidden).</summary>
    private void Snapshot(Session s)
    {
        if (!s.Shown || s.Client is not { } c) return;
        if (Win32.Snapshot(c.Handle) is { } url) _bridge.Emit("rdp.snapshot", new { sessionId = s.Id, url });
    }

    /// <summary>A dialog is about to cover the sessions: their pictures go to the page first.</summary>
    public void SnapshotShown()
    {
        foreach (var s in _sessions.Values) Snapshot(s);
    }

    private void QueueResize(Session s)
    {
        if (!s.Connected || !s.LoginDone || s.FixedSize || s.ResizeTimer is null) return;
        s.ResizeTimer.Interval = TimeSpan.FromMilliseconds(400);
        s.ResizeTimer.Stop();
        s.ResizeTimer.Start();
    }

    /// <summary>The tab's size goes to the server (Windows 8.1 / Server 2012 R2 and newer; older ones keep theirs).</summary>
    private void SendSize(Session s, bool force = false)
    {
        if (s.Client is null || !s.Connected || !s.LoginDone || s.Place is not { } p) return;
        if (!force && (p.W, p.H) == s.SentSize) return;
        var (w, h) = s.FixedSize ? s.SentSize : (p.W, p.H);
        var (desktop, device) = Scales(_vault.FindNode(s.NodeId));
        if (s.Client.UpdateDisplay(w, h, desktop, device))
        {
            s.SentSize = (w, h);
            s.ScaleSent = true;
            Log.Info($"rdp {Short(s.Id)} size {w}x{h} scale {desktop}");
        }
        else if (!s.ScaleSent && ++s.ScaleTries <= 5 && s.ResizeTimer is { } t)
        {
            // Just after signing in the server may not take it yet: again in a moment.
            t.Interval = TimeSpan.FromSeconds(1);
            t.Stop();
            t.Start();
        }
    }

    // ---- closing ----

    public void Close(string id)
    {
        if (!_sessions.Remove(id, out var s)) return;
        s.Closing = true;
        s.ResizeTimer?.Stop();
        s.HideTimer?.Stop();
        var client = s.Client;
        s.Client = null;
        try
        {
            client?.Dispose();
        }
        catch (Exception e)
        {
            Log.Error("rdp close", e);
        }
    }

    public void CloseAll()
    {
        foreach (var id in _sessions.Keys.ToList()) Close(id);
    }

    private void Status(string id, string status, string? message = null) =>
        _bridge.Emit("rdp.status", new { sessionId = id, status, message });

    private static string Short(string id) => id.Length > 8 ? id[..8] : id;
}
