using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace Orkestro.Views;

/// <summary>
/// A window drawn inside the main window (settings, connection properties): in the middle, over
/// a darkened main window. Meanwhile the Remote Desktop sessions hide behind their pictures, as
/// for a dialog — one kind of separate window only (the sessions'), so nothing fights over which
/// window is on top.
/// </summary>
public abstract class Sheet : Grid
{
    private readonly TaskCompletionSource _done = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected Sheet(MainWindow owner, double width, double height)
    {
        Owner = owner;
        SheetWidth = width;
        SheetHeight = height;
        TabFocusNavigation = KeyboardNavigationMode.Cycle;
        var escape = new KeyboardAccelerator { Key = VirtualKey.Escape };
        escape.Invoked += (_, e) =>
        {
            e.Handled = true;
            OnEscape();
        };
        KeyboardAccelerators.Add(escape);
        KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
    }

    protected MainWindow Owner { get; }

    /// <summary>The size it asks for, logical pixels (smaller when the main window is small).</summary>
    public double SheetWidth { get; }

    public double SheetHeight { get; }

    public bool IsClosed { get; private set; }

    /// <summary>Done when it has closed.</summary>
    public Task Done => _done.Task;

    public void CloseSheet() => Owner.CloseSheet(this);

    /// <summary>Called by the main window once it is gone.</summary>
    internal void NotifyClosed()
    {
        if (IsClosed) return;
        IsClosed = true;
        OnClosed();
        _done.TrySetResult();
    }

    /// <summary>Shown: the place to put the keyboard focus.</summary>
    public virtual void OnShown()
    {
    }

    protected virtual void OnEscape() => CloseSheet();

    protected virtual void OnClosed()
    {
    }
}
