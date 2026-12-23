using Orkestro.Core.Net;

namespace Orkestro.Core.Tests;

/// <summary>Bringing a dropped Remote Desktop session back (1.17).</summary>
public class RdpReturnTests
{
    private static RdpReturn Dropped()
    {
        var plan = new RdpReturn();
        plan.Dropped(0);
        return plan;
    }

    [Fact]
    public void Five_attempts_one_every_five_seconds()
    {
        var plan = Dropped();
        for (var n = 1; n <= 5; n++)
        {
            Assert.Equal(new RdpStep(RdpStepKind.Attempt, Number: n), plan.Next(RdpLack.None, (n - 1) * 5));
            Assert.Equal(new RdpStep(RdpStepKind.Pause, After: 3), plan.Next(RdpLack.None, (n - 1) * 5 + 2));
        }
        Assert.Equal(new RdpStep(RdpStepKind.GiveUp), plan.Next(RdpLack.None, 25));
    }

    [Fact]
    public void Without_its_VPN_it_waits_and_then_has_all_its_attempts()
    {
        var plan = Dropped();
        Assert.Equal(1, plan.Next(RdpLack.None, 0).Number);
        Assert.Equal(new RdpStep(RdpStepKind.Wait, RdpLack.Vpn), plan.Next(RdpLack.Vpn, 5));
        Assert.Equal(RdpStepKind.Wait, plan.Next(RdpLack.Network, 600).Kind);
        Assert.Equal(new RdpStep(RdpStepKind.Attempt, Number: 1), plan.Next(RdpLack.None, 604));
    }

    [Fact]
    public void It_waits_ten_minutes_at_most()
    {
        var plan = Dropped();
        Assert.Equal(RdpStepKind.Wait, plan.Next(RdpLack.Vpn, 10).Kind);
        Assert.Equal(RdpStepKind.Wait, plan.Next(RdpLack.Vpn, 609).Kind);
        Assert.Equal(new RdpStep(RdpStepKind.GiveUp, RdpLack.Vpn), plan.Next(RdpLack.Vpn, 610));
    }

    [Fact]
    public void A_session_that_drops_again_at_once_goes_on_with_the_attempts_it_had()
    {
        var plan = Dropped();
        plan.Next(RdpLack.None, 0);
        plan.Next(RdpLack.None, 5);
        plan.Connected(6);
        plan.Dropped(20);
        Assert.Equal(3, plan.Next(RdpLack.None, 20).Number);
        plan.Connected(21);
        plan.Dropped(81);
        Assert.Equal(1, plan.Next(RdpLack.None, 81).Number);
    }

    [Fact]
    public void A_refused_sign_in_is_never_repeated()
    {
        // Wrong password, disabled, restricted, locked out, expired, password expired, must be changed, PIN.
        foreach (var reason in new[] { 2055, 2567, 2823, 3079, 3335, 3591, 3847, 4615, 7175 }) Assert.True(RdpEnds.IsFinal(reason, 0), $"{reason}");
        // Ended on purpose: an administrator, the idle limit, another computer.
        foreach (var extended in new[] { 1, 2, 3, 5 }) Assert.True(RdpEnds.IsFinal(3, extended), $"{extended}");
        // The network: not reachable, timed out, the socket closed.
        foreach (var reason in new[] { 260, 516, 264, 2308, 3 }) Assert.False(RdpEnds.IsFinal(reason, 0), $"{reason}");
    }
}
