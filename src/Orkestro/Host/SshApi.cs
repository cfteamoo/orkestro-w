using System.Collections.Concurrent;
using System.Net.Sockets;
using Microsoft.UI.Dispatching;
using Orkestro.Core.Model;
using Orkestro.Services;
using Orkestro.Sessions;
using Renci.SshNet.Common;

namespace Orkestro.Host;

/// <summary>SSH sessions (SSH.NET) for the terminals of the page (xterm.js).</summary>
public sealed class SshApi
{
    private readonly VaultApi _vault;
    private readonly Bridge _bridge;
    private readonly DispatcherQueue _queue;
    private readonly ConcurrentDictionary<string, Session> _sessions = new();

    private sealed class Session(string id)
    {
        public string Id { get; } = id;
        public SshConnection Connection { get; } = new();
        public MemoryStream Pending { get; } = new();
        public bool FlushQueued;
        public bool Closing;
    }

    public SshApi(VaultApi vault, Bridge bridge, DispatcherQueue queue)
    {
        _vault = vault;
        _bridge = bridge;
        _queue = queue;
        bridge.Call("ssh.open", a => Open(Bridge.Obj(a, 0)));
        bridge.Send("ssh.input", a =>
        {
            if (_sessions.TryGetValue(Bridge.Str(a, 0), out var s)) s.Connection.Write(Bridge.Str(a, 1));
        });
        bridge.Send("ssh.resize", a =>
        {
            if (_sessions.TryGetValue(Bridge.Str(a, 0), out var s)) s.Connection.Resize(Bridge.Int(a, 1, 80), Bridge.Int(a, 2, 24));
        });
        bridge.Send("ssh.close", a => Close(Bridge.Str(a, 0)));
    }

    public int Count => _sessions.Count;

    private object Open(System.Text.Json.Nodes.JsonObject req)
    {
        var id = (string?)req["sessionId"] ?? "";
        var node = _vault.FindNode((string?)req["nodeId"]);
        if (node is null || node.Kind != NodeKind.Ssh) return new { ok = false, error = "@main.connectionNotFound" };
        var user = (string?)req["username"] is { Length: > 0 } u ? u : node.Username;
        if (user.Length == 0) return new { ok = false, error = "@main.needUser" };
        var password = (string?)req["password"] ?? _vault.DecryptPassword(node) ?? "";
        var cols = (int)((double?)req["cols"] ?? 80);
        var rows = (int)((double?)req["rows"] ?? 24);
        var host = node.Host;
        var port = node.Port;
        var check = node.Get("hostKeyCheck") switch
        {
            "on" => true,
            "off" => false,
            _ => _vault.Settings.SshHostKeyCheck,
        };

        Close(id);
        var s = new Session(id);
        _sessions[id] = s;
        s.Connection.Data += bytes => OnData(s, bytes);
        s.Connection.Closed += e => OnClosed(s, e);
        Log.Info($"ssh {Short(id)} open {host}:{port}");
        Status(id, "connecting");
        _ = Task.Run(async () =>
        {
            try
            {
                await s.Connection.ConnectAsync(host, port, user, password, cols, rows,
                    key => !check || _vault.Trust.CheckSsh(id, key.Host, key.Port, key.KeyType, key.Fingerprint));
                if (s.Closing) return;
                Log.Info($"ssh {Short(id)} ready");
                Status(id, "ready");
            }
            catch (Exception e)
            {
                if (s.Closing) return;
                Log.Info($"ssh {Short(id)} error: {e.GetType().Name}: {e.Message}");
                _sessions.TryRemove(new KeyValuePair<string, Session>(id, s));
                Status(id, "error", Explain(e));
                s.Connection.Dispose();
            }
        });
        return new { ok = true };
    }

    /// <summary>Server output: the bytes as they came (base64; the terminal decodes them), sent in batches.</summary>
    private void OnData(Session s, byte[] bytes)
    {
        lock (s.Pending)
        {
            s.Pending.Write(bytes);
            if (s.FlushQueued) return;
            s.FlushQueued = true;
        }
        _queue.TryEnqueue(() =>
        {
            string data;
            lock (s.Pending)
            {
                data = Convert.ToBase64String(s.Pending.GetBuffer(), 0, (int)s.Pending.Length);
                s.Pending.SetLength(0);
                s.FlushQueued = false;
            }
            if (data.Length > 0) _bridge.Emit("ssh.data", new { sessionId = s.Id, data });
        });
    }

    private void OnClosed(Session s, Exception? e)
    {
        if (s.Closing) return;
        _sessions.TryRemove(new KeyValuePair<string, Session>(s.Id, s));
        Log.Info($"ssh {Short(s.Id)} closed{(e is null ? "" : ": " + e.Message)}");
        Status(s.Id, "closed", e is null ? null : Explain(e));
    }

    public void Close(string id)
    {
        _vault.Trust.Cancel(id);
        if (!_sessions.TryRemove(id, out var s)) return;
        s.Closing = true;
        Log.Info($"ssh {Short(id)} closed here");
        _ = Task.Run(s.Connection.Dispose);
    }

    public void CloseAll()
    {
        foreach (var id in _sessions.Keys.ToList()) Close(id);
    }

    private void Status(string id, string status, string? message = null) =>
        _bridge.Emit("ssh.status", new { sessionId = id, status, message });

    private static string Short(string id) => id.Length > 8 ? id[..8] : id;

    /// <summary>
    /// The error for the tab: a word the page explains in plain language (as Orkestro Classic's
    /// Node.js errors), then the details.
    /// </summary>
    private static string Explain(Exception e)
    {
        var word = e switch
        {
            HostKeyRejectedException => null,
            SshAuthenticationException => "All configured authentication methods failed",
            SshOperationTimeoutException => "ETIMEDOUT",
            SocketException { SocketErrorCode: SocketError.ConnectionRefused } => "ECONNREFUSED",
            SocketException { SocketErrorCode: SocketError.TimedOut } => "ETIMEDOUT",
            SocketException { SocketErrorCode: SocketError.HostNotFound or SocketError.NoData or SocketError.TryAgain } => "ENOTFOUND",
            SocketException { SocketErrorCode: SocketError.HostUnreachable or SocketError.NetworkUnreachable or SocketError.HostDown or SocketError.NetworkDown } => "EHOSTUNREACH",
            SocketException { SocketErrorCode: SocketError.ConnectionReset or SocketError.ConnectionAborted } => "ECONNRESET",
            SshConnectionException => "ECONNRESET",
            _ => "",
        };
        if (word is null) return "@trust.declined";
        return word.Length == 0 ? e.Message : $"{word}: {e.Message}";
    }
}
