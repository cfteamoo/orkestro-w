using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;

namespace Orkestro.Services;

/// <summary>
/// Run something once WinUI has drawn its next frames. A Remote Desktop window is a window of its
/// own: it appears and disappears at once, while WinUI shows what changed under it a frame or two
/// later. Taking the window away first showed, for that moment, what was there before (a blink).
/// </summary>
public static class Frames
{
    /// <summary>
    /// After that many frames, or a quarter of a second (a minimized window draws no frames); the
    /// action runs on the window's queue, not inside the frame.
    /// </summary>
    /// <summary>Awaitable: continues once WinUI has drawn that many frames.</summary>
    public static Task AfterAsync(int frames)
    {
        var done = new TaskCompletionSource();
        After(frames, () => done.TrySetResult());
        return done.Task;
    }

    public static void After(int frames, Action action)
    {
        var left = Math.Max(1, frames);
        var done = false;
        EventHandler<object>? frame = null;
        var queue = DispatcherQueue.GetForCurrentThread();
        var timer = queue.CreateTimer();
        void Run()
        {
            if (done) return;
            done = true;
            CompositionTarget.Rendering -= frame;
            timer.Stop();
            // Never inside the frame itself: WinUI is drawing there. Ending a Remote Desktop session
            // handles Windows messages, and WinUI ends the program when that happens while it draws
            // (0.19 closed on every closed Remote Desktop tab). The work runs after the frame, on the
            // window's queue, like any other event.
            queue.TryEnqueue(() =>
            {
                try
                {
                    action();
                }
                catch (Exception e)
                {
                    Log.Error("after frames", e);
                }
            });
        }
        frame = (_, _) =>
        {
            if (--left <= 0) Run();
        };
        timer.Interval = TimeSpan.FromMilliseconds(250);
        timer.IsRepeating = false;
        timer.Tick += (_, _) => Run();
        CompositionTarget.Rendering += frame;
        timer.Start();
    }
}
