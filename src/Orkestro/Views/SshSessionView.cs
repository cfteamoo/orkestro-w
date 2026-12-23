using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
using Orkestro.Core;
using Orkestro.Core.Model;
using Orkestro.Sessions;
using Orkestro.Services;
using Windows.ApplicationModel.DataTransfer;

namespace Orkestro.Views;

/// <summary>
/// An SSH tab: SSH.NET connects, xterm.js in WebView2 draws the terminal (Terminal\terminal.html),
/// with the colours and font of Windows Terminal.
/// </summary>
public sealed partial class SshSessionView : Grid, ITabContent
{
    private readonly MainWindow _window;
    private readonly WebView2 _web = new();
    private readonly InfoBar _bar = new() { IsClosable = false, IsOpen = false, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(12) };
    private readonly object _gate = new();
    private MemoryStream _pending = new();
    private bool _flushQueued;
    private SshConnection? _conn;
    private bool _started;
    private bool _pageReady;
    private bool _closing;
    private bool _connecting;
    private readonly string? _startDir;
    private int _cols = 80;
    private int _rows = 24;

    /// <param name="startDir">A folder to go to once signed in (a file tab's "Open in terminal").</param>
    public SshSessionView(MainWindow window, string nodeId, string? startDir = null, TypedSignIn? signIn = null)
    {
        _window = window;
        NodeId = nodeId;
        SignIn = signIn;
        _startDir = startDir;
        _dark = ThemeIsDark();
        PaintBackground();
        // Shown once the terminal is there: until its page is loaded WebView2 can draw a white frame.
        _web.Opacity = 0;
        _web.HorizontalAlignment = HorizontalAlignment.Left;
        _web.VerticalAlignment = VerticalAlignment.Top;
        Children.Add(_web);
        Children.Add(_bar);
        // WebView2 is given the tab's size explicitly every time it changes: left to itself it kept
        // the size it had when it was made (one line high).
        SizeChanged += (_, e) => SizeWeb(e.NewSize.Width, e.NewSize.Height);
        Loaded += (_, _) =>
        {
            SizeWeb(ActualWidth, ActualHeight);
            if (_started)
            {
                FocusTerminal();
                return;
            }
            TryStart();
        };
    }

    private void SizeWeb(double width, double height)
    {
        if (width < 1 || height < 1) return;
        _web.Width = width;
        _web.Height = height;
        if (!_started) TryStart();
    }

    /// <summary>The terminal is made once the tab has its real size, after WinUI's layout pass.</summary>
    private void TryStart()
    {
        if (_started || !IsLoaded || ActualHeight < 1 || ActualWidth < 1) return;
        _started = true;
        Log.Info($"ssh view {(int)ActualWidth}x{(int)ActualHeight}");
        DispatcherQueue.TryEnqueue(async () =>
        {
            try
            {
                await InitAsync();
            }
            catch (Exception e)
            {
                Log.Error("ssh start", e);
                ShowBar(L.T("Session_Failed"), e.Message, InfoBarSeverity.Error, reconnect: false);
            }
        });
    }

    public string? NodeId { get; }

    public TypedSignIn? SignIn { get; }

    private bool ThemeIsDark()
    {
        var node = _window.FindNode(NodeId);
        var theme = node?.Get("termTheme") is { } own && own != "default" ? own : _window.Settings.TerminalTheme;
        return theme switch
        {
            "light" => false,
            "app" => _window.ActualTheme != ElementTheme.Light,
            _ => true,
        };
    }

    private bool _dark;

    /// <summary>The whole tab has the terminal's colour, so no strip of another colour shows at any moment.</summary>
    private void PaintBackground()
    {
        var background = _dark ? Windows.UI.Color.FromArgb(255, 0x0c, 0x0c, 0x0c) : Windows.UI.Color.FromArgb(255, 0xfa, 0xfa, 0xfa);
        Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(background);
        _web.DefaultBackgroundColor = background;
    }

    /// <summary>
    /// The program switched between light and dark (with Windows, or in the settings): a terminal in the program's
    /// colours follows (1.17); it kept those it was opened with.
    /// </summary>
    public void FollowTheme()
    {
        if (_closing || ThemeIsDark() == _dark) return;
        _dark = !_dark;
        PaintBackground();
        if (_pageReady) PostTheme();
    }

    private JsonObject ThemeJson() => _dark ? TerminalThemes.Dark() : TerminalThemes.Light();

    private void PostTheme() => Post(new JsonObject { ["t"] = "theme", ["theme"] = ThemeJson() });

