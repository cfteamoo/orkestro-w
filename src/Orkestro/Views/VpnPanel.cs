using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Orkestro.Core.Vpn;
using Orkestro.Services;
using TreeOps = Orkestro.Core.Model.Tree;

namespace Orkestro.Views;

/// <summary>
/// The VPN panel (the VPN button on the tab bar): every VPN of Windows (Settings → Network → VPN),
/// the connected ones first, each with a switch. On: it connects (the sign-in Windows keeps for it,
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
            Width = 330,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(0, 6, 0, 6),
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
            _rows.Children.Add(Header(L.T("VpnPanel_Connected")));
            foreach (var v in up) Add(v);
        }
        if (down.Count > 0)
        {
            _rows.Children.Add(Header(L.T("VpnPanel_All")));
            foreach (var v in down) Add(v);
        }
    }

    /// <summary>The states of the rows there are; one Windows added meanwhile comes at the end.</summary>
    private void Update(List<VpnInfo> list)
    {
        foreach (var v in list)
        {
            if (!_byName.TryGetValue(v.Name, out var row))
            {
                Add(v);
                continue;
            }
            if (row.Busy) continue;
            row.State = v.State;
            Show(row);
        }
    }

    private static TextBlock Header(string text) => new()
    {
        Text = text,
        Margin = new Thickness(14, 8, 14, 2),
        Style = FormLook.Styled("OrkSecondaryText"),
        FontSize = 12,
    };

    private void Add(VpnInfo v)
    {
        var name = new TextBlock { Text = v.Name, TextWrapping = TextWrapping.Wrap };
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
        var toggle = new ToggleSwitch { OnContent = "", OffContent = "", MinWidth = 0, VerticalAlignment = VerticalAlignment.Top };
        var texts = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(name);
        texts.Children.Add(status);
        var grid = new Grid { Padding = new Thickness(14, 6, 6, 6), ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(texts);
        Grid.SetColumn(toggle, 1);
        grid.Children.Add(toggle);
        var row = new Row { Name = v.Name, Switch = toggle, Status = status, State = v.State };
        toggle.Toggled += (_, _) => _ = ToggledAsync(row);
        _byName[v.Name] = row;
        _rows.Children.Add(grid);
        Show(row);
    }

    /// <summary>The switch and the line under the name, as the row's state says.</summary>
    private static void Show(Row row)
    {
        row.Setting = true;
        row.Switch.IsOn = row.Busy ? row.Switch.IsOn : row.State != VpnState.Disconnected;
        row.Setting = false;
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
