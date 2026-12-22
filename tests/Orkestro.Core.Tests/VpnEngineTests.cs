using System.Net;
using System.Net.Sockets;
using Orkestro.Core.Net;
using Orkestro.Core.Vpn;
using Xunit;

namespace Orkestro.Core.Tests;

/// <summary>A VPN of made-up names, run by the test: it never connects unless told to.</summary>
internal sealed class FakeVpn : IVpnOps
{
    public bool Online { get; set; } = true;
    public VpnState State { get; set; } = VpnState.Disconnected;
    public int Dials;
    public int HangUps;
    public readonly List<string> Lines = [];
    /// <summary>Each dial waits for this; HangUp ends it with Windows' "disconnected by the user" (631).</summary>
    public TaskCompletionSource<(WindowsVpn.DialResult, int)> Dial = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource DialStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task? SignIn;

    public Task<List<VpnInfo>> ListAsync() => Task.FromResult(new List<VpnInfo> { new("Office Net", State), new("Other Co", VpnState.Disconnected) });

    public Task<VpnState> StateAsync(string name) => Task.FromResult(State);

    public async Task<(WindowsVpn.DialResult Result, int Code)> DialAsync(string name)
    {
        Interlocked.Increment(ref Dials);
        DialStarted.TrySetResult();
        var r = await Dial.Task;
        // the next dial waits again
        Dial = new(TaskCreationOptions.RunContinuationsAsynchronously);
        if (r.Item1 == WindowsVpn.DialResult.Ok) State = VpnState.Connected;
        return r;
    }

    public Task? OpenSignIn(string name) => SignIn;

    public Task HangUpAsync(string name)
    {
        Interlocked.Increment(ref HangUps);
        State = VpnState.Disconnected;
        Dial.TrySetResult((WindowsVpn.DialResult.Error, 631));
        return Task.CompletedTask;
    }

    public Task<bool> OnlineAsync() => Task.FromResult(Online);

    public int RouteWaits;

    /// <summary>Set: the route takes until the request is cancelled.</summary>
    public TaskCompletionSource? RouteAwaited;

    public Task WaitRouteAsync(string host, string name, CancellationToken cancel)
    {
        Interlocked.Increment(ref RouteWaits);
        if (RouteAwaited is null) return Task.CompletedTask;
        RouteAwaited.TrySetResult();
        return Task.Delay(Timeout.Infinite, cancel);
    }

    public Task<bool> ConfirmSwitchAsync(IReadOnlyList<string> others, string name) => Task.FromResult(true);

    public void Log(string line)
    {
        lock (Lines) Lines.Add(line);
    }
}

public class VpnEngineTests
{
    private static readonly VpnSwitch NoSwitch = new(false, false, new HashSet<string>());
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    private static VpnEngine Engine(IVpnOps vpn) => new(vpn)
    {
        Poll = TimeSpan.FromMilliseconds(10),
        ConnectingLimit = TimeSpan.FromSeconds(20),
        SignInLimit = TimeSpan.FromSeconds(20),
        SignInGrace = TimeSpan.FromMilliseconds(50),
    };

    [Fact]
    public async Task A_vpn_brought_up_by_hand_waits_for_no_route_and_leaves_the_others()
    {
        var vpn = new FakeVpn();
        var engine = Engine(vpn);
        var up = engine.EnsureAsync("Office Net", new object(), null, NoSwitch);
        await vpn.DialStarted.Task.WaitAsync(Limit);
        vpn.Dial.TrySetResult((WindowsVpn.DialResult.Ok, 0));
        var r = await up.WaitAsync(Limit);
        Assert.Equal(VpnOutcomeKind.Ready, r.Kind);
        Assert.True(r.Fresh);
        Assert.Equal(0, vpn.RouteWaits);
        Assert.Equal(0, vpn.HangUps);
    }

    [Fact]
    public async Task No_network_the_vpn_is_not_dialled()
    {
        var vpn = new FakeVpn { Online = false };
        var r = await Engine(vpn).EnsureAsync("Office Net", "tab-1", "10.0.0.5", NoSwitch).WaitAsync(Limit);
        Assert.Equal(VpnOutcomeKind.Offline, r.Kind);
        Assert.Equal(0, vpn.Dials);
    }

