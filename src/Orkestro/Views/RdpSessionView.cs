using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Orkestro.Core.Model;
using Orkestro.Core.Net;
using Orkestro.Rdp;
using Orkestro.Services;

namespace Orkestro.Views;

/// <summary>
/// A Remote Desktop tab. The picture is the window of Windows' own client, placed over the tab's
/// area. It is on the screen only while its tab is selected and nothing must show over it (a
/// dialog, the settings); otherwise it stays shown but off the screen (RdpClient.OnScreen), so
/// it comes back at once with its picture: a window hidden and shown again blinked. Before it
/// leaves the screen for a dialog, its picture is taken and shown in the tab.
/// </summary>
public sealed partial class RdpSessionView : Grid, ITabContent
{
    private readonly MainWindow _window;
    private readonly Border _viewport = new() { Background = new SolidColorBrush(Colors.Black) };
    private readonly StackPanel _overlay = new() { Spacing = 12, MaxWidth = 460, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly ProgressRing _ring = new() { IsActive = true, Width = 32, Height = 32 };
    private readonly TextBlock _title = new() { TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Colors.White) };
    private readonly TextBlock _details = new() { TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, Foreground = new SolidColorBrush(Colors.LightGray) };
    private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly DispatcherQueueTimer _resizeTimer;
    private readonly DispatcherQueueTimer _hideTimer;
    private readonly DispatcherQueueTimer _scaleTimer;
    private readonly Image _snapshot = new() { Stretch = Stretch.Fill };
    private RdpClient? _client;
    private bool _shown;
    private bool _loginDone;
    private int _scaleSends;
    private bool _started;
    private bool _selected = true;
    private bool _connected;

    /// <summary>
    /// Connected, its picture not there yet (1.18): the window stays off the screen and the tab goes on saying
    /// "Connecting…". For up to half a second there was nothing in it to show, and black squares with parts of another
    /// server's desktop were seen in that moment.
    /// </summary>
    private bool _waitsForPicture;
    private readonly DispatcherQueueTimer _pictureTimer;
    private double _connectedClock;

    /// <summary>The first picture follows the sign-in at once: this much more, for all of it to be drawn.</summary>
    private const int PictureAfterSignIn = 250;

    /// <summary>Never longer: a server that asks for the sign-in on its own screen tells of none until then.</summary>
    private const int PictureAtMost = 2000;
    private bool _closing;
    private bool _fixedSize;
    private (int W, int H) _sentSize;

    public RdpSessionView(MainWindow window, string nodeId, TypedSignIn? signIn = null)
    {
        _window = window;
        NodeId = nodeId;
        SignIn = signIn;
        _overlay.Children.Add(_ring);
        _overlay.Children.Add(_title);
        _overlay.Children.Add(_details);
        _overlay.Children.Add(_buttons);
        var layers = new Grid();
        layers.Children.Add(_snapshot);
        layers.Children.Add(_overlay);
        _viewport.Child = layers;
        Children.Add(_viewport);

        // The window hides a moment after its picture is in the tab (and after the next tab's window is up).
        _hideTimer = DispatcherQueue.CreateTimer();
        _hideTimer.Interval = TimeSpan.FromMilliseconds(30);
        _hideTimer.IsRepeating = false;
        _hideTimer.Tick += (_, _) =>
        {
            // Still needed? (the dialog may have closed meanwhile)
            if (_selected && _window.NativeAllowed) return;
            HideNow();
        };

        // An older client does not take the scale with the connection: it is sent after signing in,
        // again until the server takes it, and once only (every time it is told, the server builds
        // its picture again: the picture came in pieces for a few seconds).
        _scaleTimer = DispatcherQueue.CreateTimer();
        _scaleTimer.Interval = TimeSpan.FromMilliseconds(500);
        _scaleTimer.IsRepeating = true;
        _scaleTimer.Tick += (_, _) =>
        {
            if (SendSize(force: true) || ++_scaleSends >= 20) _scaleTimer.Stop();
        };

        _pictureTimer = DispatcherQueue.CreateTimer();
        _pictureTimer.IsRepeating = false;
        _pictureTimer.Tick += (_, _) => ShowPicture();

        _resizeTimer = DispatcherQueue.CreateTimer();
        _resizeTimer.Interval = TimeSpan.FromMilliseconds(500);
        _resizeTimer.IsRepeating = false;
        _resizeTimer.Tick += (_, _) => SendSize();

        Loaded += (_, _) =>
        {
            QueueUpdateNative();
            TryStart();
        };
        Unloaded += (_, _) => UpdateNative();
        _viewport.SizeChanged += (_, _) =>
        {
            TryStart();
            QueueUpdateNative();
            if (_connected && _loginDone && !_fixedSize)
            {
                _resizeTimer.Stop();
                _resizeTimer.Start();
            }
        };
        // After the layout pass, once for many: placing the Remote Desktop window inside WinUI's own
        // layout event would run into WinUI while it is busy.
        LayoutUpdated += (_, _) => QueueUpdateNative();
    }

    /// <summary>Connect once the tab is shown with its real size (it may be added hidden).</summary>
    private void TryStart()
    {
        if (_started || !IsLoaded || _viewport.ActualWidth < 1 || _viewport.ActualHeight < 1) return;
        _started = true;
        // Not inside a layout event: the client's window is made once WinUI has finished this pass.
        DispatcherQueue.TryEnqueue(async () =>
        {
            try
            {
                await StartAsync();
            }
            catch (Exception e)
            {
                Log.Error("rdp start", e);
                ShowStatus(L.T("Session_Failed"), busy: false, details: e.Message, canReconnect: true);
            }
        });
    }

