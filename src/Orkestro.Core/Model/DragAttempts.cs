namespace Orkestro.Core.Model;

/// <summary>
/// Attempts to drag a row of the list while dragging is locked (1.19, as Orkestro X 1.2). One is likely the slip of the
/// mouse the lock is there for, and nothing is said; a second one soon after is meant, and the user is told of the lock.
/// </summary>
public sealed class DragAttempts
{
    public const double WithinSeconds = 30;

    private double? _last;

    /// <summary>Another attempt, at <paramref name="now"/> (seconds). True: tell the user; the count then starts anew.</summary>
    public bool Refused(double now)
    {
        if (_last is { } last && now >= last && now - last <= WithinSeconds)
        {
            _last = null;
            return true;
        }
        _last = now;
        return false;
    }
}
