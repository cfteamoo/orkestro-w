namespace Orkestro.Core.Net;

/// <summary>What a tab lacks to bring its session back.</summary>
public enum RdpLack
{
    None,
    Network,
    Vpn,
}

public enum RdpStepKind
{
    /// <summary>Nothing to connect through (Lack): look again in a moment.</summary>
    Wait,

    /// <summary>Too soon after the last attempt: After seconds more.</summary>
    Pause,

    /// <summary>Attempt Number, now.</summary>
    Attempt,

    /// <summary>What it lacked (Lack) did not come in time, or (None) no attempt succeeded.</summary>
    GiveUp,
}

public sealed record RdpStep(RdpStepKind Kind, RdpLack Lack = RdpLack.None, int Number = 0, double After = 0);

/// <summary>
/// The plan of bringing a dropped Remote Desktop session back (as Orkestro X 1.2): up to 5 attempts, one every
/// 5 seconds, kept for when there is something to connect through. Without a network or its VPN the tab waits, up to
/// 10 minutes; the VPN is never dialled for it ("Reconnect" on one tab brings it up, and the others follow). Only
/// what to do next; the tab does it. Times are seconds of a clock that stands still while the computer sleeps.
/// </summary>
public sealed class RdpReturn
{
    public const int Attempts = 5;

    /// <summary>From the start of one attempt to the next.</summary>
    public const double Interval = 5;

    /// <summary>Not for ever: hours later it would take the session away from wherever the user went on with it.</summary>
    public const double Patience = 600;

    /// <summary>
    /// A session that holds this long is a good one. One that drops sooner goes on with the attempts it had: a server
    /// that throws everybody out is not tried without end.
    /// </summary>
    public const double Settled = 60;

    private int _made;
    private double? _lastAttempt;
    private double? _waitingSince;
    private double? _connectedAt;

    /// <summary>The session dropped.</summary>
    public void Dropped(double now)
    {
        if (_connectedAt is not { } at || now - at >= Settled)
        {
            _made = 0;
            _lastAttempt = null;
        }
        _connectedAt = null;
        _waitingSince = null;
    }

    /// <summary>An attempt brought the session back.</summary>
    public void Connected(double now) => _connectedAt = now;

    public RdpStep Next(RdpLack lack, double now)
    {
        if (lack != RdpLack.None)
        {
            _waitingSince ??= now;
            return new(now - _waitingSince >= Patience ? RdpStepKind.GiveUp : RdpStepKind.Wait, lack);
        }
        if (_waitingSince is not null)
        {
            // It is there again: what was tried without it does not count.
            _waitingSince = null;
            _made = 0;
            _lastAttempt = null;
        }
        if (_lastAttempt is { } last && now - last < Interval) return new(RdpStepKind.Pause, After: Interval - (now - last));
        if (_made >= Attempts) return new(RdpStepKind.GiveUp);
        _made++;
        _lastAttempt = now;
        return new(RdpStepKind.Attempt, Number: _made);
    }
}
