namespace Orkestro.Core.Vpn;

/// <summary>What the engine needs from Windows (and what the tests replace).</summary>
public interface IVpnOps
{
    Task<List<VpnInfo>> ListAsync();

    Task<VpnState> StateAsync(string name);

    /// <summary>Connect with the sign-in Windows keeps; returns when it is up or has failed.</summary>
    Task<(WindowsVpn.DialResult Result, int Code)> DialAsync(string name);

    /// <summary>Windows' own sign-in window for the VPN; the task ends when the window is closed. Null: it did not open.</summary>
    Task? OpenSignIn(string name);

    Task HangUpAsync(string name);

    /// <summary>Does the computer have a network at all (a way out: a default route)?</summary>
    Task<bool> OnlineAsync();

    /// <summary>Until the route to the server goes through the VPN (a short time at most), or the request is cancelled.</summary>
    Task WaitRouteAsync(string host, string name, CancellationToken cancel);

    /// <summary>Ask before taking the other companies' VPNs down for this one.</summary>
    Task<bool> ConfirmSwitchAsync(IReadOnlyList<string> others, string name);

    void Log(string line);
}

public enum VpnOutcomeKind
{
    /// <summary>The VPN is up (Fresh: it was brought up for this request).</summary>
    Ready,
    NotFound,
    /// <summary>No network: the VPN was not started.</summary>
    Offline,
    /// <summary>The request was cancelled: its tab closed or connects again (Fresh: the VPN had just come up for it, and nobody holds it).</summary>
    Cancelled,
    /// <summary>Windows refused to connect it (Code: Windows' error).</summary>
    DialError,
    /// <summary>It did not come up: Windows gave the dialling up, the sign-in window was closed, or the time ran out.</summary>
    NotConnected,
    /// <summary>Something unexpected (Detail).</summary>
    Error,
}

public sealed record VpnOutcome(VpnOutcomeKind Kind, int Code = 0, string? Detail = null, bool Fresh = false)
{
    public static readonly VpnOutcome Ready = new(VpnOutcomeKind.Ready);
    public static readonly VpnOutcome Cancelled = new(VpnOutcomeKind.Cancelled);
}

/// <summary>Settings → VPN: take another company's VPN down first, asking or not.</summary>
public sealed record VpnSwitch(bool Enabled, bool Ask, IReadOnlySet<string> CompanyVpns);