    [Fact]
    public async Task A_connected_vpn_is_ready_at_once()
    {
        var vpn = new FakeVpn { State = VpnState.Connected, Online = false };
        var r = await Engine(vpn).EnsureAsync("office net", "tab-1", "10.0.0.5", NoSwitch).WaitAsync(Limit);
        Assert.Equal(VpnOutcomeKind.Ready, r.Kind);
        Assert.False(r.Fresh);
        Assert.Equal(0, vpn.Dials);
    }

    [Fact]
    public async Task An_unknown_vpn_is_not_found()
    {
        var vpn = new FakeVpn();
        var r = await Engine(vpn).EnsureAsync("Nowhere VPN", "tab-1", "10.0.0.5", NoSwitch).WaitAsync(Limit);
        Assert.Equal(VpnOutcomeKind.NotFound, r.Kind);
    }

    /// <summary>Five tabs of a VPN that does not come up: one dial, one error for all.</summary>
    [Fact]
    public async Task Tabs_of_one_vpn_share_one_failed_dial()
    {
        var vpn = new FakeVpn();
        var engine = Engine(vpn);
        var first = engine.EnsureAsync("Office Net", "tab-1", "10.0.0.5", NoSwitch);
        await vpn.DialStarted.Task.WaitAsync(Limit);
        var others = Enumerable.Range(2, 4).Select(i => engine.EnsureAsync("Office Net", $"tab-{i}", "10.0.0.5", NoSwitch)).ToList();
        vpn.Dial.SetResult((WindowsVpn.DialResult.Error, 868));
        var all = await Task.WhenAll(others.Prepend(first)).WaitAsync(Limit);
        Assert.All(all, r => Assert.Equal(new VpnOutcome(VpnOutcomeKind.DialError, 868), r));
        Assert.Equal(1, vpn.Dials);
    }

    /// <summary>A request made after the failure dials again (the VPN may come up now).</summary>
    [Fact]
    public async Task A_later_request_dials_again()
    {
        var vpn = new FakeVpn();
        var engine = Engine(vpn);
        vpn.Dial.SetResult((WindowsVpn.DialResult.Error, 868));
        Assert.Equal(VpnOutcomeKind.DialError, (await engine.EnsureAsync("Office Net", "tab-1", "10.0.0.5", NoSwitch).WaitAsync(Limit)).Kind);
        vpn.Dial.SetResult((WindowsVpn.DialResult.Ok, 0));
        var again = await engine.EnsureAsync("Office Net", "tab-1", "10.0.0.5", NoSwitch).WaitAsync(Limit);
        Assert.Equal(VpnOutcomeKind.Ready, again.Kind);
        Assert.True(again.Fresh);
        Assert.Equal(2, vpn.Dials);
    }

    /// <summary>The tab of a waiting request was closed: it does not dial when its turn comes.</summary>
    [Fact]
    public async Task A_cancelled_waiting_request_does_not_dial()
    {
        var vpn = new FakeVpn();
        var engine = Engine(vpn);
        var first = engine.EnsureAsync("Office Net", "tab-1", "10.0.0.5", NoSwitch);
        await vpn.DialStarted.Task.WaitAsync(Limit);
        var second = engine.EnsureAsync("Office Net", "tab-2", "10.0.0.5", NoSwitch);
        engine.Cancel("tab-2");
        Assert.Equal(VpnOutcomeKind.Cancelled, (await second.WaitAsync(Limit)).Kind);
        vpn.Dial.SetResult((WindowsVpn.DialResult.Ok, 0));
        Assert.Equal(VpnOutcomeKind.Ready, (await first.WaitAsync(Limit)).Kind);
        Assert.Equal(1, vpn.Dials);
    }

