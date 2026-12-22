using System.Collections.Concurrent;

namespace Orkestro.Services;

/// <summary>
/// What is left to do once a tab is closed (the goodbye to its server, its temporary files): away from the window,
/// which would stand still meanwhile. When the program closes it waits for this a moment.
/// </summary>
public static class Afterwork
{
    private static readonly ConcurrentDictionary<Task, bool> Running = new();

    public static void Run(string what, Action work)
    {
        var task = Task.Run(() =>
        {
            try
            {
                work();
            }
            catch (Exception e)
            {
                Log.Error(what, e);
            }
        });
        Running[task] = true;
        _ = task.ContinueWith(t => Running.TryRemove(t, out _), TaskScheduler.Default);
    }

    /// <summary>The program closes: what is still under way gets this long.</summary>
    public static void Finish(TimeSpan limit)
    {
        var left = Running.Keys.ToArray();
        if (left.Length > 0 && !Task.WaitAll(left, limit)) Log.Info("closing: not everything was finished in time");
    }
}