    private bool _updateQueued;

    private void QueueUpdateNative()
    {
        if (_updateQueued || _client is null) return;
        _updateQueued = true;
        DispatcherQueue.TryEnqueue(() =>
        {
            _updateQueued = false;
            UpdateNative();
        });
    }

    public string? NodeId { get; }

    public TypedSignIn? SignIn { get; }

    private async Task StartAsync()
    {
        var node = _window.FindNode(NodeId);
        if (node is null)
        {
            _window.CloseTab(this);
            return;
        }
        // "Connect as…": never the saved sign-in, always asked for (or the one typed for the tab it came from).
        if (SignIn is { IsTyped: true } typed) _signIn.Type(new RdpSignIn(typed.User, typed.Domain, typed.Password), null);
        await ConnectAsync(node);
    }

    /// <summary>The sign-in of this tab: the saved one, read again at every connection, or the one typed for it.</summary>
    private readonly TabSignIn _signIn = new();

    /// <summary>The connection's saved sign-in as it is now; null without a saved password, and for "Connect as…" (never the saved one).</summary>
    private RdpSignIn? Saved(Node node) =>
        SignIn is null && _window.DecryptPassword(node) is { } password ? new RdpSignIn(node.Username, node.Domain, password) : null;

    /// <summary>Counts the attempts: an attempt that was followed by another (Reconnect) stops quietly.</summary>
    private int _attempt;

    /// <summary>
    /// Its VPN first (the folder's or its own, Settings → VPN); without a saved password, the
    /// server's address is checked before the password is asked for; then the session.
    /// </summary>
    private async Task ConnectAsync(Node node)
    {
        var attempt = ++_attempt;
        _wrongPassword = false;
        _endPending = false;
        _endTicket++;
        StopReturning();
        _reconnectOver = false;
        SetLive(true);
        bool Stale() => _closing || attempt != _attempt;
        var vpn = await _window.Vpn.EnsureAsync(node, this, name => ShowStatus(L.F("Vpn_Step", name), busy: true));
        if (Stale() || vpn.Cancelled) return;
        if (vpn.Error is not null)
        {
            ShowStatus(L.T("Vpn_Failed"), busy: false, details: vpn.Error, canReconnect: true);
            return;
        }
        // The saved sign-in as it is now (1.16): one changed since the tab was opened counts. Without a saved
        // password it is asked for once the server is seen to answer.
        if (SignIn is null) _signIn.Read(Saved(node));
        if (_signIn.Current is null)
        {
            ShowStatus(L.F("Session_ConnectingTo", node.Host), busy: true);
            var unreachable = await AddressCheck.RunAsync(node.Host, node.Port, vpn.Fresh);
            if (Stale()) return;
            if (unreachable is not null)
            {
                ShowStatus(L.T("Session_Failed"), busy: false, details: unreachable, canReconnect: true);
                return;
            }
            // "Connect as…": the user name and password empty, the domain only from its own field (owner, 0.45).
            var c = await Dialogs.CredentialsAsync(node.Host, withDomain: true, SignIn is null ? node.Username : "", node.Domain);
            if (Stale()) return;
            if (c is null)
            {
                // Cancelled: a tab never connected closes, as before; otherwise it says the session ended.
                if (!_everConnected) _window.CloseTab(this);
                else ShowStatus(L.T("Session_Ended"), busy: false, canReconnect: true);
                return;
            }
            _signIn.Type(new RdpSignIn(c.Value.User, c.Value.Domain, c.Value.Password), Saved(node));
            if (SignIn is { } typed)
            {
                typed.Set(c.Value.User, c.Value.Domain, c.Value.Password);
                _window.SignInTyped();
            }
        }
        // The Remote Desktop control is made on the window's thread and takes a moment (the first one
        // up to a second): the new tab is drawn first. Made at once, it held up WinUI's own drawing of
        // the selected tab, which showed grey, with a frame and a white corner, until the control was there.
        await Frames.AfterAsync(2);
        if (Stale()) return;
        Connect(node);
    }

