using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Orkestro.Services;

namespace Orkestro.Host;

/// <summary>
/// Servers whose key the user accepted (kept encrypted in the connections file, as Orkestro Classic
/// keeps them). A new or changed key is asked about in the session's tab; the connection waits.
/// </summary>
public sealed class TrustStore(VaultApi vault, Bridge bridge)
{
    private readonly ConcurrentDictionary<string, TaskCompletionSource<(bool Accept, bool Remember)>> _waiting = new();

    /// <summary>Accepted without "remember": until the app quits.</summary>
    private readonly ConcurrentDictionary<string, string> _once = new();

    private static string Key(string kind, string host, int port) => $"{kind}|{host.ToLowerInvariant()}|{port}";

    private static string KeyOf(JsonObject e) => Key((string?)e["kind"] ?? "", (string?)e["host"] ?? "", (int)((double?)e["port"] ?? 0));

    public JsonObject? Get(string kind, string host, int port)
    {
        var k = Key(kind, host, port);
        return vault.Store.GetTrust().FirstOrDefault(e => KeyOf(e) == k);
    }

    public async Task ForgetAsync(string kind, string host, int port)
    {
        var k = Key(kind, host, port);
        _once.TryRemove(k, out _);
        var all = vault.Store.GetTrust();
        var rest = all.Where(e => KeyOf(e) != k).ToList();
        if (rest.Count != all.Count) await vault.Store.SaveTrustAsync(rest);
    }

    /// <summary>
    /// Is this server key accepted? Asks in the session's tab when it is new or changed. Called on
    /// a background thread (the connection waits for the answer); the questions and the saving run
    /// on the window's thread.
    /// </summary>
    public bool CheckSsh(string sessionId, string host, int port, string keyType, string fingerprint)
    {
        var k = Key("ssh", host, port);
        var saved = RunOnWindow(() => Task.FromResult(Get("ssh", host, port)));
        var savedPrint = (string?)saved?["fingerprint"];
        if (savedPrint == fingerprint || (_once.TryGetValue(k, out var once) && once == fingerprint)) return true;

        var request = new JsonObject
        {
            ["sessionId"] = sessionId,
            ["service"] = "ssh",
            ["state"] = saved is null ? "new" : "changed",
            ["host"] = host,
            ["port"] = port,
            ["fingerprint"] = fingerprint,
            ["keyType"] = keyType,
        };
        if (savedPrint is not null) request["oldFingerprint"] = savedPrint;

        Cancel(sessionId);
        var answer = new TaskCompletionSource<(bool, bool)>(TaskCreationOptions.RunContinuationsAsynchronously);
        _waiting[sessionId] = answer;
        bridge.Emit("trust.ask", new JsonObject { ["sessionId"] = sessionId, ["request"] = request });
        var (accept, remember) = answer.Task.GetAwaiter().GetResult();
        if (!accept) return false;
        if (remember || saved is not null)
        {
            RunOnWindow(async () =>
            {
                var entry = new JsonObject
                {
                    ["kind"] = "ssh",
                    ["host"] = host,
                    ["port"] = port,
                    ["fingerprint"] = fingerprint,
                    ["keyType"] = keyType,
                    ["savedAt"] = DateTime.UtcNow.ToString("o"),
                };
                var rest = vault.Store.GetTrust().Where(e => KeyOf(e) != k).Append(entry).ToList();
                await vault.Store.SaveTrustAsync(rest);
                return true;
            });
        }
        else
        {
            _once[k] = fingerprint;
        }
        return true;
    }

    /// <summary>The user's answer from the tab.</summary>
    public void Answer(string sessionId, bool accept, bool remember)
    {
        if (!_waiting.TryRemove(sessionId, out var answer)) return;
        bridge.Emit("trust.ask", new JsonObject { ["sessionId"] = sessionId, ["request"] = null });
        answer.TrySetResult((accept, remember));
    }

    /// <summary>The tab closed or the connection ended while asking: declined.</summary>
    public void Cancel(string sessionId) => Answer(sessionId, false, false);

    /// <summary>Run on the window's thread and wait for it here (a background thread).</summary>
    private static T RunOnWindow<T>(Func<Task<T>> run)
    {
        var queue = App.Window!.DispatcherQueue;
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        queue.TryEnqueue(async () =>
        {
            try
            {
                done.SetResult(await run());
            }
            catch (Exception e)
            {
                Log.Error("trust", e);
                done.SetException(e);
            }
        });
        return done.Task.GetAwaiter().GetResult();
    }
}