    private async Task InitAsync()
    {
        try
        {
            await _web.EnsureCoreWebView2Async();
        }
        catch (Exception e)
        {
            Log.Error("webview2", e);
            ShowBar(L.T("Ssh_NoWebView"), e.Message, InfoBarSeverity.Error, reconnect: false);
            return;
        }
        var core = _web.CoreWebView2;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        core.Settings.IsZoomControlEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsWebMessageEnabled = true;
        core.SetVirtualHostNameToFolderMapping(
            "orkestro.terminal", Path.Combine(AppContext.BaseDirectory, "Terminal"), CoreWebView2HostResourceAccessKind.Allow);
        core.NewWindowRequested += (_, e) => e.Handled = true;
        core.WebMessageReceived += OnMessage;
        core.Navigate("https://orkestro.terminal/terminal.html");
    }

    private void OnMessage(CoreWebView2 sender, CoreWebView2WebMessageReceivedEventArgs args)
    {
        JsonObject? m;
        try
        {
            m = JsonNode.Parse(args.WebMessageAsJson) as JsonObject;
        }
        catch (JsonException)
        {
            return;
        }
        if (m is null) return;
        switch (Json.Str(m, "t"))
        {
            case "loaded":
                SendInit();
                break;
            case "ready":
                _cols = Json.Int(m, "cols", 80);
                _rows = Json.Int(m, "rows", 24);
                _pageReady = true;
                _web.Opacity = 1;
                Log.Info($"ssh terminal {_cols}x{_rows}");
                if (_dark != _darkSent) PostTheme();
                FocusTerminal();
                Flush();
                _ = ConnectAsync();
                break;
            case "input":
                if (Json.Str(m, "data") is { } data) _conn?.Write(data);
                break;
            case "shown":
                // How much of this connection's output the terminal has taken in.
                if (Json.Int(m, "c", 0) == _connection) _conn?.Output.Shown(Json.Int(m, "n", 0));
                break;
            case "visible":
                _pageVisible = Json.Bool(m, "on", true);
                if (_conn is not null) _conn.Output.Visible = _pageVisible;
                // The window is back from being minimized: WebView2 got WinUI's focus while its page was still hidden.
                if (_pageVisible && HasKeyboard) FocusTerminal();
                break;
            case "resize":
                _cols = Json.Int(m, "cols", _cols);
                _rows = Json.Int(m, "rows", _rows);
                _conn?.Resize(_cols, _rows);
                break;
            case "copy":
                if (Json.Str(m, "text") is { Length: > 0 } text)
                {
                    var package = new DataPackage();
                    package.SetText(text);
                    Clipboard.SetContent(package);
                }
                break;
            case "paste":
                _ = PasteAsync();
                break;
            case "link":
                if (Json.Str(m, "url") is { } url) MainWindow.OpenUrl(url);
                break;
            case "font":
                // Ctrl+= / Ctrl+- / Ctrl+0: the text size of every terminal, kept in the settings.
                var step = Json.Int(m, "step", 0);
                _ = _window.SetTerminalFontAsync(step == 0 ? AppSettings.DefaultSshFontSize : _window.Settings.SshFontSize + step);
                break;
        }
    }

    /// <summary>Is the page drawn (not when the window is minimized)?</summary>
    private bool _pageVisible = true;
    private bool _darkSent;

    private void SendInit()
    {
        var s = _window.Settings;
        _darkSent = _dark;
        Post(new JsonObject
        {
            ["t"] = "init",
            ["fontSize"] = s.SshFontSize,
            ["scrollback"] = s.SshScrollback,
            ["texts"] = new JsonObject
            {
                ["find"] = L.T("Terminal_Find"),
                ["previous"] = L.T("Terminal_FindPrevious"),
                ["next"] = L.T("Terminal_FindNext"),
                ["close"] = L.T("Terminal_FindClose"),
                ["none"] = L.T("Terminal_FindNone"),
                ["count"] = L.T("Terminal_FindCount"),
            },
            ["theme"] = ThemeJson(),
        });
    }

    private async Task PasteAsync()
    {
        try
        {
            var content = Clipboard.GetContent();
            if (!content.Contains(StandardDataFormats.Text)) return;
            var text = await content.GetTextAsync();
            Post(new JsonObject { ["t"] = "paste", ["text"] = text });
        }
        catch (Exception e)
        {
            Log.Error("paste", e);
        }
    }

    /// <summary>Tab menu → Reconnect: the old connection ends, a new one starts in the same terminal.</summary>
    public void Reconnect()
    {
        if (_closing || !_pageReady) return;
        _ = ConnectAsync();
    }

