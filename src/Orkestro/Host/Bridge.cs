using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.UI.Dispatching;
using Microsoft.Web.WebView2.Core;
using Orkestro.Services;

namespace Orkestro.Host;

/// <summary>An error for the page: a text, or "@section.key" from the page's dictionary.</summary>
public sealed class HostError(string message) : Exception(message);

/// <summary>
/// The channel to the page (web\src\renderer\src\native\host.ts). The page calls the app
/// ({ t: 'call', id, ch, args } → { t: 'reply', id, ok, value | error }), tells it things
/// ({ t: 'send', ch, args }) and listens to its events ({ t: 'event', ev, payload }).
/// Everything here runs on the window's thread.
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
    private CoreWebView2? _web;

    public Bridge(DispatcherQueue queue) => _queue = queue;

    public void Attach(CoreWebView2 web)
    {
        _web = web;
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
            _ = HandleAsync(json);
        };
    }

    /// <summary>A call that answers (the page awaits it).</summary>
    public void CallAsync(string channel, Func<JsonArray, Task<object?>> handler) => _calls[channel] = handler;

    /// <summary>A call answered at once.</summary>
    public void Call(string channel, Func<JsonArray, object?> handler) => _calls[channel] = args => Task.FromResult(handler(args));

    /// <summary>A message without an answer.</summary>
    public void Send(string channel, Action<JsonArray> handler) => _sends[channel] = handler;

    /// <summary>An event for the page; from any thread.</summary>
    public void Emit(string ev, object? payload)
    {
        if (!_queue.HasThreadAccess)
        {
            _queue.TryEnqueue(() => Emit(ev, payload));
            return;
        }
        Post(new JsonObject { ["t"] = "event", ["ev"] = ev, ["payload"] = ToNode(payload) });
    }

    public static JsonNode? ToNode(object? value) => value switch
    {
        null => null,
        JsonNode n => n.DeepClone(),
        _ => JsonSerializer.SerializeToNode(value, value.GetType(), JsonOptions),
    };

    private void Post(JsonObject message)
    {
        try
        {
            _web?.PostWebMessageAsJson(message.ToJsonString());
        }
        catch (Exception e)
        {
            Log.Error("post to page", e);
        }
    }

    private async Task HandleAsync(string json)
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
            Post(reply);
            return;
        }
        try
        {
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
        Post(reply);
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
