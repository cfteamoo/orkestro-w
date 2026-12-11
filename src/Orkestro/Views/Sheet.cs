using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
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

        // Enter presses the main button (owner, 0.56), as Windows has it in a dialog — also when the field took the
        // key for itself: a number box (the port) takes it to accept the number, a switch or a list took it before,
        // and a key accelerator never heard it then. So the key is heard after every field (handled too).
        PreviewKeyDown += (_, e) => _enterIsTheFields = e.Key == VirtualKey.Enter && FieldKeepsEnter();
        AddHandler(KeyDownEvent, new KeyEventHandler((_, e) =>
        {
            if (e.Key != VirtualKey.Enter || IsClosed) return;
            var keep = _enterIsTheFields || FieldKeepsEnter();
            _enterIsTheFields = false;
            if (keep) return;
            e.Handled = true;
            OnEnter();
        }), handledEventsToo: true);
    }

    /// <summary>Seen as the key went down: Enter belonged to the field (a list that was open, a button…).</summary>
    private bool _enterIsTheFields;

    /// <summary>
    /// Where Enter does its own work: a button presses itself (Cancel…), an open drop-down list picks its item (the next
    /// Enter presses the main button), a text box of several lines starts a new line.
    /// </summary>
    private bool FieldKeepsEnter()
    {
        var focused = XamlRoot is null ? null : FocusManager.GetFocusedElement(XamlRoot) as DependencyObject;
        switch (focused)
        {
            case null:
                return false;
            case ButtonBase and not ToggleButton:
            case ComboBoxItem:
            case ComboBox { IsDropDownOpen: true }:
            case TextBox { AcceptsReturn: true }:
                return true;
        }
        // Inside a list's drop-down or another pop-up: its own.
        for (var d = focused; d is not null; d = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(d))
        {
            if (d is Popup or ComboBox { IsDropDownOpen: true }) return true;
            if (ReferenceEquals(d, this)) return false;
        }
        return true; // not in this window at all
    }

    /// <summary>Enter: the main button (Save, Done).</summary>
    protected abstract void OnEnter();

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
