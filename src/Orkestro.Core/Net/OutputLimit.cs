namespace Orkestro.Core.Net;

/// <summary>
/// How much of a terminal's output may have arrived without being shown yet (1.17). The thread that receives from the
/// server waits in <see cref="Arrived"/> while there is more than that; the server's program then waits too, as in any
/// terminal, and after Ctrl+C only little is left to run on. Without it a flood of output (a large file, a fast log)
/// was all received at once and went on for as long as it took to show.
/// </summary>
public sealed class OutputLimit
{
    /// <summary>While the terminal can draw: a few screens more than it shows in one go.</summary>
    public const long WhenVisible = 256 * 1024;

    /// <summary>
    /// While the window is minimized: a page that isn't visible is given little time, and a program on the server
    /// must not wait for that. Past this much it does: the memory is not without an end.
    /// </summary>
    public const long WhenHidden = 16 * 1024 * 1024;

    private readonly object _gate = new();
    private long _notShown;
    private long _limit = WhenVisible;
    private bool _released;

    /// <summary>Can the terminal draw now?</summary>
    public bool Visible
    {
        get
        {
            lock (_gate) return _limit == WhenVisible;
        }
        set
        {
            lock (_gate)
            {
                _limit = value ? WhenVisible : WhenHidden;
                Monitor.PulseAll(_gate);
            }
        }
    }

    /// <summary>On the receiving thread, after the bytes are where they are read from: waits while too much isn't shown.</summary>
    public void Arrived(int count)
    {
        lock (_gate)
        {
            _notShown += count;
            while (_notShown > _limit && !_released) Monitor.Wait(_gate);
        }
    }

    /// <summary>The terminal has shown this much more.</summary>
    public void Shown(long count)
    {
        lock (_gate)
        {
            _notShown -= count;
            Monitor.PulseAll(_gate);
        }
    }

    /// <summary>The connection ends: nothing waits any more.</summary>
    public void Release()
    {
        lock (_gate)
        {
            _released = true;
            Monitor.PulseAll(_gate);
        }
    }
}
