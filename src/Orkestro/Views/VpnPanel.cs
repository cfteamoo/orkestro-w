using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Orkestro.Core.Vpn;
using Orkestro.Services;
using TreeOps = Orkestro.Core.Model.Tree;

namespace Orkestro.Views;

/// <summary>
/// The VPN panel (the VPN button on the tab bar): every VPN of Windows (Settings → Network → VPN),
/// 360 wide as Windows' own VPN panel (0.51). Settings → Appearance → VPN panel: a list (out of the box,
/// as before 0.50) or cards as the settings are (0.50, the owner's variant B, from edge to edge in 0.51): "Connected" first, then "Others"; each
/// row a name and "On" / "Off" with a switch. On: it connects (the sign-in Windows keeps for it,
/// or Windows' own sign-in window); off: it disconnects, the others stay up. It drops from the
/// button to the bottom of the window, over the Remote Desktop pictures (a window of its own, as the
/// menus are). Rows keep their places while it is open; their states follow Windows.
/// </summary>
public sealed class VpnPanel
{
    private readonly MainWindow _window;
    private readonly VpnController _vpn;
    private readonly Flyout _flyout;
    private readonly StackPanel _rows = new();

    /// <summary>Settings → Appearance → VPN panel is "cards" (read at each opening).</summary>
    private bool _cards;

    /// <summary>The rows of the last card: where a VPN that Windows got meanwhile is added.</summary>
    private StackPanel? _lastCard;

    /// <summary>The list in its scroller, made once (an element stands in one place only: one made anew
    /// at each opening around the same list was refused, and the panel opened only the first time, 0.32).</summary>
    private readonly ScrollViewer _scroll;
    private readonly Dictionary<string, Row> _byName = new(StringComparer.OrdinalIgnoreCase);
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _timer;
    private bool _refreshing;

    /// <summary>Between the tab bar and the panel.</summary>
    public const double Gap = 4;

    private sealed class Row
    {
        public required string Name { get; init; }
        public required ToggleSwitch Switch { get; init; }
        public required TextBlock Word { get; init; }
        public required TextBlock Status { get; init; }
        public VpnState State { get; set; }
        /// <summary>A connect or disconnect of this panel under way (its request, to call it off).</summary>
        public object? Request { get; set; }
        public bool Busy { get; set; }
        public string? Error { get; set; }
        public bool Setting { get; set; }
    }

