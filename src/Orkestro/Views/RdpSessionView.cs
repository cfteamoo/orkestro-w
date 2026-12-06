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
/// area; it hides whenever something must show over it (a dialog, another tab).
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
    private RdpClient? _client;
    private bool _started;
    private bool _selected = true;
    private bool _connected;
    private bool _closing;
    private bool _fixedSize;
    private (int X, int Y, int W, int H) _bounds;
    private (int W, int H) _sentSize;

    public RdpSessionView(MainWindow window, string nodeId)
    {
        _window = window;
        NodeId = nodeId;
        _overlay.Children.Add(_ring);
        _overlay.Children.Add(_title);
        _overlay.Children.Add(_details);
        _overlay.Children.Add(_buttons);
        _viewport.Child = _overlay;
        Children.Add(_viewport);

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
            if (_connected && !_fixedSize)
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
        Connect(node);
    }

    private (string User, string Domain, string Password)? _credentials;

    private void Connect(Node node)
    {
        ShowStatus(L.F("Session_ConnectingTo", node.Host), busy: true);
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
                _fixedSize));
        }
        catch (Exception e)
        {
            Log.Error("rdp connect", e);
            ShowStatus(L.T("Session_Failed"), busy: false, details: e.Message, canReconnect: true);
        }
    }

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
        _sentSize = (0, 0);
        SendSize();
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
                    if (_window.FindNode(NodeId) is { } node) Connect(node);
                };
                _buttons.Children.Add(again);
            }
            var close = new Button { Content = L.T("Session_Close") };
            close.Click += (_, _) => _window.CloseTab(this);
            _buttons.Children.Add(close);
        }
    }

    /// <summary>A new tab size goes to the server (Windows 8.1 / Server 2012 R2 and newer; older ones keep their size).</summary>
    private void SendSize()
    {
        if (_client is null || !_connected || _fixedSize) return;
        var (w, h) = PhysicalSize();
        if ((w, h) == _sentSize) return;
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
        var show = _connected && _selected && !_closing && _window.NativeAllowed && IsLoaded && XamlRoot is not null
                   && _viewport.ActualWidth > 1 && _viewport.ActualHeight > 1;
        if (show)
        {
            var scale = XamlRoot!.RasterizationScale;
            var p = _viewport.TransformToVisual(null).TransformPoint(new Windows.Foundation.Point(0, 0));
            var b = ((int)Math.Round(p.X * scale), (int)Math.Round(p.Y * scale),
                (int)Math.Round(_viewport.ActualWidth * scale), (int)Math.Round(_viewport.ActualHeight * scale));
            if (b != _bounds || !_client.Visible)
            {
                _bounds = b;
                _client.SetBounds(b.Item1, b.Item2, b.Item3, b.Item4);
            }
        }
        _client.Visible = show;
    }

    public void Close()
    {
        _closing = true;
        _resizeTimer.Stop();
        var client = _client;
        _client = null;
        client?.Dispose();
    }
}