    private async Task ConnectAsync()
    {
        if (_connecting || _closing) return;
        var node = _window.FindNode(NodeId);
        if (node is null) return;
        _connecting = true;
        SetLive(true);
        try
        {
            _bar.IsOpen = false;
            // Its VPN first; without a saved username or password, the server's address is checked
            // before they are asked for (a server that is not there fails at once, nothing typed).
            var vpn = await _window.Vpn.EnsureAsync(node, this, name => WriteLine(L.F("Vpn_Step", name)));
            if (_closing || vpn.Cancelled) return;
            if (vpn.Error is not null)
            {
                ShowBar(L.T("Vpn_Failed"), vpn.Error, InfoBarSeverity.Error, reconnect: true);
                return;
            }
            WriteLine(L.F("Session_ConnectingTo", node.Port == 22 ? node.Host : $"{node.Host}:{node.Port}"));
            var user = node.Username;
            var password = _window.DecryptPassword(node);
            var ask = user.Length == 0 || password is null;
            // "Connect as…": never the saved sign-in; asked for once, then the typed one (Reconnect too).
            if (SignIn is { } typed)
            {
                ask = !typed.IsTyped;
                user = typed.User;
                password = typed.IsTyped ? typed.Password : null;
            }
            // No password, whatever the reason: asked for, never a connection without one (1.6).
            if (ask || password is null)
            {
                var unreachable = await AddressCheck.RunAsync(node.Host, node.Port, vpn.Fresh);
                if (_closing) return;
                if (unreachable is not null)
                {
                    ShowBar(L.T("Session_Failed"), unreachable, InfoBarSeverity.Error, reconnect: true);
                    return;
                }
                var c = await Dialogs.CredentialsAsync(node.Host, withDomain: false, user, "");
                if (_closing) return;
                if (c is null)
                {
                    ShowBar(L.T("Session_Ended"), "", InfoBarSeverity.Informational, reconnect: true);
                    return;
                }
                user = c.Value.User;
                password = c.Value.Password;
                if (SignIn is { } typedNow)
                {
                    typedNow.Set(user, "", password);
                    _window.SignInTyped();
                }
            }
            var conn = new SshConnection();
            conn.Data += data => OnData(conn, data);
            conn.Closed += e => DispatcherQueue.TryEnqueue(() => OnClosed(conn, e));
            conn.Output.Visible = _pageVisible;
            _conn?.Dispose();
            // The end of the old connection's output, before the new one's (each is counted by itself).
            Flush();
            lock (_gate)
            {
                _conn = conn;
                _connection++;
            }
            var checkKeys = TrustCheck.HostKeyCheckOn(node, _window.Settings);
            await conn.ConnectAsync(node.Host, node.Port, user, password, _cols, _rows, info => checkKeys ? AskHostKey(info) : true);
            Log.Info("ssh connected");
            if (_startDir is { Length: > 0 } dir) conn.Write($"cd '{dir.Replace("'", "'\\''", StringComparison.Ordinal)}'\r");
            FocusTerminal();
        }
        catch (Exception e)
        {
            if (_closing) return;
            Log.Info($"ssh failed: {e.GetType().Name}");
            var key = SshConnection.Explain(e);
            ShowBar(L.T("Session_Failed"), key.Length > 0 ? L.T(key) : e.Message, InfoBarSeverity.Error, reconnect: true);
        }
        finally
        {
            _connecting = false;
        }
    }

    /// <summary>Called on SSH.NET's thread: waits for the user's answer on the window's thread.</summary>
    private bool AskHostKey(HostKeyInfo info) => TrustCheck.Ask(DispatcherQueue, () => TrustCheck.HostKeyAsync(_window, info));

