using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Orkestro.Core.Model;
using Orkestro.Services;
using Orkestro.Views;

namespace Orkestro;

/// <summary>
/// "Lock dragging in the list" (Settings → Appearance), 1.19 as Orkestro X 1.2: a row pulled twice within 30 seconds gets
/// a notice beside it, which lifts the lock for 10 minutes or an hour. Then, or after a start of the app, it holds again.
/// </summary>
public sealed partial class MainWindow
{
    private readonly DragAttempts _dragAttempts = new();
    private DateTime? _dragAllowedUntil;
    private DispatcherQueueTimer? _relockTimer;
    private TeachingTip? _dragNotice;

    /// <summary>A row pressed while it cannot be dragged: where, and whether it has been pulled since.</summary>
    private (TreeViewItem Row, Windows.Foundation.Point At, bool Pulled)? _lockedPress;

    /// <summary>The lock was lifted for a time, or holds again: Settings show it.</summary>
    public event Action? DragLockChanged;

    /// <summary>The lock is lifted until then (this computer's time); null: it is not.</summary>
    public DateTime? DragAllowedUntil => Settings.LockTreeDrag ? _dragAllowedUntil : null;

    /// <summary>Rows cannot be dragged now: the lock is on and not lifted for a time.</summary>
    private bool TreeLocked => Settings.LockTreeDrag && _dragAllowedUntil is null;

    private void StartDragLock()
    {
        ConnectionTree.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler(LockedRow_Moved), true);
        ConnectionTree.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler(LockedRow_Released), true);
        ConnectionTree.AddHandler(UIElement.PointerCaptureLostEvent, new PointerEventHandler(LockedRow_Released), true);
    }

    private void ApplyDragLock()
    {
        var drag = !TreeLocked;
        ConnectionTree.CanDragItems = drag;
        ConnectionTree.AllowDrop = drag;
        ConnectionTree.CanReorderItems = drag;
    }

    /// <summary>The setting itself switched on or off: that counts now, not the time it was lifted for.</summary>
    public async Task SetDragLockAsync(bool on)
    {
        Settings.LockTreeDrag = on;
        LockDraggingNow();
        if (await SaveAsync()) ApplySettingsToUi();
    }

    /// <summary>The time is over, or cut short.</summary>
    public void LockDraggingNow()
    {
        _relockTimer?.Stop();
        var lifted = _dragAllowedUntil is not null;
        _dragAllowedUntil = null;
        ApplyDragLock();
        if (lifted) DragLockChanged?.Invoke();
    }

    private void AllowDragging(int minutes)
    {
        if (_dragNotice is not null) _dragNotice.IsOpen = false;
        _dragAllowedUntil = DateTime.Now.AddMinutes(minutes);
        Log.Info($"dragging in the list allowed for {minutes} min");
        if (_relockTimer is null)
        {
            // By the clock, looked at now and then: the computer may sleep meanwhile.
            _relockTimer = DispatcherQueue.CreateTimer();
            _relockTimer.Interval = TimeSpan.FromSeconds(5);
            _relockTimer.Tick += (_, _) =>
            {
                if (_dragAllowedUntil is { } until && DateTime.Now >= until) LockDraggingNow();
            };
        }
        _relockTimer.Start();
        ApplyDragLock();
        DragLockChanged?.Invoke();
    }

    /// <summary>From the tree's own handler of a press.</summary>
    private void LockedRow_Pressed(PointerRoutedEventArgs e)
    {
        _lockedPress = null;
        if (!TreeLocked || e.Pointer.PointerDeviceType == PointerDeviceType.Touch) return; // a finger scrolls the list
        var point = e.GetCurrentPoint(ConnectionTree);
        if (!point.Properties.IsLeftButtonPressed) return;
        for (var at = e.OriginalSource as DependencyObject; at is not null; at = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(at))
        {
            if (at is not TreeViewItem row) continue;
            if (row.DataContext is TreeItem { IsRenaming: false }) _lockedPress = (row, point.Position, false);
            return;
        }
    }

    private void LockedRow_Moved(object sender, PointerRoutedEventArgs e)
    {
        if (_lockedPress is not { Pulled: false } press) return;
        var point = e.GetCurrentPoint(ConnectionTree);
        if (!point.Properties.IsLeftButtonPressed)
        {
            _lockedPress = null;
            return;
        }
        if (Math.Abs(point.Position.X - press.At.X) + Math.Abs(point.Position.Y - press.At.Y) >= 8) _lockedPress = press with { Pulled = true };
    }

    /// <summary>Told once the button is let go: the notice under a pressed button would close at once.</summary>
    private void LockedRow_Released(object sender, PointerRoutedEventArgs e)
    {
        if (_lockedPress is not { } press) return;
        _lockedPress = null;
        if (!press.Pulled || !TreeLocked || !_dragAttempts.Refused(AwakeClock.Now)) return;
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            try
            {
                ShowDragNotice(press.Row);
            }
            catch (Exception ex)
            {
                Log.Error("drag notice", ex);
            }
        });
    }

    /// <summary>A click anywhere else closes it too, and the lock stays.</summary>
    private void ShowDragNotice(TreeViewItem row)
    {
        if (_closed || _sheet is not null || !TreeLocked || !row.IsLoaded) return;
        if (_dragNotice is null)
        {
            _dragNotice = new TeachingTip
            {
                PreferredPlacement = TeachingTipPlacementMode.Right,
                IsLightDismissEnabled = true,
                ShouldConstrainToRootBounds = false, // over a Remote Desktop picture
            };
            _dragNotice.Resources["TeachingTipMaxWidth"] = 420.0;
            Root.Children.Add(_dragNotice);
        }
        // Made at each opening: the language and the sizes may have changed.
        var head = new Grid { ColumnSpacing = 12 };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.Children.Add(new TextBlock { Text = L.T("DragLock_Title"), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        var cross = new Button
        {
            Content = new FontIcon { Glyph = "\uE711", FontSize = 12 },
            Style = (Style)Application.Current.Resources["SubtleButtonStyle"],
            Padding = new Thickness(0),
            Width = 28,
            Height = 28,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(cross, L.T("Common_Close"));
        cross.Click += (_, _) => _dragNotice.IsOpen = false;
        Grid.SetColumn(cross, 1);
        head.Children.Add(cross);

        var ten = new Button { Content = L.T("DragLock_Allow10"), Style = (Style)Application.Current.Resources["AccentButtonStyle"] };
        ten.Click += (_, _) => AllowDragging(10);
        var hour = new Button { Content = L.T("DragLock_Allow60") };
        hour.Click += (_, _) => AllowDragging(60);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 10, 0, 0) };
        buttons.Children.Add(ten);
        buttons.Children.Add(hour);

        var all = new StackPanel { Spacing = 4 };
        all.Children.Add(head);
        all.Children.Add(new TextBlock { Text = L.T("DragLock_Text"), Style = FormLook.Styled("OrkHint"), TextWrapping = TextWrapping.Wrap });
        all.Children.Add(buttons);
        _dragNotice.Content = all;
        _dragNotice.Target = row;
        _dragNotice.IsOpen = true;
        Log.Info("dragging in the list is locked: the notice shown");
    }
}
