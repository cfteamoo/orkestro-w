using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Orkestro.Core.Model;
using Orkestro.Services;

namespace Orkestro;

/// <summary>
/// Settings → Appearance → Tab width → As long as the title, when the tabs do not fit (owner, 0.60, variant В): the
/// longest titles are cut first (Core <see cref="TabFit"/>), down to the icon and the ×; then WinUI's arrows.
/// WinUI owns each tab's Width (it sets it back to Auto in this mode); this app sets only the title's MaxWidth, from
/// WinUI's own room for the tabs (the tab list's MaxWidth, which WinUI sets to it). Closing tabs with the pointer on
/// the tab bar keeps the widths until the pointer leaves it, so the next × stays under the pointer, as WinUI does for
/// tabs of one width.
/// </summary>
public sealed partial class MainWindow
{
    private ListView? _tabList;
    private ItemsPresenter? _tabItemsPresenter;
    private readonly TextBlock _tabMeasure = new();
    private double? _tabCap;
    private bool _tabCapHeld;
    private bool _pointerOnTabs;
    private bool _tabFitQueued;

    private void InitTabFit()
    {
        Tabs.Loaded += (_, _) =>
        {
            if (_tabList is not null) return;
            _tabList = Descendants(Tabs).OfType<ListView>().FirstOrDefault();
            _tabItemsPresenter = _tabList is null ? null : Descendants(_tabList).OfType<ItemsPresenter>().FirstOrDefault();
            // WinUI writes its room for the tabs here whenever the tab bar's width changes.
            _tabList?.RegisterPropertyChangedCallback(FrameworkElement.MaxWidthProperty, (_, _) => QueueTabFit());
            Log.Info(_tabList is null ? "tabs fit: no tab list" : "tabs fit: on");
            QueueTabFit();
        };
        Tabs.TabItemsChanged += (_, e) =>
        {
            if (e.CollectionChange == Windows.Foundation.Collections.CollectionChange.ItemInserted
                && e.Index < Tabs.TabItems.Count && Tabs.TabItems[(int)e.Index] is TabViewItem added)
                added.SizeChanged += (_, _) => QueueTabFit();
            if (e.CollectionChange == Windows.Foundation.Collections.CollectionChange.ItemRemoved && _pointerOnTabs && _tabCap is not null)
                _tabCapHeld = true;
            QueueTabFit();
        };
        Tabs.PointerEntered += (_, _) => _pointerOnTabs = true;
        Tabs.PointerExited += (_, e) =>
        {
            // Leaving one tab for the next comes here too (the event bubbles up): only off the tab bar counts.
            var at = e.GetCurrentPoint(Tabs).Position;
            if (at.X >= 0 && at.Y >= 0 && at.X < Tabs.ActualWidth && at.Y < Tabs.ActualHeight) return;
            _pointerOnTabs = false;
            if (!_tabCapHeld) return;
            _tabCapHeld = false;
            QueueTabFit();
        };
    }

    /// <summary>Once, after the layout under way.</summary>
    private void QueueTabFit()
    {
        if (_tabFitQueued) return;
        _tabFitQueued = true;
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            _tabFitQueued = false;
            FitTabs();
        });
    }

    private void FitTabs()
    {
        var tabs = Tabs.TabItems.OfType<TabViewItem>().Where(t => t.Header is TabHeader).ToList();
        var room = _tabList?.MaxWidth ?? double.NaN;
        var asLong = !_store.IsOpen || Settings.TabWidthMode == "dynamic";
        if (!asLong || tabs.Count == 0 || !double.IsFinite(room) || room <= 0)
        {
            SetTabCap(tabs, null);
            return;
        }
        double around = 0, used = 0;
        var titles = new List<double>(tabs.Count);
        foreach (var t in tabs)
        {
            var h = (TabHeader)t.Header;
            if (t.ActualWidth <= 0) return; // not laid out yet: its SizeChanged comes back here
            around += Math.Max(0, t.ActualWidth - h.ActualWidth); // the icon, the ×, the padding
            used += t.ActualWidth;
            titles.Add(h.NaturalWidth(_tabMeasure, t.IsSelected));
        }
        // What the list has besides the tabs (WinUI's 4-pixel ends of its bottom line).
        var ends = _tabItemsPresenter is { ActualWidth: > 0 } p ? Math.Max(0, p.ActualWidth - used) : 8;
        var cap = TabFit.Cap(titles, room - ends - around - 1);
        // Closing with the pointer on the tab bar: no tab gets wider until the pointer leaves it.
        if (_tabCapHeld && _tabCap is { } held && (cap is null || cap > held)) cap = held;
        SetTabCap(tabs, cap);
    }

    private void SetTabCap(List<TabViewItem> tabs, double? cap)
    {
        if ((cap is null) != (_tabCap is null)) Log.Info(cap is null ? "tabs fit: whole titles" : $"tabs fit: titles cut, {tabs.Count} tabs");
        _tabCap = cap;
        var max = cap ?? double.PositiveInfinity;
        foreach (var t in tabs)
            if (t.Header is TabHeader h && h.MaxWidth != max) h.MaxWidth = max;
    }
}
