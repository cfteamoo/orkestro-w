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
public sealed class VpnController
{
    private readonly MainWindow window;
    private readonly VpnEngine _engine;
    private readonly Dictionary<object, string> _sessions = [];
    private readonly HashSet<string> _used = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>VPNs that came up for a tab closed meanwhile, until another tab (or the panel) takes them over.</summary>
    private readonly HashSet<string> _unclaimed = new(StringComparer.OrdinalIgnoreCase);

    public VpnController(MainWindow window)
    {
        this.window = window;
        _engine = new VpnEngine(new WindowsVpnOps());
        _engine.SwitchedOff += other => _used.Remove(other);
        // At once, not when its tab goes on: the program closed meanwhile disconnects it too.
        _engine.BroughtUp += name => _used.Add(name);
    }

    /// <summary>A VPN came up or went down because of the program.</summary>
    public event Action? Changed;

    public Task<List<VpnInfo>> ListAsync() => Task.Run(WindowsVpn.List);

    /// <summary>The VPN a connection needs (its folder's or its own); null: none.</summary>
    public string? NameFor(Node node) => window.Store.IsOpen ? VpnPlan.Resolve(window.Store.File, node) : null;

    /// <summary>
    /// Bring up the VPN a session's connection needs. <paramref name="step"/> gets the VPN's name
    /// when there is one (for the session's "VPN …" line). Error null: done (or no VPN needed);
    /// else what went wrong, to show (Cancelled: the tab closed or connects again — nothing to show).
    /// Fresh: the VPN has just come up for it.
    /// </summary>
    public async Task<VpnResult> EnsureAsync(Node node, object session, Action<string> step)
    {
        var name = window.Store.IsOpen ? VpnPlan.Resolve(window.Store.File, node) : null;
        if (name is null)
        {
            Log.Info("vpn: none for this connection");
            Release(session);
            return new VpnResult(null, false, false);
        }
        step(name);
        var s = window.Settings;
        var outcome = await _engine.EnsureAsync(name, session, node.Host, new VpnSwitch(s.VpnSwitchOthers, s.VpnAskSwitch, VpnPlan.CompanyVpns(window.Nodes)));
        switch (outcome.Kind)
        {
            case VpnOutcomeKind.Ready:
                if (_sessions.TryGetValue(session, out var before) && !Same(before, name)) Release(session);
                _sessions[session] = name;
                _used.Add(name);
                _unclaimed.Remove(name);
                Log.Info($"vpn held by {_sessions.Values.Count(v => Same(v, name))} tab(s)");
                Changed?.Invoke();
                return new VpnResult(null, outcome.Fresh, false);
            case VpnOutcomeKind.Cancelled:
                if (outcome.Fresh) _unclaimed.Add(name);
                ReleaseUnclaimed(name);
                return new VpnResult(L.T("Vpn_Canceled"), false, true);
            default:
                return new VpnResult(Text(outcome, name), false, false);
        }
    }

    /// <summary>
    /// A VPN that came up for a tab closed before it was taken (1.16): it goes down as after its last tab, unless a
    /// tab holds it or one more waits for it (that one takes it, or comes here in its turn).
    /// </summary>
    private void ReleaseUnclaimed(string name)
    {
        if (!_unclaimed.Contains(name) || _engine.IsWanted(name) || _sessions.Values.Any(v => Same(v, name))) return;
        _unclaimed.Remove(name);
        AfterLast(name);
    }

