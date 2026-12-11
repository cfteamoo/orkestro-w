using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Orkestro.Core.Vpn;
using Orkestro.Services;
using Orkestro.Views;

namespace Orkestro;

/// <summary>
/// The VPN button on the tab bar (Settings → VPN → Show on the tab bar), refreshed every few
/// seconds: its icon alone when no VPN is up, the name of the one that is, or "Several VPNs". A
/// click opens the VPN panel (Views/VpnPanel.cs): every VPN of Windows with a switch.
/// </summary>
public sealed partial class MainWindow
{
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _vpnTimer;
    private bool _vpnRefreshing;
    private VpnPanel? _vpnPanel;

    public VpnController Vpn => _vpn ??= CreateVpn();

    private VpnController? _vpn;

    private VpnController CreateVpn()
    {
        var c = new VpnController(this);
        c.Changed += () => _ = RefreshVpnAsync();
        return c;
    }

    /// <summary>Start watching the VPNs (after unlocking).</summary>
    private void StartVpnWatch()
    {
        if (_vpnTimer is null)
        {
            _vpnTimer = DispatcherQueue.CreateTimer();
            _vpnTimer.Interval = TimeSpan.FromSeconds(5);
            _vpnTimer.Tick += (_, _) => _ = RefreshVpnAsync();
        }
        _vpnTimer.Start();
        _ = RefreshVpnAsync();
    }

    private async Task RefreshVpnAsync()
    {
        if (_vpnRefreshing) return;
        _vpnRefreshing = true;
        try
        {
            var show = _store.IsOpen && !_locked && Settings.VpnShowInTabBar;
            var up = show ? (await Vpn.ListAsync()).Where(v => v.State != VpnState.Disconnected).Select(v => v.Name).ToList() : [];
            VpnButton.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            VpnText.Text = up.Count switch
            {
                0 => "",
                1 => up[0],
                _ => L.T("Vpn_Several"),
            };
            VpnText.Visibility = up.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            // The shield alone stands in the middle of the button; with a name, the text's line keeps it as high.
            VpnButton.Padding = up.Count > 0 ? new Thickness(8, 3, 10, 4) : new Thickness(8, 4, 8, 4);
            ToolTipService.SetToolTip(VpnButton, up.Count > 0 ? string.Join("\n", up) : L.T("Vpn_ButtonTip"));
        }
        finally
        {
            _vpnRefreshing = false;
        }
    }

    /// <summary>The VPN panel's colour: a shade of the tab bar's (Look.PanelColor); null: Windows' own.</summary>
    public Windows.UI.Color? VpnPanelColor()
    {
        if (!_store.IsOpen) return null;
        var hex = Orkestro.Core.Model.Look.VpnPanelColor(Settings.VpnPanelColor, Settings.VpnPanelCustomColor,
            Settings.TabBarColor, Settings.TabBarCustomColor, Root.ActualTheme == ElementTheme.Dark);
        return hex is null ? null : Hex(hex);
    }

    /// <summary>For the VPN panel: after a switch.</summary>
    public Task RefreshVpnButtonAsync() => RefreshVpnAsync();

    private void VpnButton_Click(object sender, RoutedEventArgs e)
    {
        _vpnPanel ??= new VpnPanel(this, Vpn);
        _ = _vpnPanel.ShowAsync(VpnButton, Root, TopRow.ActualHeight, VpnPanelRoom(TopRow.ActualHeight + VpnPanel.Gap));
    }

    /// <summary>
    /// How tall the VPN panel may be from <paramref name="top"/> (in the window) down: to the bottom of
    /// the window or of the screen without the taskbar, whichever comes first. A window that goes under
    /// the taskbar or off the screen made the panel taller than the room under its button, and Windows
    /// moved it up, away from the button (0.32–0.36).
    /// </summary>
    private double VpnPanelRoom(double top)
    {
        var fallback = Root.ActualHeight - top - 8;
        try
        {
            var scale = Root.XamlRoot?.RasterizationScale ?? 1;
            var origin = new NativePoint();
            if (!ClientToScreen(Hwnd, ref origin)) return fallback;
            var work = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
            var windowBottom = origin.Y + Root.ActualHeight * scale;
            var bottom = Math.Min(windowBottom, work.Y + work.Height);
            var room = (bottom - (origin.Y + top * scale)) / scale - 8;
            Log.Info($"vpn panel: room {room:0} (window bottom {windowBottom:0}, work area bottom {work.Y + work.Height}, scale {scale:0.##})");
            return room;
        }
        catch (Exception e)
        {
            Log.Error("vpn panel room", e);
            return fallback;
        }
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr hwnd, ref NativePoint point);
}
