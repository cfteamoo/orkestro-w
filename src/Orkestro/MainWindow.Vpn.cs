using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Orkestro.Core.Vpn;
using Orkestro.Services;
using Orkestro.Views;

namespace Orkestro;

/// <summary>The connected VPNs on the tab bar (Settings → VPN), refreshed every few seconds.</summary>
public sealed partial class MainWindow
{
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _vpnTimer;
    private List<string> _vpnUp = [];
    private bool _vpnRefreshing;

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
            _vpnUp = up;
            VpnButton.Visibility = up.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            VpnText.Text = up.Count > 0 ? L.F("Vpn_TabBar", string.Join(", ", up)) : "";
            ToolTipService.SetToolTip(VpnButton, VpnText.Text);
        }
        finally
        {
            _vpnRefreshing = false;
        }
    }

    private void VpnButton_Click(object sender, RoutedEventArgs e)
    {
        var menu = new MenuFlyout();
        foreach (var name in _vpnUp)
        {
            var n = name;
            menu.Items.Add(Item(L.F("Vpn_Disconnect", n), "", () => _ = DisconnectVpnAsync(n)));
        }
        if (menu.Items.Count > 0) ShowMenu(menu, VpnButton);
    }

    private async Task DisconnectVpnAsync(string name)
    {
        await Vpn.DisconnectAsync(name);
        await RefreshVpnAsync();
    }
}
