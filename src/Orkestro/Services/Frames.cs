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
    /// <summary>After that many frames, or a quarter of a second (a minimized window draws no frames).</summary>
    public static void After(int frames, Action action)
    {
        var left = Math.Max(1, frames);
        var done = false;
        EventHandler<object>? frame = null;
        var timer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        void Run()
        {
            if (done) return;
            done = true;
            CompositionTarget.Rendering -= frame;
            timer.Stop();
            try
            {
                action();
            }
            catch (Exception e)
            {
                Log.Error("after frames", e);
            }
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
