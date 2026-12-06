using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.UI.Dispatching;
using Microsoft.Web.WebView2.Core;
using Orkestro.Services;

namespace Orkestro.Host;

/// <summary>An error for the page: a text, or "@section.key" from the page's dictionary.</summary>
public sealed class HostError(string message) : Exception(message);

/// <summary>A window showing a page (the main window, the settings window).</summary>
public interface IHostWindow
{
    IntPtr Hwnd { get; }

    bool IsMain { get; }

    /// <summary>Windows' Mica background is behind the page.</summary>
    bool Mica { get; }

    /// <summary>Room for Windows' buttons at the right of the page's top row, in its pixels.</summary>
    double CaptionWidth { get; }

    void PageReady();

    void SetRegions(JsonObject regions);

    /// <summary>A dialog of the page is open (or closed).</summary>
    void SetDialogOpen(bool open);

    /// <summary>A box of Windows over the window opens (or closes); they can be nested.</summary>
    void SystemDialog(bool open);

    void SetTabBarColor(string? color);

    void SetTitleText(string title);

    void ToggleMaximize();

    void ToggleFullScreen();

    void RequestClose();
}

/// <summary>A page in a window.</summary>
public sealed record Page(CoreWebView2 Web, IHostWindow Window);

/// <summary>
/// The channel to the pages (web\src\renderer\src\native\host.ts). A page calls the app
/// ({ t: 'call', id, ch, args } → { t: 'reply', id, ok, value | error }), tells it things
/// ({ t: 'send', ch, args }) and listens to its events ({ t: 'event', ev, payload }). Events go to
/// every page (main window, settings window). Everything here runs on the windows' thread.
/// </summary>
public sealed class Bridge
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly Dictionary<string, Func<JsonArray, Task<object?>>> _calls = new();
    private readonly Dictionary<string, Action<JsonArray>> _sends = new();
    private readonly DispatcherQueue _queue;
    private readonly List<Page> _pages = [];

    public Bridge(DispatcherQueue queue) => _queue = queue;

    /// <summary>
    /// The page whose message is being handled. Read it at the start of a handler: after an await
    /// another page may be handled.
    /// </summary>
    public Page? Current { get; private set; }

    public void Attach(CoreWebView2 web, IHostWindow window)
    {
        var page = new Page(web, window);
        _pages.Add(page);
        web.WebMessageReceived += (sender, e) =>
        {
            string json;
            try
            {
                json = e.WebMessageAsJson;
            }
            catch (Exception)
            {
                return;
            }
            _ = HandleAsync(page, json);
        };
    }

    public void Detach(IHostWindow window) => _pages.RemoveAll(p => p.Window == window);

    /// <summary>A call that answers (the page awaits it).</summary>
    public void CallAsync(string channel, Func<JsonArray, Task<object?>> handler) => _calls[channel] = handler;

    /// <summary>A call answered at once.</summary>
    public void Call(string channel, Func<JsonArray, object?> handler) => _calls[channel] = args => Task.FromResult(handler(args));

    /// <summary>A message without an answer.</summary>
    public void Send(string channel, Action<JsonArray> handler) => _sends[channel] = handler;

    /// <summary>An event for every page; from any thread.</summary>
    public void Emit(string ev, object? payload) => EmitWhere(ev, payload, _ => true);

    /// <summary>An event for the pages of one window.</summary>
    public void EmitTo(IHostWindow window, string ev, object? payload) => EmitWhere(ev, payload, p => p.Window == window);

    /// <summary>An event for every page but one (the one that made the change).</summary>
    public void EmitExcept(Page? except, string ev, object? payload) => EmitWhere(ev, payload, p => p != except);

    private void EmitWhere(string ev, object? payload, Func<Page, bool> which)
    {
        if (!_queue.HasThreadAccess)
        {
            _queue.TryEnqueue(() => EmitWhere(ev, payload, which));
            return;
        }
        var message = new JsonObject { ["t"] = "event", ["ev"] = ev, ["payload"] = ToNode(payload) }.ToJsonString();
        foreach (var page in _pages.Where(which).ToList()) Post(page, message);
    }

    public static JsonNode? ToNode(object? value) => value switch
    {
        null => null,
        JsonNode n => n.DeepClone(),
        _ => JsonSerializer.SerializeToNode(value, value.GetType(), JsonOptions),
    };

    private static void Post(Page page, string message)
    {
        try
        {
            page.Web.PostWebMessageAsJson(message);
        }
        catch (Exception e)
        {
            Log.Error("post to page", e);
        }
    }

    private async Task HandleAsync(Page page, string json)
    {
        JsonObject? m;
        try
        {
            m = JsonNode.Parse(json) as JsonObject;
        }
        catch (Exception)
        {
            return;
        }
        if (m is null) return;
        var t = (string?)m["t"];
        var ch = (string?)m["ch"] ?? "";
        var args = m["args"] as JsonArray ?? new JsonArray();

        if (t == "send")
        {
            if (!_sends.TryGetValue(ch, out var send))
            {
                Log.Info($"page: unknown message {ch}");
                return;
            }
            try
            {
                Current = page;
                send(args);
            }
            catch (Exception e)
            {
                Log.Error($"page message {ch}", e);
            }
            return;
        }

        if (t != "call" || m["id"] is not JsonValue idValue) return;
        var id = idValue.GetValue<double>();
        var reply = new JsonObject { ["t"] = "reply", ["id"] = id };
        if (!_calls.TryGetValue(ch, out var call))
        {
            reply["ok"] = false;
            reply["error"] = $"unknown call {ch}";
            Post(page, reply.ToJsonString());
            return;
        }
        try
        {
            Current = page;
            var value = await call(args);
            reply["ok"] = true;
            reply["value"] = ToNode(value);
        }
        catch (HostError e)
        {
            reply["ok"] = false;
            reply["error"] = e.Message;
        }
        catch (Exception e)
        {
            Log.Error($"page call {ch}", e);
            reply["ok"] = false;
            reply["error"] = e.Message;
        }
        Post(page, reply.ToJsonString());
    }

    // ---- reading arguments ----

    public static string Str(JsonArray a, int i) => a.Count > i && a[i] is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";

    public static string? StrOrNull(JsonArray a, int i) => a.Count > i && a[i] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    public static bool Bool(JsonArray a, int i) => a.Count > i && a[i] is JsonValue v && v.TryGetValue<bool>(out var b) && b;

    public static int Int(JsonArray a, int i, int fallback = 0) =>
        a.Count > i && a[i] is JsonValue v && v.TryGetValue<double>(out var d) ? (int)Math.Round(d) : fallback;

    public static JsonObject Obj(JsonArray a, int i) => a.Count > i && a[i] is JsonObject o ? o : new JsonObject();

    /// <summary>A text for "@section.key|arg": the '|' inside a value would split it.</summary>
    public static string Arg(string? value) => (value ?? "").Replace('|', '/').Replace('\n', ' ');
}