    /// <summary>Closing the tab while its VPN dials stops the dial at once (the VPN is put down).</summary>
    [Fact]
    public async Task A_dial_stops_when_its_tab_closes()
    {
        var vpn = new FakeVpn();
        var engine = Engine(vpn);
        var request = engine.EnsureAsync("Office Net", "tab-1", "10.0.0.5", NoSwitch);
        await vpn.DialStarted.Task.WaitAsync(Limit);
        engine.Cancel("tab-1");
        Assert.Equal(VpnOutcomeKind.Cancelled, (await request.WaitAsync(Limit)).Kind);
        Assert.Equal(1, vpn.HangUps);
        // a cancelled dial is no failure: the next request dials
        vpn.Dial.SetResult((WindowsVpn.DialResult.Ok, 0));
        Assert.Equal(VpnOutcomeKind.Ready, (await engine.EnsureAsync("Office Net", "tab-2", "10.0.0.5", NoSwitch).WaitAsync(Limit)).Kind);
    }

    /// <summary>1.16: the tab closed right after its VPN came up was answered "up" and held it for good.</summary>
    [Fact]
    public async Task A_tab_closed_while_the_route_is_awaited_does_not_get_the_vpn()
    {
        var vpn = new FakeVpn { RouteAwaited = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var engine = Engine(vpn);
        var up = new List<string>();
        engine.BroughtUp += up.Add;
        vpn.Dial.SetResult((WindowsVpn.DialResult.Ok, 0));
        var request = engine.EnsureAsync("Office Net", "tab-1", "10.0.0.5", NoSwitch);
        await vpn.RouteAwaited.Task.WaitAsync(Limit);
        Assert.Equal(new[] { "Office Net" }, up);
        Assert.True(engine.IsWanted("office net"));
        engine.Cancel("tab-1");
        var r = await request.WaitAsync(Limit);
        Assert.Equal(VpnOutcomeKind.Cancelled, r.Kind);
        Assert.True(r.Fresh); // nobody holds it: the caller takes it down
        Assert.False(engine.IsWanted("Office Net"));
    }

    /// <summary>Another tab waits for the same VPN: it is still wanted when the first one closes.</summary>
    [Fact]
    public async Task A_vpn_another_tab_waits_for_is_still_wanted()
    {
        var vpn = new FakeVpn { RouteAwaited = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var engine = Engine(vpn);
        vpn.Dial.SetResult((WindowsVpn.DialResult.Ok, 0));
        var first = engine.EnsureAsync("Office Net", "tab-1", "10.0.0.5", NoSwitch);
        await vpn.RouteAwaited.Task.WaitAsync(Limit);
        var second = engine.EnsureAsync("Office Net", "tab-2", "10.0.0.5", NoSwitch);
        vpn.RouteAwaited = null;
        engine.Cancel("tab-1");
        Assert.True(engine.IsWanted("Office Net"));
        Assert.Equal(VpnOutcomeKind.Cancelled, (await first.WaitAsync(Limit)).Kind);
        var r = await second.WaitAsync(Limit);
        Assert.Equal(VpnOutcomeKind.Ready, r.Kind);
        Assert.False(r.Fresh);
        Assert.False(engine.IsWanted("Office Net"));
    }

    /// <summary>Reconnect: a new request of the same tab replaces the one still under way.</summary>
    [Fact]
    public async Task Reconnect_replaces_the_earlier_request()
    {
        var vpn = new FakeVpn();
        var engine = Engine(vpn);
        var earlier = engine.EnsureAsync("Office Net", "tab-1", "10.0.0.5", NoSwitch);
        await vpn.DialStarted.Task.WaitAsync(Limit);
        var later = engine.EnsureAsync("Office Net", "tab-1", "10.0.0.5", NoSwitch);
        Assert.Equal(VpnOutcomeKind.Cancelled, (await earlier.WaitAsync(Limit)).Kind);
        vpn.Dial.SetResult((WindowsVpn.DialResult.Ok, 0));
        Assert.Equal(VpnOutcomeKind.Ready, (await later.WaitAsync(Limit)).Kind);
    }

    /// <summary>A VPN Windows was already dialling and gave up: the answer comes then, not after the whole wait.</summary>
    [Fact]
    public async Task Windows_giving_up_ends_the_wait()
    {
        var vpn = new FakeVpn { State = VpnState.Connecting };
        var engine = Engine(vpn);
        var request = engine.EnsureAsync("Office Net", "tab-1", "10.0.0.5", NoSwitch);
        await Task.Delay(50);
        vpn.State = VpnState.Disconnected;
        Assert.Equal(VpnOutcomeKind.NotConnected, (await request.WaitAsync(TimeSpan.FromSeconds(5))).Kind);
    }

    /// <summary>No saved sign-in: Windows' window was closed without connecting — no two-minute wait.</summary>
    [Fact]
    public async Task Closing_the_sign_in_window_ends_the_wait()
    {
        var closed = new TaskCompletionSource();
        var vpn = new FakeVpn { SignIn = closed.Task };
        vpn.Dial.SetResult((WindowsVpn.DialResult.NoPassword, 0));
        var request = Engine(vpn).EnsureAsync("Office Net", "tab-1", "10.0.0.5", NoSwitch);
        await Task.Delay(50);
        Assert.False(request.IsCompleted);
        closed.SetResult();
        Assert.Equal(VpnOutcomeKind.NotConnected, (await request.WaitAsync(TimeSpan.FromSeconds(5))).Kind);
    }

    /// <summary>Signing in in Windows' window: the VPN comes up and the tab goes on.</summary>
    [Fact]
    public async Task Signing_in_in_the_window_connects()
    {
        var closed = new TaskCompletionSource();
        var vpn = new FakeVpn { SignIn = closed.Task };
        vpn.Dial.SetResult((WindowsVpn.DialResult.NoPassword, 0));
        var request = Engine(vpn).EnsureAsync("Office Net", "tab-1", "10.0.0.5", NoSwitch);
        await Task.Delay(50);
        vpn.State = VpnState.Connecting;
        await Task.Delay(30);
        vpn.State = VpnState.Connected;
        closed.SetResult();
        var r = await request.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(VpnOutcomeKind.Ready, r.Kind);
        Assert.True(r.Fresh);
    }

    [Fact]
    public async Task Another_companys_vpn_is_taken_down_first()
    {
        var vpn = new SwitchingVpn();
        var engine = Engine(vpn);
        var off = new List<string>();
        engine.SwitchedOff += off.Add;
        vpn.Dial.SetResult((WindowsVpn.DialResult.Ok, 0));
        var r = await engine.EnsureAsync("Office Net", "tab-1", "10.0.0.5", new VpnSwitch(true, false, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Office Net", "Other Co" })).WaitAsync(Limit);
        Assert.Equal(VpnOutcomeKind.Ready, r.Kind);
        Assert.Equal(new[] { "Other Co" }, off);
    }

    private sealed class SwitchingVpn : IVpnOps
    {
        private readonly FakeVpn _inner = new();
        public TaskCompletionSource<(WindowsVpn.DialResult, int)> Dial => _inner.Dial;
        public Task<List<VpnInfo>> ListAsync() => Task.FromResult(new List<VpnInfo> { new("Office Net", _inner.State), new("Other Co", VpnState.Connected) });
        public Task<VpnState> StateAsync(string name) => _inner.StateAsync(name);
        public Task<(WindowsVpn.DialResult Result, int Code)> DialAsync(string name) => _inner.DialAsync(name);
        public Task? OpenSignIn(string name) => null;
        public Task HangUpAsync(string name) => Task.CompletedTask;
        public Task<bool> OnlineAsync() => Task.FromResult(true);
        public Task WaitRouteAsync(string host, string name, CancellationToken cancel) => Task.CompletedTask;
        public Task<bool> ConfirmSwitchAsync(IReadOnlyList<string> others, string name) => Task.FromResult(true);
        public void Log(string line) { }
    }
}

public class ReachabilityTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task An_open_port_answers()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            Assert.Equal(Reach.Answers, await Reachability.CheckAsync("127.0.0.1", port, Wait));
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact]
    public async Task A_closed_port_is_refused()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        Assert.Equal(Reach.Refused, await Reachability.CheckAsync("127.0.0.1", port, Wait));
    }

    [Fact]
    public async Task An_unknown_name_is_not_found()
    {
        Assert.Equal(Reach.NameNotFound, await Reachability.CheckAsync("no-such-server.invalid", 22, Wait));
    }

    /// <summary>The runners have a network: Windows' check finds a way out (no packet is sent).</summary>
    [Fact]
    public void The_test_machine_is_online()
    {
        Assert.True(WindowsVpn.Online());
    }
}