    private void Connect(Node node)
    {
        ShowStatus(L.F("Session_ConnectingTo", node.Host), busy: true);
        _hideTimer.Stop();
        _scaleTimer.Stop();
        // Connect again over a working session: the old session is over from here on. Still marked
        // connected, the new control's window came on the screen at once, empty and white, over the
        // "connecting" page.
        _connected = false;
        NoPictureYet();
        HideNow();
        _shown = false;
        _loginDone = false;
        _client?.Dispose();
        _client = null;
        _snapshot.Source = null;
        try
        {
            _client = new RdpClient(_window.Hwnd);
        }
        catch (Exception e)
        {
            Log.Error("rdp client", e);
            ShowStatus(L.T("Rdp_NoClient"), busy: false, details: e.Message, canReconnect: false);
            return;
        }
        // The client's events come from inside the control: the work is done a moment later, on the
        // window's own queue, not inside them.
        // Only this control's events count: a control closed by a new connection may still report.
        var client = _client;
        _client.Connected += () => DispatcherQueue.TryEnqueue(() =>
        {
            if (ReferenceEquals(client, _client)) OnConnected();
        });
        _client.LoginComplete += () => DispatcherQueue.TryEnqueue(() =>
        {
            if (ReferenceEquals(client, _client)) OnLoginComplete();
        });
        _client.Disconnected += (reason, extended, text) => DispatcherQueue.TryEnqueue(() =>
        {
            if (ReferenceEquals(client, _client)) OnDisconnected(reason, extended, text);
        });

        var s = _window.Settings;
        string Own(string key, bool global) => node.Get(key) switch
        {
            "on" => "on",
            "off" => "off",
            _ => global ? "on" : "off",
        };
        var resolution = node.Get("resolution") ?? s.RdpResolution;
        var highDpi = Own("highDpi", s.RdpHighDpi) == "on";
        var zoom = node.GetInt("zoom") ?? s.RdpZoom;
        var raster = XamlRoot?.RasterizationScale ?? 1.0;
        var desktopScale = Math.Clamp((int)Math.Round((highDpi ? raster : 1.0) * zoom), 100, 500);
        var deviceScale = desktopScale >= 180 ? 180 : desktopScale >= 140 ? 140 : 100;
        var (w, h) = PhysicalSize();
        _fixedSize = resolution != "window" && TryParseSize(resolution, out _, out _);
        if (_fixedSize && TryParseSize(resolution, out var fw, out var fh))
        {
            w = fw;
            h = fh;
        }
        var sound = (node.Get("sound") ?? s.RdpSound) switch
        {
            "local" => 0,
            "remote" => 1,
            _ => 2,
        };
        var depth = node.GetInt("colorDepth") ?? s.RdpColorDepth;
        var signIn = _signIn.Current ?? new RdpSignIn(node.Username, node.Domain, "");
        // A domain in the user name wins over the Domain box (".\user" → "user" of ".").
        var (user, domain) = SignInName.ForRdp(signIn.User, signIn.Domain);
        _sentSize = (w, h);
        try
        {
            var options = new RdpConnectOptions(
                node.Host,
                node.Port,
                user,
                domain,
                signIn.Password,
                w,
                h,
                depth is 15 or 16 or 24 or 32 ? depth : 32,
                Own("clipboard", s.RdpClipboard) == "on",
                sound,
                Own("nla", s.RdpNla) == "on",
                Own("certCheck", s.RdpCertCheck) == "on",
                node.GetBool("console") == true,
                desktopScale,
                deviceScale,
                _fixedSize,
                PerformanceFlags(node));
            // For Connection details; the password stays out of it.
            _sent = options with { Password = null };
            _connectedAt = null;
            // Over the tab before connecting (hidden): the client's windows are centred over it.
            UpdateNative();
            _client.Connect(options);
        }
        catch (Exception e)
        {
            Log.Error("rdp connect", e);
            ShowStatus(L.T("Session_Failed"), busy: false, details: e.Message, canReconnect: true);
        }
    }

    /// <summary>
    /// Settings → Remote Desktop → Performance (and the connection's own choices): what the server
    /// draws. Unless chosen, the defaults of AppSettings.RdpPerfDefault (one place for them).
    /// </summary>
    private int PerformanceFlags(Node node)
    {
        var global = _window.Settings.Json["rdpPerf"] as System.Text.Json.Nodes.JsonObject;
        var own = node.Json["perf"] as System.Text.Json.Nodes.JsonObject;
        bool On(string key) => (string?)own?[key] switch
        {
            "on" => true,
            "off" => false,
            _ => global?[key] is System.Text.Json.Nodes.JsonValue v && v.TryGetValue<bool>(out var b) ? b : AppSettings.RdpPerfDefault(key),
        };
        var flags = 0;
        if (!On("wallpaper")) flags |= 0x01; // TS_PERF_DISABLE_WALLPAPER
        if (!On("fulldrag")) flags |= 0x02; // TS_PERF_DISABLE_FULLWINDOWDRAG
        if (!On("menuanim")) flags |= 0x04; // TS_PERF_DISABLE_MENUANIMATIONS
        if (!On("themes")) flags |= 0x08; // TS_PERF_DISABLE_THEMING
        if (On("font")) flags |= 0x80; // TS_PERF_ENABLE_FONT_SMOOTHING
        if (On("comp")) flags |= 0x100; // TS_PERF_ENABLE_DESKTOP_COMPOSITION
        return flags;
    }

