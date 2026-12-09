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
        var hex = Orkestro.Core.Model.Look.PanelColor(Settings.TabBarColor, Settings.TabBarCustomColor, Root.ActualTheme == ElementTheme.Dark);
        return hex is null ? null : Hex(hex);
    }

    /// <summary>For the VPN panel: after a switch.</summary>
    public Task RefreshVpnButtonAsync() => RefreshVpnAsync();

    private void VpnButton_Click(object sender, RoutedEventArgs e)
    {
        _vpnPanel ??= new VpnPanel(this, Vpn);
        _ = _vpnPanel.ShowAsync(VpnButton, Root, TopRow.ActualHeight);
    }
}