/// <summary>
/// Brings up the VPN a session needs, one request after another (two dials at once would fight
/// over the same VPN). What a request finds when its turn comes:
/// - its session was cancelled meanwhile (the tab was closed, "Reconnect" pressed): it does
///   nothing — it used to dial all the same;
/// - the VPN failed to come up while it was waiting: it gets that answer — several tabs of one
///   VPN used to dial it one after another;
/// - no network: the VPN is not started, and that is said at once;
/// - otherwise it dials, and stops at once when its session is cancelled, when Windows gives the
///   dialling up, or when Windows' sign-in window is closed without connecting.
/// As in Orkestro X (VpnEngine, version 0.51).
/// </summary>
public sealed class VpnEngine(IVpnOps ops)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _lock = new();
    private readonly Dictionary<object, (CancellationTokenSource Cancel, string Name)> _requests = [];
    private readonly Dictionary<string, (long At, VpnOutcome Outcome)> _failed = new(StringComparer.OrdinalIgnoreCase);
    private long _clock;

    /// <summary>How long a VPN that is already "connecting" (started elsewhere) is waited for.</summary>
    public TimeSpan ConnectingLimit { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>How long Windows' sign-in window is waited for.</summary>
    public TimeSpan SignInLimit { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>After the sign-in window closed: how long a connection it may have started is looked for.</summary>
    public TimeSpan SignInGrace { get; set; } = TimeSpan.FromSeconds(2);

    public TimeSpan Poll { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>A VPN of another company was taken down for this one.</summary>
    public event Action<string>? SwitchedOff;

    /// <summary>A VPN came up for a session's request (not one brought up by hand).</summary>
    public event Action<string>? BroughtUp;

    /// <summary>Is there a request for this VPN, waiting or under way?</summary>
    public bool IsWanted(string name)
    {
        lock (_lock) return _requests.Values.Any(r => Same(r.Name, name));
    }

    /// <summary>The session's request (waiting or dialling) is not needed any more: its tab closed or connects again.</summary>
    public void Cancel(object session)
    {
        lock (_lock)
        {
            if (_requests.Remove(session, out var request)) request.Cancel.Cancel();
        }
    }

    /// <param name="host">The server the session goes to (its route through the VPN is waited for); null for a VPN brought up by hand.</param>
    public async Task<VpnOutcome> EnsureAsync(string name, object session, string? host, VpnSwitch switching)
    {
        var cts = new CancellationTokenSource();
        long asked;
        lock (_lock)
        {
            asked = ++_clock;
            // A new request of the same session (Reconnect) replaces its earlier one.
            if (_requests.Remove(session, out var earlier)) earlier.Cancel.Cancel();
            _requests[session] = (cts, name);
        }
        var token = cts.Token;
        try
        {
            await _gate.WaitAsync(token);
        }
        catch (OperationCanceledException)
        {
            Done(session, cts);
            ops.Log("vpn: request cancelled while waiting");
            return VpnOutcome.Cancelled;
        }
        try
        {
            if (token.IsCancellationRequested)
            {
                ops.Log("vpn: request cancelled while waiting");
                return VpnOutcome.Cancelled;
            }
            lock (_lock)
            {
                if (_failed.TryGetValue(name, out var f) && f.At > asked)
                {
                    ops.Log("vpn: it failed while this tab waited, same answer");
                    return f.Outcome;
                }
            }
            ops.Log("vpn ensure");
            var list = await ops.ListAsync();
            var me = list.FirstOrDefault(v => Same(v.Name, name));
            if (me is null) return new VpnOutcome(VpnOutcomeKind.NotFound);
            var fresh = false;
            if (me.State != VpnState.Connected)
            {
                // No network: nothing to dial through. Said at once, the VPN is left alone.
                if (!await ops.OnlineAsync())
                {
                    ops.Log("vpn not started: no network");
                    return Fail(name, new VpnOutcome(VpnOutcomeKind.Offline));
                }
                await SwitchOthersAsync(list, name, switching);
                if (token.IsCancellationRequested) return VpnOutcome.Cancelled;
                var outcome = me.State == VpnState.Connecting
                    ? await WaitUpAsync(name, ConnectingLimit, null, token)
                    : await DialAsync(name, token);
                if (outcome.Kind == VpnOutcomeKind.Cancelled) return outcome;
                if (outcome.Kind != VpnOutcomeKind.Ready) return Fail(name, outcome);
                lock (_lock) _failed.Remove(name);
                fresh = true;
                if (host is not null) BroughtUp?.Invoke(name);
            }
            if (host is not null)
            {
                try
                {
                    await ops.WaitRouteAsync(host, name, token);
                }
                catch (Exception) when (token.IsCancellationRequested)
                {
                    // answered below
                }
            }
            // Its tab closed (or connects again) while the route was waited for (1.16): answered "up", the VPN was
            // then held by a tab that was gone, and never taken down after the last one.
            if (token.IsCancellationRequested)
            {
                ops.Log("vpn: request cancelled, the vpn is up");
                return VpnOutcome.Cancelled with { Fresh = fresh };
            }
            return fresh ? VpnOutcome.Ready with { Fresh = true } : VpnOutcome.Ready;
        }
        catch (Exception e)
        {
            ops.Log($"vpn: {e.GetType().Name}: {e.Message}");
            return new VpnOutcome(VpnOutcomeKind.Error, Detail: e.Message);
        }
        finally
        {
            _gate.Release();
            Done(session, cts);
        }
    }

    private void Done(object session, CancellationTokenSource cts)
    {
        lock (_lock)
        {
            if (_requests.TryGetValue(session, out var now) && ReferenceEquals(now.Cancel, cts)) _requests.Remove(session);
        }
        cts.Dispose();
    }

    /// <summary>The VPN did not come up: remembered for the requests that were waiting for it.</summary>
    private VpnOutcome Fail(string name, VpnOutcome outcome)
    {
        lock (_lock) _failed[name] = (++_clock, outcome);
        return outcome;
    }

    private async Task SwitchOthersAsync(List<VpnInfo> list, string name, VpnSwitch switching)
    {
        if (!switching.Enabled) return;
        var others = list.Where(v => v.State != VpnState.Disconnected && !Same(v.Name, name) && switching.CompanyVpns.Contains(v.Name))
            .Select(v => v.Name).ToList();
        if (others.Count == 0) return;
        if (switching.Ask && !await ops.ConfirmSwitchAsync(others, name)) return;
        foreach (var other in others)
        {
            SwitchedOff?.Invoke(other);
            await ops.HangUpAsync(other);
        }
    }

    private async Task<VpnOutcome> DialAsync(string name, CancellationToken token)
    {
        ops.Log("vpn dial");
        var dial = ops.DialAsync(name);
        (WindowsVpn.DialResult Result, int Code) result;
        // Cancelled while dialling: the VPN being brought up is put down, and the dial returns.
        using (token.Register(() =>
        {
            ops.Log("vpn dial cancelled: hanging up");
            _ = ops.HangUpAsync(name);
        }))
        {
            result = await dial;
        }
        if (token.IsCancellationRequested) return VpnOutcome.Cancelled;
        switch (result.Result)
        {
            case WindowsVpn.DialResult.Ok:
                return VpnOutcome.Ready;
            case WindowsVpn.DialResult.NoPassword:
                // No sign-in saved: Windows' own window asks for it and connects.
                ops.Log("vpn: no saved sign-in, Windows window");
                return await WaitUpAsync(name, SignInLimit, ops.OpenSignIn(name), token);
            default:
                ops.Log($"vpn dial error {result.Code}");
                return new VpnOutcome(VpnOutcomeKind.DialError, result.Code);
        }
    }

    /// <summary>
    /// Wait for the VPN to connect: until the time runs out, the request is cancelled, Windows
    /// gives the dialling up (it was "connecting" and is down again), or the sign-in window is
    /// closed without a connection.
    /// </summary>
    private async Task<VpnOutcome> WaitUpAsync(string name, TimeSpan limit, Task? signIn, CancellationToken token)
    {
        var started = DateTime.UtcNow;
        var dialling = false;
        DateTime? closedAt = null;
        while (DateTime.UtcNow - started < limit)
        {
            if (token.IsCancellationRequested) return VpnOutcome.Cancelled;
            var state = await ops.StateAsync(name);
            if (state == VpnState.Connected) return VpnOutcome.Ready;
            if (state == VpnState.Connecting)
            {
                dialling = true;
            }
            else if (dialling)
            {
                ops.Log("vpn: Windows gave the dialling up");
                return new VpnOutcome(VpnOutcomeKind.NotConnected);
            }
            else if (signIn is { IsCompleted: true })
            {
                closedAt ??= DateTime.UtcNow;
                if (DateTime.UtcNow - closedAt >= SignInGrace)
                {
                    ops.Log("vpn: Windows sign-in window closed without connecting");
                    return new VpnOutcome(VpnOutcomeKind.NotConnected);
                }
            }
            try
            {
                await Task.Delay(Poll, token);
            }
            catch (OperationCanceledException)
            {
                return VpnOutcome.Cancelled;
            }
        }
        ops.Log("vpn: not connected in time");
        return new VpnOutcome(VpnOutcomeKind.NotConnected);
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