    /// <summary>
    /// The VPN a connection needs, by the same rules as for a tab, but held by no tab: for mstsc, which the program
    /// doesn't follow (owner, 0.44). It stays up as if turned on in the VPN panel, until the tabs that use it close
    /// (Settings → VPN), the panel turns it off or the program quits. Error null: up, or none needed.
    /// </summary>
    public async Task<VpnResult> EnsureUnheldAsync(Node node, object request, Action<string> step)
    {
        var name = window.Store.IsOpen ? VpnPlan.Resolve(window.Store.File, node) : null;
        if (name is null) return new VpnResult(null, false, false);
        step(name);
        var s = window.Settings;
        var outcome = await _engine.EnsureAsync(name, request, node.Host, new VpnSwitch(s.VpnSwitchOthers, s.VpnAskSwitch, VpnPlan.CompanyVpns(window.Nodes)));
        Changed?.Invoke();
        switch (outcome.Kind)
        {
            case VpnOutcomeKind.Ready:
                _used.Add(name);
                _unclaimed.Remove(name);
                return new VpnResult(null, outcome.Fresh, false);
            case VpnOutcomeKind.Cancelled:
                return new VpnResult(L.T("Vpn_Canceled"), false, true);
            default:
                return new VpnResult(Text(outcome, name), false, false);
        }
    }

    /// <summary>
    /// Bring up a VPN by hand (the VPN panel): the others stay up, no tab holds it. Error null: up
    /// (Cancelled: switched off again meanwhile); else what went wrong, to show.
    /// </summary>
    public async Task<VpnResult> ConnectAsync(string name, object request)
    {
        Log.Info("vpn panel: connecting");
        var outcome = await _engine.EnsureAsync(name, request, null, new VpnSwitch(false, false, new HashSet<string>()));
        Changed?.Invoke();
        if (outcome.Kind == VpnOutcomeKind.Ready) _unclaimed.Remove(name); // the user's now
        return outcome.Kind switch
        {
            VpnOutcomeKind.Ready => new VpnResult(null, outcome.Fresh, false),
            VpnOutcomeKind.Cancelled => new VpnResult(null, false, true),
            _ => new VpnResult(Text(outcome, name), false, false),
        };
    }

    /// <summary>The session's VPN request is not needed any more (its tab closes or connects again).</summary>
    public void Cancel(object session) => _engine.Cancel(session);

    private static string Text(VpnOutcome outcome, string name) => outcome.Kind switch
    {
        VpnOutcomeKind.NotFound => L.F("Vpn_NotFound", name),
        VpnOutcomeKind.Offline => L.F("Vpn_Offline", name),
        VpnOutcomeKind.DialError => L.F("Vpn_Error", outcome.Code.ToString(System.Globalization.CultureInfo.InvariantCulture), WindowsVpn.ErrorText(outcome.Code)),
        VpnOutcomeKind.NotConnected => L.F("Vpn_NotConnected", name),
        _ => outcome.Detail ?? "",
    };

    /// <summary>A session closed: its VPN goes down after its last session (Settings → VPN).</summary>
    public void Release(object session)
    {
        if (!_sessions.Remove(session, out var name)) return;
        var left = _sessions.Values.Count(v => Same(v, name));
        if (left > 0)
        {
            Log.Info($"vpn release: {left} tab(s) still hold it");
            return;
        }
        AfterLast(name);
    }

    /// <summary>No tab holds the VPN any more: down, if Settings → VPN says so.</summary>
    private void AfterLast(string name)
    {
        // The program is closing: Quit disconnects (a disconnect begun here, in the background, ended with the program).
        if (_quitting) return;
        if (!window.Store.IsOpen || !window.Settings.VpnDisconnectAfterLast)
        {
            Log.Info("vpn release: last tab, kept (Settings → VPN)");
            return;
        }
        Log.Info("vpn release: last tab, disconnecting");
        _ = HangUpAndCheckAsync(name);
    }

    /// <summary>
    /// Disconnect, then look again a little later: a VPN that Windows itself brings back (connect
    /// automatically) is seen in the log.
    /// </summary>
    private async Task HangUpAndCheckAsync(string name, TaskCompletionSource? down = null)
    {
        try
        {
            await Task.Run(() => WindowsVpn.HangUp(name));
            // Still on the list until it is down: closing the program meanwhile finishes the job.
            if (!_sessions.Values.Any(v => Same(v, name))) _used.Remove(name);
            Changed?.Invoke();
            down?.TrySetResult();
            await Task.Delay(3000);
            var state = await Task.Run(() => WindowsVpn.State(name));
            Log.Info($"vpn 3 s after the disconnect: {state}");
            Changed?.Invoke();
        }
        catch (Exception e)
        {
            down?.TrySetResult();
            Log.Error("vpn disconnect", e);
        }
    }