    /// <summary>
    /// Tab menu → Connection details (as in Orkestro X): what this session asked the server for. Windows' client
    /// doesn't tell what the server chose, so these are the values sent; "Copy" puts them on the clipboard.
    /// </summary>
    public async Task ShowInfoAsync()
    {
        var node = _window.FindNode(NodeId);
        var rows = new List<(string Label, string Value)>();
        string OnOff(bool on) => on ? L.T("Info_On") : L.T("Info_Off");
        if (_sent is { } o)
        {
            rows.Add((L.T("Info_Server"), $"{o.Host}:{o.Port}"));
            rows.Add((L.T("Info_Connected"), _connectedAt is { } at ? at.ToString("g", Core.Localization.Strings.Culture) : L.T("Info_NotConnected")));
            rows.Add((L.T("Info_Screen"), $"{o.Width} × {o.Height}"));
            rows.Add((L.T("Info_Scale"), $"{o.DesktopScale} %"));
            rows.Add((L.T("Info_Fit"), OnOff(o.Fit)));
            rows.Add((L.T("Info_Depth"), L.F("Info_Bits", o.ColorDepth)));
            rows.Add((L.T("Info_Nla"), OnOff(o.Nla)));
            rows.Add((L.T("Info_Console"), OnOff(o.Console)));
            rows.Add((L.T("Info_Clipboard"), OnOff(o.Clipboard)));
            rows.Add((L.T("Info_Sound"), o.Sound switch
            {
                0 => L.T("Sound_Local"),
                1 => L.T("Sound_Remote"),
                _ => L.T("Sound_Off"),
            }));
            var f = o.PerformanceFlags;
            var shown = new List<string>();
            if ((f & 0x01) == 0) shown.Add(L.T("Perf_wallpaper"));
            if ((f & 0x02) == 0) shown.Add(L.T("Perf_fulldrag"));
            if ((f & 0x04) == 0) shown.Add(L.T("Perf_menuanim"));
            if ((f & 0x08) == 0) shown.Add(L.T("Perf_themes"));
            if ((f & 0x80) != 0) shown.Add(L.T("Perf_font"));
            if ((f & 0x100) != 0) shown.Add(L.T("Perf_comp"));
            rows.Add((L.T("Info_Perf"), shown.Count > 0 ? string.Join(", ", shown).ToLower(Core.Localization.Strings.Culture) : L.T("Info_PerfNone")));
        }
        else
        {
            rows.Add((L.T("Info_Server"), node is null ? "" : $"{node.Host}:{node.Port}"));
            rows.Add((L.T("Info_Connected"), L.T("Info_NotConnected")));
        }
        var grid = new Grid { ColumnSpacing = 16, RowSpacing = 6, MinWidth = 420 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (var i = 0; i < rows.Count; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var label = new TextBlock { Text = rows[i].Label, Style = FormLook.Styled("OrkHint"), VerticalAlignment = VerticalAlignment.Top };
            var value = new TextBlock { Text = rows[i].Value, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
            Grid.SetRow(label, i);
            Grid.SetRow(value, i);
            Grid.SetColumn(value, 1);
            grid.Children.Add(label);
            grid.Children.Add(value);
        }
        var dialog = new ContentDialog
        {
            Title = L.F("Info_Title", node?.Name ?? ""),
            Content = new ScrollViewer { Content = grid, MaxHeight = 480 },
            PrimaryButtonText = L.T("Info_Copy"),
            CloseButtonText = L.T("Info_Close"),
            DefaultButton = ContentDialogButton.Close,
        };
        if (await Dialogs.ShowAsync(dialog) == ContentDialogResult.Primary)
        {
            var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
            package.SetText(string.Join(Environment.NewLine, rows.Select(r => $"{r.Label}: {r.Value}")));
            Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
        }
    }

    /// <summary>The end on the screen is a wrong password: its main button is "Enter password…".</summary>
    private bool _wrongPassword;

    /// <summary>
    /// A double click in the tree after the end: the end screen's main button. After a wrong password that was
    /// corrected in the connection meanwhile it simply connects.
    /// </summary>
    public void Resume()
    {
        var corrected = _window.FindNode(NodeId) is { } node && _signIn.IsChanged(Saved(node));
        if (_wrongPassword && !corrected) _ = EnterPasswordAsync();
        else Reconnect();
    }

    /// <summary>
    /// Tab menu → Reconnect. While a dropped session is being brought back: as that screen's "Reconnect" (0.66), which
    /// first drops the attempt under way (its disconnect would otherwise end the new connection).
    /// </summary>
    public void Reconnect()
    {
        if (_closing || !_started) return;
        if (_returning)
        {
            ReconnectNow();
            return;
        }
        if (_window.FindNode(NodeId) is { } node) _ = ConnectAsync(node);
    }

    /// <summary>
    /// Ctrl+Alt+Del, chosen in <paramref name="menu"/>: once it has closed. A menu item's Click comes while its menu
    /// is still open, and the session needs the keyboard, which the menu gives back as it closes; its Closed comes
    /// after WinUI has put the focus back (0.43; before, a fixed 250 ms that a slow close could outlast).
    /// </summary>
    public void SendCtrlAltDel(Microsoft.UI.Xaml.Controls.Primitives.FlyoutBase? menu = null)
    {
        if (menu is { IsOpen: true })
        {
            void Closed(object? sender, object e)
            {
                menu.Closed -= Closed;
                DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, SendCtrlAltDelNow);
            }
            menu.Closed += Closed;
            return;
        }
        SendCtrlAltDelNow();
    }

    private void SendCtrlAltDelNow()
    {
        if (_closing) return;
        Log.Info("rdp: Ctrl+Alt+Del");
        _client?.SendCtrlAltDel();
    }

    public bool IsConnected => _connected;

    private static bool TryParseSize(string text, out int w, out int h)
    {
        w = h = 0;
        var parts = text.Split('x');
        return parts.Length == 2 && int.TryParse(parts[0], out w) && int.TryParse(parts[1], out h) && w > 0 && h > 0;
    }

    private (int W, int H) PhysicalSize()
    {
        var scale = XamlRoot?.RasterizationScale ?? 1.0;
        var w = (int)Math.Round(Math.Max(_viewport.ActualWidth, 320) * scale);
        var h = (int)Math.Round(Math.Max(_viewport.ActualHeight, 240) * scale);
        return (w, h);
    }

    /// <summary>Now the server can take the tab's size and the screen's scale.</summary>
    private void OnLoginComplete()
    {
        if (_closing) return;
        _loginDone = true;
        if (_waitsForPicture) StartPictureTimer(PictureAfterSignIn);
        _scaleSends = 0;
        _scaleTimer.Stop();
        if (_client?.ScaleWithConnection == true)
        {
            SendSize(); // only if the tab's size changed while it was connecting
            return;
        }
        if (!SendSize(force: true)) _scaleTimer.Start();
    }

    private bool _everConnected;

    /// <summary>What was sent for the last connection (no password), and when it came up: Connection details.</summary>
    private RdpConnectOptions? _sent;
    private DateTime? _connectedAt;

    private void OnConnected()
    {
        if (_closing) return;
        _connectedAt = DateTime.Now;
        if (_endPending)
        {
            _endPending = false;
            _endTicket++;
            Log.Info("rdp connected after a disconnect while connecting: the server sent the connection on");
        }
        if (_returning)
        {
            Log.Info("rdp reconnect: connected");
            _plan.Connected(AwakeClock.Now);
        }
        StopReturning();
        _reconnectOver = false;
        _connected = true;
        _everConnected = true;
        SetLive(true); // back from bringing it back (grey meanwhile)
        _waitsForPicture = true;
        _connectedClock = AwakeClock.Now;
        StartPictureTimer(PictureAtMost);
        // Nothing to press any more ("Reconnect", "Cancel" of bringing it back): it is here.
        if (_window.FindNode(NodeId) is { } node) ShowStatus(L.F("Session_ConnectingTo", node.Host), busy: true);
        UpdateNative();
    }

    private void StartPictureTimer(int milliseconds)
    {
        _pictureTimer.Stop();
        _pictureTimer.Interval = TimeSpan.FromMilliseconds(milliseconds);
        _pictureTimer.Start();
    }

    private void NoPictureYet()
    {
        _pictureTimer.Stop();
        _waitsForPicture = false;
    }

    /// <summary>The session's window comes on the screen, with its picture.</summary>
    private void ShowPicture()
    {
        if (_closing || !_connected || !_waitsForPicture) return;
        NoPictureYet();
        Log.Info($"rdp picture shown {(AwakeClock.Now - _connectedClock) * 1000:0} ms after connecting{(_loginDone ? "" : ", no sign-in yet")}");
        UpdateNative();
        if (_selected) _client?.Focus();
        // Under the window once it is on the screen: gone before it, the tab was empty for a frame.
        Frames.After(2, () =>
        {
            if (_connected && !_waitsForPicture) _overlay.Visibility = Visibility.Collapsed;
        });
    }

    // ---- Bringing a dropped session back (owner, 0.53; 0.55: by connecting anew; 1.17: waiting for its VPN) ----

    /// <summary>A dropped session is being brought back: attempts, or waiting for the network or its VPN.</summary>
    private bool _returning;

    private readonly RdpReturn _plan = new();

    /// <summary>What the tab waits for now (None: an attempt), so that its screen is made only when that changes.</summary>
    private RdpLack _waitsFor;

    /// <summary>Cancelled or given up: the disconnect that follows says nothing of its own.</summary>
    private bool _reconnectOver;

    /// <summary>
    /// Every attempt failed: until then (AwakeClock) the tab still looks whether its VPN or the network goes and comes
    /// back. A VPN whose way is broken stays "connected" for Windows for minutes; turned off and on, the tabs follow.
    /// </summary>
    private double? _watchUntil;
    private bool _watchSawLack;

    private DispatcherQueueTimer? _returnTimer;
    private bool _returnLooking;

    /// <summary>
    /// A session that was up dropped (the network, a VPN turned off): it is brought back on this tab's own screen,
    /// by connecting anew with the same sign-in (the server puts the user back into the session left open): the plan
    /// is RdpReturn's. The VPN is left as it is.
    /// </summary>
    private void StartReturning(string why)
    {
        Log.Info($"rdp reconnect: {why}, brought back on this tab's screen");
        _scaleTimer.Stop();
        _plan.Dropped(AwakeClock.Now);
        _watchUntil = null;
        _returning = true;
        _reconnectOver = false;
        _waitsFor = RdpLack.None;
        ShowStatus(L.T("Session_Reconnecting"), busy: true, reconnectNow: ReconnectNow, cancel: CancelReconnect, live: false);
        NextLook(0.01);
    }

    private void NextLook(double seconds)
    {
        if (_returnTimer is null)
        {
            _returnTimer = DispatcherQueue.CreateTimer();
            _returnTimer.IsRepeating = false;
            _returnTimer.Tick += async (_, _) =>
            {
                try
                {
                    await LookAsync();
                }
                catch (Exception e)
                {
                    Log.Error("rdp reconnect", e);
                    if (_returning || _watchUntil is not null) NextLook(5);
                }
            };
        }
        _returnTimer.Stop();
        _returnTimer.Interval = TimeSpan.FromSeconds(seconds);
        _returnTimer.Start();
    }

    /// <summary>What is missing to connect, and the VPN's name when it is that.</summary>
    private async Task<(RdpLack Lack, string Vpn)> LackAsync(Node node)
    {
        if (!await Task.Run(Core.Vpn.WindowsVpn.Online)) return (RdpLack.Network, "");
        var vpn = _window.Vpn.NameFor(node);
        if (vpn is null || await Task.Run(() => Core.Vpn.WindowsVpn.State(vpn)) == Core.Vpn.VpnState.Connected) return (RdpLack.None, "");
        return (RdpLack.Vpn, vpn);
    }

    /// <summary>One look: an attempt still under way — wait; else what the plan says.</summary>
    private async Task LookAsync()
    {
        if (_closing || _returnLooking || !(_returning || _watchUntil is not null)) return;
        if (_returning && _client?.State is 1 or 2)
        {
            NextLook(1);
            return;
        }
        if (_window.FindNode(NodeId) is not { } node)
        {
            StopReturning();
            return;
        }
        var attempt = _attempt;
        RdpLack lack;
        string vpn;
        _returnLooking = true;
        try
        {
            (lack, vpn) = await LackAsync(node);
        }
        finally
        {
            _returnLooking = false;
        }
        if (_closing || attempt != _attempt) return;
        if (_watchUntil is { } until)
        {
            Watch(lack, until);
            return;
        }
        if (!_returning) return;
        var step = _plan.Next(lack, AwakeClock.Now);
        switch (step.Kind)
        {
            case RdpStepKind.Wait:
                if (_waitsFor != lack)
                {
                    _waitsFor = lack;
                    Log.Info($"rdp reconnect: waits for {(lack == RdpLack.Vpn ? "its VPN" : "a network")}");
                    ShowStatus(L.T("Session_Reconnecting"), busy: true,
                        details: lack == RdpLack.Vpn ? L.F("Session_WaitVpn", vpn) : L.T("Session_WaitNetwork"),
                        reconnectNow: ReconnectNow, cancel: CancelReconnect, live: false);
                }
                NextLook(2);
                break;
            case RdpStepKind.Pause:
                NextLook(step.After);
                break;
            case RdpStepKind.Attempt:
                _waitsFor = RdpLack.None;
                Log.Info($"rdp reconnect: attempt {step.Number} of {RdpReturn.Attempts}");
                Connect(node); // a new connection, the attempt before it (if any) closed
                ShowStatus(L.T("Session_Reconnecting"), busy: true, details: L.F("Session_ReconnectAttempt", step.Number, RdpReturn.Attempts),
                    reconnectNow: ReconnectNow, cancel: CancelReconnect, live: false);
                NextLook(1);
                break;
            default:
                Log.Info($"rdp reconnect: {(lack == RdpLack.None ? "every attempt failed" : "waited long enough")}");
                EndReconnecting(L.T("RdpEnd_ReconnectFailed"));
                if (lack == RdpLack.None)
                {
                    _watchUntil = AwakeClock.Now + RdpReturn.Patience;
                    _watchSawLack = false;
                    NextLook(2);
                }
                break;
        }
    }

    private void Watch(RdpLack lack, double until)
    {
        if (AwakeClock.Now >= until)
        {
            _watchUntil = null;
            return;
        }
        if (lack != RdpLack.None) _watchSawLack = true;
        else if (_watchSawLack)
        {
            StartReturning("the network or the VPN went and came back");
            return;
        }
        NextLook(2);
    }

    /// <summary>
    /// "Reconnect" (owner, 0.56): as Reconnect of the tab's menu — no more attempts, a connection as any other (its
    /// VPN brought up if it has one, the address checked, signing in). The attempts themselves leave the VPN alone.
    /// </summary>
    private void ReconnectNow()
    {
        if (!_returning || _window.FindNode(NodeId) is not { } node) return;
        Log.Info("rdp reconnect: Reconnect, connecting as from the tab's menu");
        StopReturning();
        // The attempt under way goes now: what it would still report (a disconnect) must not end the new connection.
        _client?.Dispose();
        _client = null;
        _ = ConnectAsync(node);
    }

    private void CancelReconnect()
    {
        if (!_returning) return;
        Log.Info("rdp reconnect: cancelled");
        EndReconnecting("");
    }

    private void EndReconnecting(string details)
    {
        StopReturning();
        _reconnectOver = true;
        _client?.Disconnect();
        ShowStatus(L.T("Session_Ended"), busy: false, details: details, canReconnect: true);
    }

    private void StopReturning()
    {
        _returning = false;
        _watchUntil = null;
        _returnTimer?.Stop();
    }

    private void OnDisconnected(int reason, int extended, string text)
    {
        if (_returning || _reconnectOver)
        {
            // An attempt failed (the next one comes from the timer), or the end is already on the screen.
            Log.Info($"rdp disconnected {reason}, extended {extended}, while bringing the session back");
            _connected = false;
            NoPictureYet();
            UpdateNative();
            if (!_returning) _reconnectOver = false;
            else if (RdpEnds.IsFinal(reason, extended))
            {
                Log.Info("rdp reconnect: refused, no more attempts");
                StopReturning();
                ShowEnd(false, reason, extended, text);
            }
            return;
        }
        var wasConnected = _connected;
        _connected = false;
        NoPictureYet();
        _loginDone = false;
        _scaleTimer.Stop();
        _snapshot.Source = null;
        UpdateNative();
        if (_closing) return;
        Log.Info($"rdp disconnected {reason}, extended {extended}");
        if (wasConnected && RdpEnds.IsDropped(reason, extended))
        {
            StartReturning($"the session dropped ({reason})");
            return;
        }
        if (wasConnected)
        {
            ShowEnd(wasConnected, reason, extended, text);
            return;
        }
        // Before the session is there, the server may send the connection on (to another server of
        // its farm, as a connection broker does): the client reports a disconnect and is connected a
        // moment later by itself, with no new connect. So the end is shown only if nothing comes
        // within a second; shown at once, "Session ended" flashed for a moment.
        _endPending = true;
        _ = ShowEndLaterAsync(_client, ++_endTicket, _attempt, reason, extended, text);
    }

    private bool _endPending;

    /// <summary>A pending end is called off by every newer event (connected, a new attempt).</summary>
    private int _endTicket;

    private async Task ShowEndLaterAsync(RdpClient? client, int ticket, int attempt, int reason, int extended, string text)
    {
        await Task.Delay(1000);
        if (_closing || ticket != _endTicket || attempt != _attempt || !ReferenceEquals(client, _client)) return;
        _endPending = false;
        var state = client?.State ?? 0;
        if (state != 0)
        {
            Log.Info($"rdp disconnected {reason} while connecting, the client goes on ({(state == 1 ? "connected" : "connecting")}): not an end");
            return;
        }
        ShowEnd(false, reason, extended, text);
    }

    /// <summary>
    /// The end and its reason under the title (owner, 0.53): this app's own sentence for the usual reasons, Windows'
    /// own text for the rarer ones, nothing where the user did it himself; a wrong password offers to type it.
    /// </summary>
    private void ShowEnd(bool wasConnected, int reason, int extended, string text)
    {
        var end = RdpEnds.Describe(reason, extended, wasConnected);
        var details = end.Key is { } key
            ? (key == "RdpEnd_NotFound" ? L.F(key, _window.FindNode(NodeId)?.Host ?? "") : L.T(key))
            : end.WindowsText ? (text.Trim().Length > 0 ? text.Trim() : L.F("Rdp_Code", reason)) : "";
        Log.Info($"rdp end: {end.Kind}, {(end.Key ?? (end.WindowsText ? "windows text" : "no text"))}");
        var title = end.Kind == RdpEndKind.Ended ? L.T("Session_Ended") : L.T("Session_Failed");
        _wrongPassword = end.Kind == RdpEndKind.WrongPassword;
        ShowStatus(title, busy: false, details: details, canReconnect: true, enterPassword: _wrongPassword);
    }

    /// <summary>
    /// "Enter password…" after a wrong one (owner, 0.53): the sign-in window with the user name filled in and the
    /// password empty; what is typed is kept in memory for this tab only, as with "Connect as…".
    /// </summary>
    private async Task EnterPasswordAsync()
    {
        if (_window.FindNode(NodeId) is not { } node) return;
        var c = await Dialogs.CredentialsAsync(node.Host, withDomain: true, _signIn.Current?.User ?? node.Username, _signIn.Current?.Domain ?? node.Domain);
        if (c is null || _closing) return;
        _signIn.Type(new RdpSignIn(c.Value.User, c.Value.Domain, c.Value.Password), Saved(node));
        if (SignIn is { } typed)
        {
            typed.Set(c.Value.User, c.Value.Domain, c.Value.Password);
            _window.SignInTyped();
        }
        Log.Info("rdp: password typed after a wrong one");
        await ConnectAsync(node);
    }

    /// <summary>A new tab is a session being opened.</summary>
    public bool IsLive { get; private set; } = true;

    public event Action? LiveChanged;

    private void SetLive(bool live)
    {
        if (IsLive == live) return;
        IsLive = live;
        LiveChanged?.Invoke();
    }

    /// <summary>
    /// A step under way (busy) keeps the session live; an end or a failure (not busy) does not. <paramref name="live"/>
    /// says otherwise: bringing a dropped session back is under way, but the session is not working (0.66, grey tab).
    /// </summary>
    private void ShowStatus(string title, bool busy, string details = "", bool canReconnect = false,
        bool enterPassword = false, Action? reconnectNow = null, Action? cancel = null, bool? live = null)
    {
        SetLive(live ?? busy);
        _overlay.Visibility = Visibility.Visible;
        _ring.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        _title.Text = title;
        _details.Text = details;
        _details.Visibility = details.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        // Several lines (a list of causes): from the left, each on its own line, as Microsoft's own windows have it.
        _details.TextAlignment = details.Contains('\n') ? TextAlignment.Left : TextAlignment.Center;
        _buttons.Children.Clear();
        if (busy)
        {
            // Bringing a dropped session back: the next attempt at once, or no more.
            if (reconnectNow is not null)
            {
                var now = new Button { Content = L.T("Session_Reconnect"), Style = (Style)Application.Current.Resources["AccentButtonStyle"] };
                now.Click += (_, _) => reconnectNow();
                _buttons.Children.Add(now);
            }
            if (cancel is not null)
            {
                var stop = new Button { Content = L.T("Common_Cancel") };
                stop.Click += (_, _) => cancel();
                _buttons.Children.Add(stop);
            }
            return;
        }
        if (enterPassword)
        {
            var type = new Button { Content = L.T("Session_EnterPassword"), Style = (Style)Application.Current.Resources["AccentButtonStyle"] };
            type.Click += (_, _) => _ = EnterPasswordAsync();
            _buttons.Children.Add(type);
        }
        else if (canReconnect)
        {
            var again = new Button { Content = L.T("Session_Reconnect"), Style = (Style)Application.Current.Resources["AccentButtonStyle"] };
            again.Click += (_, _) =>
            {
                if (_window.FindNode(NodeId) is { } node) _ = ConnectAsync(node);
            };
            _buttons.Children.Add(again);
        }
        var close = new Button { Content = L.T("Session_Close") };
        close.Click += (_, _) => _window.CloseTab(this);
        _buttons.Children.Add(close);
    }

    /// <summary>
    /// The tab's size and the screen's scale go to the server (Windows 8.1 / Server 2012 R2 and newer;
    /// older ones keep theirs). A fixed resolution keeps its size, the scale still goes.
    /// </summary>
    private bool SendSize(bool force = false)
    {
        if (_client is null || !_connected || !_loginDone) return false;
        var (w, h) = _fixedSize ? _sentSize : PhysicalSize();
        if (!force && (w, h) == _sentSize) return true;
        var node = _window.FindNode(NodeId);
        var s = _window.Settings;
        var highDpi = (node?.Get("highDpi") ?? (s.RdpHighDpi ? "on" : "off")) == "on";
        var zoom = node?.GetInt("zoom") ?? s.RdpZoom;
        var raster = XamlRoot?.RasterizationScale ?? 1.0;
        var desktopScale = Math.Clamp((int)Math.Round((highDpi ? raster : 1.0) * zoom), 100, 500);
        var deviceScale = desktopScale >= 180 ? 180 : desktopScale >= 140 ? 140 : 100;
        if (_client.UpdateDisplay(w, h, desktopScale, deviceScale))
        {
            _sentSize = (w, h);
            Log.Info($"rdp size {w}x{h} scale {desktopScale}");
            return true;
        }
        Log.Info($"rdp size {w}x{h} scale {desktopScale}: not taken yet");
        return false;
    }

    public void SetSelected(bool selected)
    {
        _selected = selected;
        UpdateNative();
        if (selected && _connected && !_waitsForPicture) DispatcherQueue.TryEnqueue(() => _client?.Focus());
    }

    public void UpdateNative()
    {
        try
        {
            PlaceNative();
        }
        catch (Exception e)
        {
            Log.Error("rdp place", e);
        }
    }

    private void PlaceNative()
    {
        if (_client is null) return;
        // Always where the sessions are, also off the screen: it is in place when it comes back. Also while
        // connecting (1.12-beta3): the client's own windows (the server certificate's warning) are placed by this
        // window, which was then still hidden, 150×150 in the screen's top left corner.
        (int X, int Y, int W, int H)? bounds = null;
        if (!_closing)
        {
            if (_selected && IsLoaded && XamlRoot is not null && _viewport.ActualWidth > 1 && _viewport.ActualHeight > 1)
            {
                var scale = XamlRoot.RasterizationScale;
                var p = _viewport.TransformToVisual(null).TransformPoint(new Windows.Foundation.Point(0, 0));
                bounds = ((int)Math.Round(p.X * scale), (int)Math.Round(p.Y * scale),
                    (int)Math.Round(_viewport.ActualWidth * scale), (int)Math.Round(_viewport.ActualHeight * scale));
            }
            bounds ??= _window.SessionBounds(); // not laid out yet (just selected): the tab fills that area
            if (bounds is { } b) _client.SetBounds(b.X, b.Y, b.W, b.H);
        }
        if (!_connected || _closing)
        {
            // No session: no window (the tab shows what happened).
            HideNow();
            _client.Visible = false;
            return;
        }
        // The window is shown from the moment the session is there, also behind another tab (off the
        // screen): a hidden window was drawn from nothing when its tab was first selected.
        if (bounds is not null && !_client.Visible)
        {
            _client.Visible = true;
            Log.Info($"rdp window {bounds.Value.W}x{bounds.Value.H}, desktop {_sentSize.W}x{_sentSize.H}, {(_selected ? "selected" : "behind another tab")}");
        }

        if (_selected && _window.NativeAllowed)
        {
            if (bounds is null || _waitsForPicture) return;
            _hideTimer.Stop();
            if (_hiding % 2 == 1) _hiding++; // leaving the screen is called off
            _client.OnScreen = true;
            _shown = true;
            return;
        }
        if (!_shown) return;
        if (_selected)
        {
            // A dialog or the settings over it: the picture goes into the tab first, then the window leaves the screen.
            if (!_hideTimer.IsRunning && _hiding % 2 == 0)
            {
                _hiding++;
                _ = SnapshotThenHideAsync(_hiding);
            }
            return;
        }
        // Another tab: WinUI draws it first, then this window leaves the screen (it left at once:
        // for a frame or two the tab under it showed what was there before).
        if (_leaving) return;
        _leaving = true;
        Frames.After(2, () =>
        {
            _leaving = false;
            if (_closing || _client is null) return;
            if (_selected) UpdateNative();
            else HideNow();
        });
    }

    private bool _leaving;

    /// <summary>Odd while leaving the screen is under way (a snapshot being taken); a show makes it even again.</summary>
    private int _hiding;

    private async Task SnapshotThenHideAsync(int ticket)
    {
        if (_client is not null && ScreenShot.Jpeg(_client.Handle) is { } jpeg) await ShowSnapshotAsync(jpeg);
        if (ticket != _hiding) return; // on the screen again meanwhile
        _hiding++;
        _hideTimer.Start();
    }

    /// <summary>Off the screen (the window itself stays shown).</summary>
    private void HideNow()
    {
        _hideTimer.Stop();
        if (_hiding % 2 == 1) _hiding++;
        _shown = false;
        if (_client is not null) _client.OnScreen = false;
    }

    private async Task ShowSnapshotAsync(byte[] jpeg)
    {
        try
        {
            using var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
            using (var writer = new Windows.Storage.Streams.DataWriter(stream.GetOutputStreamAt(0)))
            {
                writer.WriteBytes(jpeg);
                await writer.StoreAsync();
                await writer.FlushAsync();
                writer.DetachStream();
            }
            stream.Seek(0);
            var image = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage();
            await image.SetSourceAsync(stream);
            if (_connected) _snapshot.Source = image;
        }
        catch (Exception e)
        {
            Log.Error("snapshot show", e);
        }
    }

    public void Close()
    {
        _closing = true;
        _window.Vpn.Cancel(this);
        _window.Vpn.Release(this);
        _resizeTimer.Stop();
        _hideTimer.Stop();
        _scaleTimer.Stop();
        var client = _client;
        if (client is not null)
        {
            // Off the screen before the session ends: ending, the client draws its window once more,
            // and over the tab shown instead (a newer window lies over the older ones) that flashed.
            var on = client.OnScreen;
            HideNow();
            Log.Info($"rdp end, the window {(on ? "taken off the screen first" : "already off the screen")}");
        }
        _client = null;
        client?.Dispose();
    }
}
