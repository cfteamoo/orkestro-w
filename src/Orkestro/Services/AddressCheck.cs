using Orkestro.Core.Net;

namespace Orkestro.Services;

/// <summary>
/// Before the username and password are asked for: does the server's address answer? A server
/// that is not there fails here, with the error a connection would give, before anything is
/// typed (as Orkestro X does it, version 0.50).
/// </summary>
public static class AddressCheck
{
    /// <summary>Null: the address answers; else what to show. Fresh: its VPN has just come up (one more try if it does not answer yet).</summary>
    public static async Task<string?> RunAsync(string host, int port, bool fresh)
    {
        var reach = await Reachability.CheckAsync(host, port, TimeSpan.FromSeconds(fresh ? 8 : 15));
        if (reach == Reach.NoAnswer && fresh)
        {
            Log.Info("address check: no answer just after the VPN came up, once more");
            reach = await Reachability.CheckAsync(host, port, TimeSpan.FromSeconds(15));
        }
        Log.Info($"address check: {reach}");
        return reach switch
        {
            Reach.Answers => null,
            Reach.NameNotFound => L.F("Tabs_NameNotFound", host),
            Reach.Refused => L.T("Tabs_Refused"),
            _ => L.T("Tabs_Timeout"),
        };
    }
}
