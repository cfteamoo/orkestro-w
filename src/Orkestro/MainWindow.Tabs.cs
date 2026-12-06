using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Orkestro.Core.Model;
using Orkestro.Core.Vault;
using Orkestro.Views;

namespace Orkestro;

/// <summary>Tabs: sessions (RDP, SSH) and the settings.</summary>
public sealed partial class MainWindow
{
    private TabViewItem? FindTab(string nodeId) =>
        Tabs.TabItems.OfType<TabViewItem>().FirstOrDefault(t => t.Tag is ITabContent c && c.NodeId == nodeId);

    /// <summary>Open a connection: its tab if one is open already, or a new session.</summary>
    public void OpenConnection(string id, bool newSession = false)
    {
        if (FindNode(id) is not { IsConnection: true } node) return;
        if (!newSession && FindTab(id) is { } existing)
        {
            Tabs.SelectedItem = existing;
            return;
        }
        ITabContent? content = node.Kind switch
        {
            NodeKind.Rdp => new RdpSessionView(this, node.Id),
            NodeKind.Ssh => new SshSessionView(this, node.Id),
            _ => null,
        };
        if (content is null)
        {
            ShowStatus(L.T("Ftp_NotYet"), InfoBarSeverity.Informational);
            return;
        }
        AddTab(node.Name, node.Kind == NodeKind.Rdp ? "" : "", content);
    }

    private void AddTab(string title, string glyph, ITabContent content)
    {
        // The tab strip shows only the titles; sessions live in SessionHost, the whole area under it
        // (TabView's own content area sized them to their content: one line high).
        var tab = new TabViewItem
        {
            Header = title,
            IconSource = new FontIconSource { Glyph = glyph },
            Tag = content,
        };
        ToolTipService.SetToolTip(tab, title);
        if (content is RdpSessionView rdp)
        {
            // Right-click on a Remote Desktop tab: Ctrl+Alt+Del for the server.
            tab.RightTapped += (_, e) =>
            {
                e.Handled = true;
                var menu = new MenuFlyout { ShouldConstrainToRootBounds = false };
                var cad = new MenuFlyoutItem { Text = L.T("Tab_SendCad"), IsEnabled = rdp.IsConnected };
                cad.Click += (_, _) => rdp.SendCtrlAltDel();
                menu.Items.Add(cad);
                var close = new MenuFlyoutItem { Text = L.T("Session_Close") };
                close.Click += (_, _) => CloseTab(rdp);
                menu.Items.Add(close);
                menu.ShowAt(tab, e.GetPosition(tab));
            };
        }
        if (content is UIElement view)
        {
            view.Visibility = Visibility.Collapsed;
            SessionHost.Children.Add(view);
        }
        Tabs.TabItems.Add(tab);
        Tabs.SelectedItem = tab;
        UpdateEmptyState();
    }

    public void OpenSettingsTab()
    {
        var existing = Tabs.TabItems.OfType<TabViewItem>().FirstOrDefault(t => t.Tag is SettingsView);
        if (existing is not null)
        {
            Tabs.SelectedItem = existing;
            return;
        }
        AddTab(L.T("Settings_Title"), "", new SettingsView(this));
    }

    /// <summary>The settings tab shows the file as it is now (after the file was read again).</summary>
    private void RefreshSettingsTab()
    {
        foreach (var t in Tabs.TabItems.OfType<TabViewItem>())
        {
            if (t.Tag is SettingsView s) s.Refresh();
        }
    }

    /// <summary>Tab titles follow renamed connections.</summary>
    private void UpdateTabTitles()
    {
        foreach (var t in Tabs.TabItems.OfType<TabViewItem>())
        {
            if (t.Tag is ITabContent { NodeId: { } id } && FindNode(id) is { } node && node.Name.Length > 0 && (t.Header as string) != node.Name)
            {
                t.Header = node.Name;
                ToolTipService.SetToolTip(t, node.Name);
            }
        }
    }

    public void CloseTab(ITabContent content)
    {
        var tab = Tabs.TabItems.OfType<TabViewItem>().FirstOrDefault(t => ReferenceEquals(t.Tag, content));
        if (tab is null) return;
        content.Close();
        Tabs.TabItems.Remove(tab);
        if (content is UIElement view) SessionHost.Children.Remove(view);
        UpdateEmptyState();
        UpdateNativeViews();
    }

    private void CloseAllTabs()
    {
        foreach (var t in Tabs.TabItems.OfType<TabViewItem>().ToList())
        {
            if (t.Tag is ITabContent c) c.Close();
        }
        Tabs.TabItems.Clear();
        SessionHost.Children.Clear();
        UpdateEmptyState();
    }

    private void Tabs_TabCloseRequested(TabView sender, TabViewTabCloseRequestedEventArgs args)
    {
        if (args.Tab.Tag is ITabContent c) CloseTab(c);
        else Tabs.TabItems.Remove(args.Tab);
    }

    private void Tabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        foreach (var t in Tabs.TabItems.OfType<TabViewItem>())
        {
            if (t.Tag is not ITabContent c) continue;
            var selected = ReferenceEquals(t, Tabs.SelectedItem);
            // Only the selected session shows; the others stay as they are, hidden.
            if (c is UIElement view) view.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
            c.SetSelected(selected);
        }
        UpdateNativeViews();
    }

    /// <summary>Show, hide and place the Remote Desktop windows.</summary>
    public void UpdateNativeViews()
    {
        foreach (var t in Tabs.TabItems.OfType<TabViewItem>())
        {
            if (t.Tag is ITabContent c) c.UpdateNative();
        }
    }

    public bool IsLocked => _locked || _store.Status == VaultStatus.Locked;
}