    private void OnClosed(SshConnection conn, Exception? e)
    {
        if (_closing || !ReferenceEquals(conn, _conn)) return;
        Log.Info($"ssh closed {(e is null ? "" : e.GetType().Name)}");
        WriteLine(L.T("Session_Ended"));
        var key = e is null ? "" : SshConnection.Explain(e);
        ShowBar(L.T("Session_Ended"), e is null ? "" : key.Length > 0 ? L.T(key) : e.Message, InfoBarSeverity.Informational, reconnect: true);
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

    /// <summary>Only an end or a failure is shown in the bar: the session is no longer live.</summary>
    private void ShowBar(string title, string message, InfoBarSeverity severity, bool reconnect)
    {
        SetLive(false);
        _bar.Title = title;
        _bar.Message = message;
        _bar.Severity = severity;
        if (reconnect)
        {
            var again = new Button { Content = L.T("Session_Reconnect") };
            again.Click += (_, _) => _ = ConnectAsync();
            _bar.ActionButton = again;
        }
        else
        {
            _bar.ActionButton = null;
        }
        _bar.IsOpen = true;
    }

    /// <summary>A grey line in the terminal (connecting, ended).</summary>
    private void WriteLine(string text) => Post(new JsonObject { ["t"] = "text", ["s"] = $"\r\n\u001b[90m{text}\u001b[0m\r\n" });

    // ---- output: gathered on SSH.NET's thread, sent to the page in batches ----

    /// <summary>The number of the tab's connection: its output is counted (see <see cref="SshConnection.Output"/>), not an earlier one's.</summary>
    private int _connection;

    private void OnData(SshConnection conn, byte[] data)
    {
        bool queue;
        lock (_gate)
        {
            if (!ReferenceEquals(conn, _conn)) return;
            _pending.Write(data, 0, data.Length);
            queue = !_flushQueued;
            _flushQueued = true;
        }
        if (queue) DispatcherQueue.TryEnqueue(Flush);
    }

    private void Flush()
    {
        if (_closing) return;
        byte[] bytes;
        lock (_gate)
        {
            _flushQueued = false;
            if (!_pageReady || _pending.Length == 0) return;
            bytes = _pending.ToArray();
            _pending = new MemoryStream();
        }
        Post(new JsonObject { ["t"] = "data", ["b"] = Convert.ToBase64String(bytes), ["c"] = _connection });
    }

    private void Post(JsonObject message)
    {
        try
        {
            _web.CoreWebView2?.PostWebMessageAsJson(Json.WriteCompact(message));
        }
        catch (Exception e)
        {
            Log.Error("post to terminal", e);
        }
    }

    /// <summary>
    /// Shown or hidden as a tab, by transparency only: WebView2 keeps drawing (a hidden one drops its
    /// picture after a while and draws it again when shown: the text flickered). A hidden one takes
    /// no clicks and no keyboard.
    /// </summary>
    public void SetShown(bool shown)
    {
        // A hidden terminal keeps no keyboard (hidden for good, it lost it by itself).
        if (!shown && _web.FocusState != FocusState.Unfocused) _window.FocusSelectedTab();
        Visibility = Visibility.Visible;
        Opacity = shown ? 1 : 0;
        IsHitTestVisible = shown;
        _web.IsTabStop = shown;
        Canvas.SetZIndex(this, shown ? 1 : 0);
    }

    public void SetSelected(bool selected)
    {
        if (selected && _pageReady) DispatcherQueue.TryEnqueue(FocusTerminal);
    }

    /// <summary>The terminal's text size, changed for every terminal (Ctrl+= / Ctrl+- / Ctrl+0, ☰ → View).</summary>
    public void SetFontSize(int size)
    {
        if (_pageReady) Post(new JsonObject { ["t"] = "fontSize", ["size"] = size });
    }

    /// <summary>Ctrl+Shift+F in the terminal: its search opens (with the selected text).</summary>
    public void Find()
    {
        if (_pageReady && !_closing) Post(new JsonObject { ["t"] = "find" });
    }

    /// <summary>Is the keyboard in this terminal?</summary>
    public bool HasKeyboard => _web.FocusState != FocusState.Unfocused;

    /// <summary>
    /// The keyboard goes to the terminal at once: WebView2 itself takes the focus first (otherwise a
    /// click was needed), then the page focuses the terminal.
    /// WebView2 hands the keyboard to its page only at the moment it gets WinUI's focus. Focused before there was a
    /// page (as a new tab was, up to 1.17-beta3), it had WinUI's focus and no keyboard, and focusing it again did
    /// nothing: a click was needed. So not before the page is there; and when WinUI's focus is already on it
    /// without the keyboard (a click while it loads, a minimized window shown again), the focus leaves and comes back.
    /// </summary>
    private void FocusTerminal()
    {
        if (_closing || !_pageReady) return;
        if (HasKeyboard && !KeyboardFocus.InWebPage()) _window.FocusSelectedTab();
        if (!HasKeyboard) _web.Focus(FocusState.Programmatic);
        Post(new JsonObject { ["t"] = "focus" });
    }

    public void UpdateNative()
    {
        // WebView2 is drawn inside the window: nothing to place.
    }

    public void Close()
    {
        _closing = true;
        _window.Vpn.Cancel(this);
        _window.Vpn.Release(this);
        _conn?.Dispose();
        _conn = null;
        try
        {
            _web.Close();
        }
        catch (Exception)
        {
            // already closed
        }
    }
}
