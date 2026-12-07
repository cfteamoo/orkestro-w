using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Orkestro.Core.Model;
using Orkestro.Rdp;
using Orkestro.Services;

namespace Orkestro.Views;

/// <summary>
/// A Remote Desktop tab. The picture is the window of Windows' own client, placed over the tab's
/// area; it hides whenever something must show over it (a dialog, another tab). Before it hides,
/// its picture is taken and shown in the tab, so a dialog has the session under it, not an empty
/// area, and switching tabs doesn't blink.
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
    private bool _closing;
    private bool _fixedSize;
    private (int W, int H) _sentSize;

    public RdpSessionView(MainWindow window, string nodeId)
    {
        _window = window;
        NodeId = nodeId;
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
        _hideTimer.Tick += (_, _) => HideNow();

        // Just after signing in a server may not take the scale yet: it is sent again a little later.
        _scaleTimer = DispatcherQueue.CreateTimer();
        _scaleTimer.Interval = TimeSpan.FromSeconds(1.5);
        _scaleTimer.IsRepeating = true;
        _scaleTimer.Tick += (_, _) =>
        {
            if (++_scaleSends >= 3) _scaleTimer.Stop();
            SendSize(force: true);
        };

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

    private async Task StartAsync()
    {
        var node = _window.FindNode(NodeId);
        if (node is null)
        {
            _window.CloseTab(this);
            return;
        }
        var user = node.Username;
        var domain = node.Domain;
        var password = _window.DecryptPassword(node);
        if (password is null)
        {
            var c = await Dialogs.CredentialsAsync(node.Host, withDomain: true, user, domain);
            if (c is null)
            {
                _window.CloseTab(this);
                return;
            }
            (user, domain, password) = c.Value;
        }
        _credentials = (user, domain, password);
        await ConnectAsync(node);
    }

    private (string User, string Domain, string Password)? _credentials;

    /// <summary>Its VPN first (the folder's or its own, Settings → VPN), then the session.</summary>
    private async Task ConnectAsync(Node node)
    {
        var error = await _window.Vpn.EnsureAsync(node, this, name => ShowStatus(L.F("Vpn_Step", name), busy: true));
        if (_closing) return;
        if (error is not null)
        {
            ShowStatus(L.T("Vpn_Failed"), busy: false, details: error, canReconnect: true);
            return;
        }
        Connect(node);
    }

    private void Connect(Node node)
    {
        ShowStatus(L.F("Session_ConnectingTo", node.Host), busy: true);
        _hideTimer.Stop();
        _scaleTimer.Stop();
        _shown = false;
        _loginDone = false;
        _snapshot.Source = null;
        _client?.Dispose();
        _client = null;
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
        _client.Connected += () => DispatcherQueue.TryEnqueue(OnConnected);
        _client.LoginComplete += () => DispatcherQueue.TryEnqueue(OnLoginComplete);
        _client.Disconnected += (reason, text) => DispatcherQueue.TryEnqueue(() => OnDisconnected(reason, text));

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
        var (user, domain, password) = _credentials ?? (node.Username, node.Domain, "");
        _sentSize = (w, h);
        try
        {
            _client.Connect(new RdpConnectOptions(
                node.Host,
                node.Port,
                user,
                domain,
                password,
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
                PerformanceFlags(node)));
        }
        catch (Exception e)
        {
            Log.Error("rdp connect", e);
            ShowStatus(L.T("Session_Failed"), busy: false, details: e.Message, canReconnect: true);
        }
    }

    /// <summary>
    /// Settings → Remote Desktop → Performance (and the connection's own choices): what the server
    /// draws. As in Orkestro Classic: font smoothing on, the rest off unless chosen.
    /// </summary>
    private int PerformanceFlags(Node node)
    {
        var global = _window.Settings.Json["rdpPerf"] as System.Text.Json.Nodes.JsonObject;
        var own = node.Json["perf"] as System.Text.Json.Nodes.JsonObject;
        bool On(string key, bool fallback) => (string?)own?[key] switch
        {
            "on" => true,
            "off" => false,
            _ => global?[key] is System.Text.Json.Nodes.JsonValue v && v.TryGetValue<bool>(out var b) ? b : fallback,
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

    /// <summary>Tab menu → Reconnect.</summary>
    public void Reconnect()
    {
        if (_closing || !_started) return;
        if (_window.FindNode(NodeId) is { } node) _ = ConnectAsync(node);
    }

    /// <summary>The session's window while it is up (null: none, or hidden).</summary>
    public IntPtr? VisibleWindow => _client is { Visible: true } c && !_closing ? c.Handle : null;

    /// <summary>Right under the selected session's window.</summary>
    public void PlaceBelow(IntPtr above) => _client?.PlaceBelow(above);

    /// <summary>A moment later: the menu it was chosen in has to close and give the keyboard back first.</summary>
    public async void SendCtrlAltDel()
    {
        await Task.Delay(250);
        if (!_closing) _client?.SendCtrlAltDel();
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
        _scaleSends = 0;
        SendSize(force: true);
        _scaleTimer.Stop();
        _scaleTimer.Start();
    }

    private void OnConnected()
    {
        if (_closing) return;
        _connected = true;
        _overlay.Visibility = Visibility.Collapsed;
        UpdateNative();
        if (_selected) _client?.Focus();
    }

    private void OnDisconnected(int reason, string text)
    {
        var wasConnected = _connected;
        _connected = false;
        _loginDone = false;
        _scaleTimer.Stop();
        _snapshot.Source = null;
        UpdateNative();
        if (_closing) return;
        Log.Info($"rdp disconnected {reason}");
        // 1: closed here, 2: by the user on the server, 3: by the server.
        if (wasConnected || reason is 1 or 2 or 3)
            ShowStatus(L.T("Session_Ended"), busy: false, details: reason is 1 or 2 or 3 ? "" : text, canReconnect: true);
        else
            ShowStatus(L.T("Session_Failed"), busy: false, details: text.Length > 0 ? text : L.F("Rdp_Code", reason), canReconnect: true);
    }

    private void ShowStatus(string title, bool busy, string details = "", bool canReconnect = false)
    {
        _overlay.Visibility = Visibility.Visible;
        _ring.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        _title.Text = title;
        _details.Text = details;
        _details.Visibility = details.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _buttons.Children.Clear();
        if (!busy)
        {
            if (canReconnect)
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
    }

    /// <summary>
    /// The tab's size and the screen's scale go to the server (Windows 8.1 / Server 2012 R2 and newer;
    /// older ones keep theirs). A fixed resolution keeps its size, the scale still goes.
    /// </summary>
    private void SendSize(bool force = false)
    {
        if (_client is null || !_connected || !_loginDone) return;
        var (w, h) = _fixedSize ? _sentSize : PhysicalSize();
        if (!force && (w, h) == _sentSize) return;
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
        }
        else
        {
            Log.Info($"rdp size {w}x{h} scale {desktopScale}: not taken yet");
        }
    }

    public void SetSelected(bool selected)
    {
        _selected = selected;
        UpdateNative();
        if (selected && _connected) DispatcherQueue.TryEnqueue(() => _client?.Focus());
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
        // The selected session is on top; the other sessions' windows stay up behind it while a
        // Remote Desktop tab is selected, so switching between them only changes which one is on
        // top: a window shown again is drawn empty for a moment (that blinked).
        (int X, int Y, int W, int H)? bounds = null;
        if (_connected && !_closing && _window.NativeAllowed)
        {
            if (_selected && IsLoaded && XamlRoot is not null && _viewport.ActualWidth > 1 && _viewport.ActualHeight > 1)
            {
                var scale = XamlRoot.RasterizationScale;
                var p = _viewport.TransformToVisual(null).TransformPoint(new Windows.Foundation.Point(0, 0));
                bounds = ((int)Math.Round(p.X * scale), (int)Math.Round(p.Y * scale),
                    (int)Math.Round(_viewport.ActualWidth * scale), (int)Math.Round(_viewport.ActualHeight * scale));
            }
            else if (!_selected && _window.RdpTabSelected)
            {
                bounds = _window.SessionBounds();
            }
        }
        if (bounds is { } b)
        {
            // Every time: the window may have moved (the client converts to screen and skips no-ops).
            _client.SetBounds(b.X, b.Y, b.W, b.H);
            _hideTimer.Stop();
            if (_hiding % 2 == 1) _hiding++; // a hide under way is called off
            _client.Visible = true;
            _shown = true;
            return;
        }
        if (!_shown) return;
        if (_selected && _connected && !_closing)
        {
            // Another tab or a dialog: the picture goes into the tab first, then the window hides.
            if (!_hideTimer.IsRunning && _hiding % 2 == 0)
            {
                _hiding++;
                _ = SnapshotThenHideAsync(_hiding);
            }
            return;
        }
        HideNow();
    }

    /// <summary>Odd while a hide is under way (a snapshot being taken); a show makes it even again.</summary>
    private int _hiding;

    private async Task SnapshotThenHideAsync(int ticket)
    {
        if (_client is not null && ScreenShot.Jpeg(_client.Handle) is { } jpeg) await ShowSnapshotAsync(jpeg);
        if (ticket != _hiding) return; // shown again meanwhile
        _hiding++;
        _hideTimer.Start();
    }

    private void HideNow()
    {
        _hideTimer.Stop();
        if (_hiding % 2 == 1) _hiding++;
        _shown = false;
        if (_client is not null) _client.Visible = false;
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
        _window.Vpn.Release(this);
        _resizeTimer.Stop();
        _hideTimer.Stop();
        _scaleTimer.Stop();
        var client = _client;
        _client = null;
        client?.Dispose();
    }
}
