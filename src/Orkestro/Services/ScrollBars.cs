using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Orkestro.Services;

/// <summary>
/// A list's scroll bar only while the list scrolls (owner, 0.57; as on the Mac), on every computer: Windows hides the
/// bar by itself only with its animation effects on, and without them its thin line stayed by the sidebar for good.
/// The rule is this app's own, through the scroll viewer's ordinary VerticalScrollBarVisibility: Hidden (the wheel
/// and the keys still scroll), Auto while the view moves, Hidden again a second after it stops — not while the
/// pointer is pressed in it (the thumb being dragged).
/// </summary>
public static class ScrollBars
{
    private static readonly TimeSpan HideAfter = TimeSpan.FromSeconds(1);

    public static void ShowOnlyWhileScrolling(FrameworkElement list, string name)
    {
        var done = false;
        void TryAttach()
        {
            if (done) return;
            // A list made collapsed has no scroll viewer until it is first shown and measured.
            if (Find(list) is not { } viewer) return;
            done = true;
            Attach(viewer, list.DispatcherQueue);
            Log.Info($"scroll bar of the {name}: only while it scrolls");
        }
        list.Loaded += (_, _) => TryAttach();
        list.SizeChanged += (_, _) => TryAttach();
    }

    private static void Attach(ScrollViewer viewer, DispatcherQueue queue)
    {
        var pressed = false;
        var timer = queue.CreateTimer();
        timer.Interval = HideAfter;
        timer.IsRepeating = false;
        timer.Tick += (_, _) =>
        {
            if (pressed) return; // the release starts the wait again
            viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
        };
        void Moved()
        {
            if (viewer.VerticalScrollBarVisibility != ScrollBarVisibility.Auto)
                viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            timer.Stop();
            timer.Start();
        }
        viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
        viewer.ViewChanging += (_, _) => Moved();
        viewer.ViewChanged += (_, _) => Moved();
        // Handled ones too: the scroll bar's thumb takes the pointer for itself.
        viewer.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, _) => pressed = true), handledEventsToo: true);
        void Released()
        {
            if (!pressed) return;
            pressed = false;
            timer.Stop();
            timer.Start();
        }
        viewer.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler((_, _) => Released()), handledEventsToo: true);
        viewer.AddHandler(UIElement.PointerCaptureLostEvent, new PointerEventHandler((_, _) => Released()), handledEventsToo: true);
        viewer.AddHandler(UIElement.PointerCanceledEvent, new PointerEventHandler((_, _) => Released()), handledEventsToo: true);
    }

    /// <summary>The list's own scroll viewer (the first one inside it).</summary>
    private static ScrollViewer? Find(DependencyObject root)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is ScrollViewer viewer) return viewer;
            if (Find(child) is { } inner) return inner;
        }
        return null;
    }
}
