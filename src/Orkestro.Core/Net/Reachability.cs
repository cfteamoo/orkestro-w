using System.Net;
using System.Net.Sockets;

namespace Orkestro.Core.Net;

public enum Reach
{
    Answers,
    NameNotFound,
    Refused,
    NoAnswer,
}

/// <summary>
/// Does anything answer at a server's address and port? Asked before the user is asked for a
/// username and password: there is no point in typing them for a server that is not there.
/// The answers are those a connection would give (as in Orkestro X, version 0.50).
/// </summary>
public static class Reachability
{
    public static async Task<Reach> CheckAsync(string host, int port, TimeSpan timeout, CancellationToken cancel = default)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(timeout);
        IPAddress[] addresses;
        try
        {
            addresses = IPAddress.TryParse(host, out var ip) ? [ip] : await Dns.GetHostAddressesAsync(host, limit.Token);
        }
        catch (SocketException)
        {
            return Reach.NameNotFound;
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            return Reach.NoAnswer;
        }
        if (addresses.Length == 0) return Reach.NameNotFound;
        var refused = false;
        foreach (var address in addresses)
        {
            try
            {
                using var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
                await socket.ConnectAsync(new IPEndPoint(address, port), limit.Token);
                return Reach.Answers;
            }
            catch (SocketException e) when (e.SocketErrorCode == SocketError.ConnectionRefused)
            {
                refused = true;
            }
            catch (SocketException)
            {
                // unreachable from here: the next address
            }
            catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
            {
                break; // the time is up
            }
        }
        cancel.ThrowIfCancellationRequested();
        return refused ? Reach.Refused : Reach.NoAnswer;
    }
}