    private bool _quitting;

    /// <summary>The program is closing: from now on closed sessions leave their VPNs to <see cref="Quit"/>.</summary>
    public void BeginQuit() => _quitting = true;

    /// <summary>
    /// The program closes: the VPNs sessions went through go down (Settings → VPN), here and now —
    /// the program waits for it.
    /// </summary>
    public void Quit(bool disconnect)
    {
        _quitting = true;
        if (!disconnect)
        {
            Log.Info("vpn quit: kept (Settings → VPN)");
            return;
        }
        Log.Info($"vpn quit: {_used.Count} to disconnect");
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
        _used.Clear();
    }

    /// <summary>Disconnect: done when Windows has taken it down (the look 3 s later goes on in the background).</summary>
    public async Task DisconnectAsync(string name)
    {
        var down = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = HangUpAndCheckAsync(name, down);
        await down.Task;
    }

    /// <summary>Windows' VPN functions for the engine.</summary>
    private sealed class WindowsVpnOps : IVpnOps
    {
        public Task<List<VpnInfo>> ListAsync() => Task.Run(WindowsVpn.List);

        public Task<VpnState> StateAsync(string name) => Task.Run(() => WindowsVpn.State(name));

        public Task<(WindowsVpn.DialResult Result, int Code)> DialAsync(string name) => Task.Run(() => WindowsVpn.Dial(name));

        public Task? OpenSignIn(string name)
        {
            var process = WindowsVpn.OpenDialog(name);
            if (process is null) return null;
            var started = DateTime.UtcNow;
            return process.WaitForExitAsync().ContinueWith(_ =>
            {
                Orkestro.Services.Log.Info($"vpn: Windows sign-in window closed after {(int)(DateTime.UtcNow - started).TotalSeconds} s");
                process.Dispose();
            }, TaskScheduler.Default);
        }

        public Task HangUpAsync(string name) => Task.Run(() => WindowsVpn.HangUp(name));

        public Task<bool> OnlineAsync() => Task.Run(WindowsVpn.Online);

        /// <summary>Until the route to the server goes through the VPN (10 seconds at most: then on anyway).</summary>
        public async Task WaitRouteAsync(string host, string name, CancellationToken cancel)
        {
            var until = DateTime.UtcNow + TimeSpan.FromSeconds(10);
            while (DateTime.UtcNow < until)
            {
                try
                {
                    var addresses = IPAddress.TryParse(host, out var ip) ? new[] { ip } : await Dns.GetHostAddressesAsync(host, cancel);
                    if (addresses.Length > 0 && await Task.Run(() => WindowsVpn.RouteInterface(addresses[0])) is { } via && Same(via, name)) return;
                }
                catch (Exception) when (!cancel.IsCancellationRequested)
                {
                    // the name does not resolve yet (its DNS may come with the VPN)
                }
                await Task.Delay(500, cancel);
            }
            Orkestro.Services.Log.Info("vpn: route not seen in 10 s, going on");
        }

        public async Task<bool> ConfirmSwitchAsync(IReadOnlyList<string> others, string name) =>
            await Dialogs.ConfirmAsync(L.T("Vpn_SwitchTitle"), L.F("Vpn_SwitchText", string.Join(", ", others), name), L.T("Vpn_Switch"));

        public void Log(string line) => Orkestro.Services.Log.Info(line);
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}

/// <summary>What <see cref="VpnController.EnsureAsync"/> found.</summary>
public sealed record VpnResult(string? Error, bool Fresh, bool Cancelled);
