using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;
using Orkestro.Core.Net;
using Orkestro.Services;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace Orkestro.Sessions;

/// <summary>A server's key, as OpenSSH shows it: SHA256:base64 without padding.</summary>
public sealed record HostKeyInfo(string Host, int Port, string KeyType, string Fingerprint);

/// <summary>The server's key was not accepted.</summary>
public sealed class HostKeyRejectedException() : Exception("host key rejected");

/// <summary>The tab closed (or connects again) before the connection was there.</summary>
public sealed class ConnectionClosedException() : Exception("closed while connecting");

/// <summary>
/// One SSH shell (SSH.NET): what comes from the server goes to <see cref="Data"/> on a
/// background thread; keys typed in the terminal go to <see cref="Write"/>. Whoever takes the data tells
/// <see cref="Output"/> how much of it is shown: no more is received while too much isn't.
/// </summary>
public sealed class SshConnection : IDisposable
{
    private SshClient? _client;
    private ShellStream? _stream;
    private readonly object _lock = new();
    private volatile bool _disposed;
    private int _closed;

    /// <summary>What goes to the server, in its order, away from the window (see <see cref="Write"/>).</summary>
    private readonly Channel<Action<ShellStream>> _toServer =
        Channel.CreateUnbounded<Action<ShellStream>>(new UnboundedChannelOptions { SingleReader = true });

    public OutputLimit Output { get; } = new();

    public event Action<byte[]>? Data;

    /// <summary>The session ended: null when the server closed it normally.</summary>
    public event Action<Exception?>? Closed;

    /// <param name="checkHostKey">Called on a background thread; may wait for the user.</param>
    public async Task ConnectAsync(string host, int port, string user, string password, int cols, int rows, Func<HostKeyInfo, bool> checkHostKey)
    {
        var rejected = false;
        await Task.Run(() =>
        {
            var keyboard = new KeyboardInteractiveAuthenticationMethod(user);
            keyboard.AuthenticationPrompt += (_, e) =>
            {
                foreach (var p in e.Prompts) p.Response = password;
            };
            var info = new ConnectionInfo(host, port, user, new PasswordAuthenticationMethod(user, password), keyboard)
            {
                Timeout = TimeSpan.FromSeconds(30),
            };
            var client = new SshClient(info) { KeepAliveInterval = TimeSpan.FromSeconds(5) };
            client.HostKeyReceived += (_, e) =>
            {
                var fingerprint = "SHA256:" + Convert.ToBase64String(SHA256.HashData(e.HostKey)).TrimEnd('=');
                e.CanTrust = checkHostKey(new HostKeyInfo(host, port, e.HostKeyName, fingerprint));
                rejected = !e.CanTrust;
            };
            client.ErrorOccurred += (_, e) => OnClosed(e.Exception);
            try
            {
                client.Connect();
            }
            catch (Exception) when (rejected)
            {
                client.Dispose();
                throw new HostKeyRejectedException();
            }
            catch (Exception)
            {
                client.Dispose();
                throw;
            }
            ShellStream stream;
            try
            {
                stream = client.CreateShellStream("xterm-256color", (uint)cols, (uint)rows, 0, 0, 65536);
            }
            catch (Exception)
            {
                client.Dispose();
                throw;
            }
            // The tab may have been closed meanwhile (1.16): the connection came up after its end and stayed until
            // the program closed.
            lock (_lock)
            {
                if (!_disposed)
                {
                    // SSH.NET raises this on the thread that receives everything of this connection, after the bytes are
                    // in the stream: while it waits here, nothing more is read from the network.
                    stream.DataReceived += (_, e) => Output.Arrived(e.Data.Length);
                    _client = client;
                    _stream = stream;
                    return;
                }
            }
            End(client, stream);
            throw new ConnectionClosedException();
        });
        _ = Task.Run(ReadLoopAsync);
        _ = Task.Run(WriteLoopAsync);
    }

    private async Task ReadLoopAsync()
    {
        var buffer = new byte[65536];
        try
        {
            while (!_disposed && _stream is { } stream)
            {
                var n = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length));
                if (n <= 0 || _disposed) break;
                Data?.Invoke(buffer.AsSpan(0, n).ToArray());
            }
            OnClosed(null);
        }
        catch (Exception e)
        {
            OnClosed(_disposed ? null : e);
        }
    }

    /// <summary>
    /// Keys and pasted text, sent away from the window (1.17): a long paste waits for the server, the server for its
    /// output to be taken, and that for the window to show it.
    /// </summary>
    public void Write(string text)
    {
        if (_disposed || _stream is null) return;
        _toServer.Writer.TryWrite(stream =>
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush();
        });
    }

    public void Resize(int cols, int rows)
    {
        if (_disposed || _stream is null) return;
        _toServer.Writer.TryWrite(stream =>
        {
            try
            {
                stream.ChangeWindowSize((uint)cols, (uint)rows, 0, 0);
            }
            catch (Exception)
            {
                // the session is ending
            }
        });
    }

    private async Task WriteLoopAsync()
    {
        try
        {
            await foreach (var send in _toServer.Reader.ReadAllAsync())
            {
                if (_disposed || _stream is not { } stream) break;
                send(stream);
            }
        }
        catch (Exception e)
        {
            OnClosed(_disposed ? null : e);
        }
    }

    private void OnClosed(Exception? e)
    {
        if (Interlocked.Exchange(ref _closed, 1) == 0) Closed?.Invoke(e);
    }

    /// <summary>
    /// Ends at once for the tab; the goodbye to the server goes on away from the window (1.16): it waits for the
    /// server's answer, up to a second, and the window stood still meanwhile.
    /// </summary>
    public void Dispose()
    {
        SshClient? client;
        ShellStream? stream;
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            (client, stream) = (_client, _stream);
        }
        _toServer.Writer.TryComplete();
        // Before the goodbye: SSH.NET waits for its receiving thread to end.
        Output.Release();
        if (client is not null) Afterwork.Run("ssh close", () => End(client, stream));
    }

    private static void End(SshClient client, ShellStream? stream)
    {
        try
        {
            stream?.Dispose();
        }
        catch (Exception)
        {
            // closing anyway
        }
        try
        {
            client.Disconnect();
        }
        catch (Exception)
        {
            // closing anyway
        }
        client.Dispose();
    }

    /// <summary>The interface string key for a failed connection.</summary>
    public static string Explain(Exception e) => e switch
    {
        HostKeyRejectedException => "Ssh_HostKeyRejected",
        SshAuthenticationException => "Ssh_AuthFailed",
        SshOperationTimeoutException => "Tabs_Timeout",
        SocketException { SocketErrorCode: SocketError.ConnectionRefused } => "Tabs_Refused",
        SocketException { SocketErrorCode: SocketError.TimedOut } => "Tabs_Timeout",
        SocketException { SocketErrorCode: SocketError.HostNotFound or SocketError.NoData or SocketError.HostUnreachable or SocketError.NetworkUnreachable } => "Tabs_Unreachable",
        SocketException { SocketErrorCode: SocketError.ConnectionReset } => "Tabs_Reset",
        SshConnectionException => "Tabs_Reset",
        _ => "",
    };
}
