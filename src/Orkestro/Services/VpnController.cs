using System.Net;
using Orkestro.Core.Model;
using Orkestro.Core.Vpn;
using Orkestro.Views;

namespace Orkestro.Services;

/// <summary>
/// The VPNs sessions need (as Orkestro Classic does it): before a session connects, its VPN
/// (the folder's, or the connection's own) comes up and the program waits until the route to the
/// server goes through it; another company's VPN is disconnected first (Settings → VPN). A VPN
/// sessions went through — also one connected by hand — is disconnected after its last session
/// and when the program closes, if the settings say so.
/// </summary>
public sealed class VpnController(MainWindow window)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<object, string> _sessions = [];
    private readonly HashSet<string> _used = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A VPN came up or went down because of the program.</summary>
    public event Action? Changed;

    public Task<List<VpnInfo>> ListAsync() => Task.Run(WindowsVpn.List);

    /// <summary>
    /// Bring up the VPN a session's connection needs. <paramref name="step"/> gets the VPN's name
    /// when there is one (for the session's "VPN …" line). Null: done (or no VPN needed); else what
    /// went wrong, to show.
    /// </summary>
    public async Task<string?> EnsureAsync(Node node, object session, Action<string> step)
    {
        var name = window.Store.IsOpen ? VpnPlan.Resolve(window.Store.File, node) : null;
        if (name is null)
        {
            Release(session);
            return null;
        }
        step(name);
        await _gate.WaitAsync();
        try
        {
            Log.Info("vpn ensure");
            var list = await ListAsync();
            var me = list.FirstOrDefault(v => Same(v.Name, name));
            if (me is null) return L.F("Vpn_NotFound", name);
            if (me.State != VpnState.Connected)
            {
                await SwitchOthersAsync(list, name);
                var error = me.State == VpnState.Connecting ? await WaitUpAsync(name, TimeSpan.FromSeconds(60)) : await DialAsync(name);
                if (error is not null) return error;
            }
            await WaitRouteAsync(node.Host, name);
            if (_sessions.TryGetValue(session, out var before) && !Same(before, name)) Release(session);
            _sessions[session] = name;
            _used.Add(name);
            Changed?.Invoke();
            return null;
        }
        catch (Exception e)
        {
            Log.Error("vpn", e);
            return e.Message;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>A session closed: its VPN goes down after its last session (Settings → VPN).</summary>
    public void Release(object session)
    {
        if (!_sessions.Remove(session, out var name)) return;
        if (_sessions.Values.Any(v => Same(v, name))) return;
        if (!window.Store.IsOpen || !window.Settings.VpnDisconnectAfterLast) return;
        _used.Remove(name);
        _ = Task.Run(() => WindowsVpn.HangUp(name)).ContinueWith(_ => window.DispatcherQueue.TryEnqueue(() => Changed?.Invoke()));
    }

    /// <summary>The program closes: the VPNs sessions went through go down (Settings → VPN).</summary>
    public void Quit(bool disconnect)
    {
        if (!disconnect) return;
        foreach (var name in _used.ToList())
        {
            try
            {
                WindowsVpn.HangUp(name);
            }
            catch (Exception e)
            {
                Log.Error("vpn quit", e);
            }
        }
    }

    public async Task DisconnectAsync(string name)
    {
        _used.Remove(name);
        await Task.Run(() => WindowsVpn.HangUp(name));
        Changed?.Invoke();
    }

    private async Task SwitchOthersAsync(List<VpnInfo> list, string name)
    {
        if (!window.Settings.VpnSwitchOthers) return;
        var company = VpnPlan.CompanyVpns(window.Nodes);
        var others = list.Where(v => v.State != VpnState.Disconnected && !Same(v.Name, name) && company.Contains(v.Name)).Select(v => v.Name).ToList();
        if (others.Count == 0) return;
        if (window.Settings.VpnAskSwitch &&
            !await Dialogs.ConfirmAsync(L.T("Vpn_SwitchTitle"), L.F("Vpn_SwitchText", string.Join(", ", others), name), L.T("Vpn_Switch")))
        {
            return;
        }
        foreach (var other in others)
        {
            _used.Remove(other);
            await Task.Run(() => WindowsVpn.HangUp(other));
        }
    }

    private async Task<string?> DialAsync(string name)
    {
        Log.Info("vpn dial");
        var (result, code) = await Task.Run(() => WindowsVpn.Dial(name));
        switch (result)
        {
            case WindowsVpn.DialResult.Ok:
                return null;
            case WindowsVpn.DialResult.NoPassword:
                // No sign-in saved: Windows' own dialog asks for it and connects.
                Log.Info("vpn: no saved sign-in, Windows dialog");
                WindowsVpn.OpenDialog(name);
                return await WaitUpAsync(name, TimeSpan.FromMinutes(2));
            default:
                Log.Info($"vpn dial error {code}");
                var text = WindowsVpn.ErrorText(code);
                return L.F("Vpn_Error", code.ToString(System.Globalization.CultureInfo.InvariantCulture), text);
        }
    }

    private static async Task<string?> WaitUpAsync(string name, TimeSpan limit)
    {
        var until = DateTime.UtcNow + limit;
        while (DateTime.UtcNow < until)
        {
            if (await Task.Run(() => WindowsVpn.State(name)) == VpnState.Connected) return null;
            await Task.Delay(1000);
        }
        return L.F("Vpn_NotConnected", name);
    }

    /// <summary>Until the route to the server goes through the VPN (10 seconds at most: then on anyway).</summary>
    private static async Task WaitRouteAsync(string host, string name)
    {
        var until = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (DateTime.UtcNow < until)
        {
            try
            {
                var addresses = IPAddress.TryParse(host, out var ip) ? new[] { ip } : await Dns.GetHostAddressesAsync(host);
                if (addresses.Length > 0 && await Task.Run(() => WindowsVpn.RouteInterface(addresses[0])) is { } via && Same(via, name)) return;
            }
            catch (Exception)
            {
                // the name does not resolve yet (its DNS may come with the VPN)
            }
            await Task.Delay(500);
        }
        Log.Info("vpn: route not seen in 10 s, going on");
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