    public VpnPanel(MainWindow window, VpnController vpn)
    {
        _window = window;
        _vpn = vpn;
        _flyout = new Flyout
        {
            ShouldConstrainToRootBounds = false,
            Placement = FlyoutPlacementMode.BottomEdgeAlignedRight,
            FlyoutPresenterStyle = PresenterStyle(null),
        };
        _scroll = new ScrollViewer
        {
            Content = _rows,
            Width = 358, // with the presenter's border: 360, as Windows' own VPN panel (measured on the owner's pictures, 0.51)
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        _flyout.Content = _scroll;
        _timer = window.DispatcherQueue.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(2);
        _timer.Tick += (_, _) => _ = RefreshAsync(false);
        _flyout.Closed += (_, _) => _timer.Stop();
    }

    /// <summary>
    /// No padding or height limit of its own: the list fills it, down to the bottom of the window. Its
    /// colour: a shade of the tab bar's (null: Windows' own), as it is when the panel opens.
    /// </summary>
    private static Style PresenterStyle(Windows.UI.Color? color)
    {
        // Windows' own look underneath (its 8 px corners, its background): without it the panel had
        // square corners and a grey background (0.32–0.34).
        var style = new Style(typeof(FlyoutPresenter));
        if (Application.Current.Resources.TryGetValue("DefaultFlyoutPresenterStyle", out var standard) && standard is Style based) style.BasedOn = based;
        else Log.Info("vpn panel: no DefaultFlyoutPresenterStyle");
        if (color is { } c) style.Setters.Add(new Setter(Control.BackgroundProperty, new Microsoft.UI.Xaml.Media.SolidColorBrush(c)));
        style.Setters.Add(new Setter(FrameworkElement.MaxHeightProperty, double.PositiveInfinity));
        style.Setters.Add(new Setter(FrameworkElement.MaxWidthProperty, double.PositiveInfinity));
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
        style.Setters.Add(new Setter(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled));
        style.Setters.Add(new Setter(ScrollViewer.VerticalScrollModeProperty, ScrollMode.Disabled));
        return style;
    }

    /// <summary>
    /// From just under the tab bar (<paramref name="barBottom"/>, a small gap: it covered the bar's
    /// foot, 0.32–0.34) down to the bottom of the window as it is now; anything that goes wrong is in
    /// the log.
    /// </summary>
    /// <param name="room">How tall it may be: down to the bottom of the window or of the screen without the taskbar.</param>
    public async Task ShowAsync(FrameworkElement button, FrameworkElement root, double barBottom, double room)
    {
        const double gap = Gap;
        try
        {
            var top = button.TransformToVisual(root).TransformPoint(new Windows.Foundation.Point(0, 0)).Y;
            _scroll.Height = Math.Max(160, room);
            _flyout.FlyoutPresenterStyle = PresenterStyle(_window.VpnPanelColor());
            await RefreshAsync(true);
            _flyout.ShowAt(button, new FlyoutShowOptions
            {
                Position = new Windows.Foundation.Point(button.ActualWidth, barBottom - top + gap),
                Placement = FlyoutPlacementMode.BottomEdgeAlignedRight,
            });
            _timer.Start();
            Log.Info($"vpn panel: open, {_byName.Count} vpn(s)");
        }
        catch (Exception e)
        {
            Log.Error("vpn panel", e);
        }
    }

    /// <summary>The VPNs of Windows and their states; <paramref name="build"/>: the rows anew (connected first).</summary>
    private async Task RefreshAsync(bool build)
    {
        if (_refreshing) return;
        _refreshing = true;
        try
        {
            List<VpnInfo> list;
            try
            {
                list = await _vpn.ListAsync();
            }
            catch (Exception e)
            {
                Log.Error("vpn panel list", e);
                list = [];
            }
            if (build) Build(list);
            else Update(list);
        }
        finally
        {
            _refreshing = false;
        }
    }

    private void Build(List<VpnInfo> list)
    {
        _rows.Children.Clear();
        _byName.Clear();
        _lastCard = null;
        _cards = _window.Settings.VpnPanelLook == "cards";
        if (!_cards)
        {
            BuildList(list);
            return;
        }
        _rows.Margin = new Thickness(0, 10, 0, 12);
        _rows.Children.Add(new TextBlock
        {
            Text = L.T("VpnPanel_All"),
            Margin = new Thickness(14, 0, 14, 8),
            Style = FormLook.Styled("OrkSecondaryText"),
        });
        if (list.Count == 0)
        {
            _rows.Children.Add(new TextBlock
            {
                Text = L.T("VpnPanel_None"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(14, 0, 14, 0),
            });
            return;
        }
        var up = list.Where(v => v.State != VpnState.Disconnected).OrderBy(v => v.Name, Comparer<string>.Create(TreeOps.CompareNames)).ToList();
        var down = list.Where(v => v.State == VpnState.Disconnected).OrderBy(v => v.Name, Comparer<string>.Create(TreeOps.CompareNames)).ToList();
        // "Others" only under "Connected"; all disconnected: one card without a heading.
        var both = up.Count > 0 && down.Count > 0;
        if (up.Count > 0) Group(L.T("VpnPanel_Connected"), up); // also alone: it says they are connected
        if (down.Count > 0) Group(both ? L.T("VpnPanel_Others") : null, down);
    }

    /// <summary>The list (as before 0.50): "Connected" and its rows, then "All VPNs of Windows" and the others.</summary>
    private void BuildList(List<VpnInfo> list)
    {
        _rows.Margin = new Thickness(0, 6, 0, 6);
        if (list.Count == 0)
        {
            _rows.Children.Add(new TextBlock
            {
                Text = L.T("VpnPanel_None"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(14, 8, 14, 8),
                Style = FormLook.Styled("OrkSecondaryText"),
            });
            return;
        }
        var up = list.Where(v => v.State != VpnState.Disconnected).OrderBy(v => v.Name, Comparer<string>.Create(TreeOps.CompareNames)).ToList();
        var down = list.Where(v => v.State == VpnState.Disconnected).OrderBy(v => v.Name, Comparer<string>.Create(TreeOps.CompareNames)).ToList();
        if (up.Count > 0)
        {
            _rows.Children.Add(ListHeader(L.T("VpnPanel_Connected")));
            foreach (var v in up) Add(v, _rows);
        }
        if (down.Count > 0)
        {
            _rows.Children.Add(ListHeader(L.T("VpnPanel_All")));
            foreach (var v in down) Add(v, _rows);
        }
        _lastCard = _rows;
    }

    private static TextBlock ListHeader(string text) => new()
    {
        Text = text,
        Margin = new Thickness(14, 8, 14, 2),
        Style = FormLook.Styled("OrkSecondaryText"),
        FontSize = 12,
    };

    /// <summary>A heading (or none) and a card with the rows of these VPNs.</summary>
    private void Group(string? heading, List<VpnInfo> vpns)
    {
        if (heading is not null)
        {
            _rows.Children.Add(new TextBlock
            {
                Text = heading,
                FontSize = 12,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Margin = new Thickness(14, _lastCard is null ? 0 : 4, 14, 6),
            });
        }
        var rows = new StackPanel();
        _lastCard = rows;
        // From edge to edge: no corners, no sides, only the lines above and below (owner, 0.51).
        var card = FormLook.Card(rows);
        card.CornerRadius = new CornerRadius(0);
        card.BorderThickness = new Thickness(0, 1, 0, 1);
        _rows.Children.Add(card);
        foreach (var v in vpns) Add(v, rows);
    }

    /// <summary>The states of the rows there are; one Windows added meanwhile comes at the end.</summary>
    private void Update(List<VpnInfo> list)
    {
        if (_lastCard is null && list.Count > 0)
        {
            Build(list); // the panel said there were none
            return;
        }
        foreach (var v in list)
        {
            if (!_byName.TryGetValue(v.Name, out var row))
            {
                Add(v, _lastCard!);
                continue;
            }
            if (row.Busy) continue;
            row.State = v.State;
            Show(row);
        }
    }

    private void Add(VpnInfo v, StackPanel card)
    {
        var name = new TextBlock { Text = v.Name, TextWrapping = TextWrapping.Wrap };
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
        var word = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Style = FormLook.Styled("OrkSecondaryText") };
        var texts = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(name);
        texts.Children.Add(status);
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(texts);
        ToggleSwitch toggle;
        if (_cards)
        {
            // The knob only, "On" / "Off" before it (as the switches of the settings).
            toggle = FormLook.Settled(new ToggleSwitch { OnContent = "", OffContent = "", MinWidth = 0, Width = 40, VerticalAlignment = VerticalAlignment.Center });
            var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
            right.Children.Add(word);
            right.Children.Add(toggle);
            grid.ColumnSpacing = 10;
            Grid.SetColumn(right, 1);
            grid.Children.Add(right);
        }
        else
        {
            toggle = FormLook.Settled(new ToggleSwitch { OnContent = "", OffContent = "", MinWidth = 0, VerticalAlignment = VerticalAlignment.Top });
            grid.ColumnSpacing = 8;
            grid.Padding = new Thickness(14, 6, 6, 6);
            Grid.SetColumn(toggle, 1);
            grid.Children.Add(toggle);
        }
        var row = new Row { Name = v.Name, Switch = toggle, Word = word, Status = status, State = v.State };
        toggle.Toggled += (_, _) => _ = ToggledAsync(row);
        _byName[v.Name] = row;
        if (_cards) FormLook.AddRow(card, new Border { Child = grid, Padding = new Thickness(14, 8, 14, 8), MinHeight = 44 });
        else card.Children.Add(grid);
        Show(row);
    }

    /// <summary>The switch and the line under the name, as the row's state says.</summary>
    private static void Show(Row row)
    {
        row.Setting = true;
        row.Switch.IsOn = row.Busy ? row.Switch.IsOn : row.State != VpnState.Disconnected;
        row.Setting = false;
        row.Word.Text = row.Switch.IsOn ? L.T("Common_On") : L.T("Common_Off");
        string text;
        if (row.Error is { } error && row.State == VpnState.Disconnected && !row.Busy)
        {
            text = error; // a sentence of its own (Windows' error, no network…)
            row.Status.Foreground = Dialogs.ErrorBrush();
        }
        else
        {
            text = row.Busy ? (row.Switch.IsOn ? L.T("VpnPanel_Connecting") : L.T("VpnPanel_Disconnecting"))
                : row.State switch
                {
                    VpnState.Connected => L.T("VpnPanel_StateConnected"),
                    VpnState.Connecting => L.T("VpnPanel_Connecting"),
                    _ => "",
                };
            row.Status.ClearValue(TextBlock.ForegroundProperty);
            row.Status.Style = FormLook.Styled("OrkSecondaryText");
        }
        row.Status.Text = text;
        row.Status.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task ToggledAsync(Row row)
    {
        if (row.Setting) return;
        row.Error = null;
        if (row.Switch.IsOn)
        {
            var request = new object();
            row.Request = request;
            row.Busy = true;
            Show(row);
            var result = await _vpn.ConnectAsync(row.Name, request);
            if (!ReferenceEquals(row.Request, request)) return; // switched off meanwhile
            row.Request = null;
            row.Busy = false;
            row.Error = result.Error;
            row.State = result.Error is null && !result.Cancelled ? VpnState.Connected : VpnState.Disconnected;
            Log.Info($"vpn panel: {(result.Error is null ? "connected" : "not connected")}");
        }
        else
        {
            // Off while it was connecting: the request is called off, then it is taken down.
            if (row.Request is { } pending) _vpn.Cancel(pending);
            row.Request = null;
            row.Busy = true;
            Show(row);
            await _vpn.DisconnectAsync(row.Name);
            row.Busy = false;
            row.State = VpnState.Disconnected;
            Log.Info("vpn panel: disconnected");
        }
        Show(row);
        await RefreshAsync(false);
        await _window.RefreshVpnButtonAsync();
    }
}
