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
        Tabs.TabItems.OfType<TabViewItem>().FirstOrDefault(t => t.Content is ITabContent c && c.NodeId == nodeId);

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
        var tab = new TabViewItem
        {
            Header = title,
            IconSource = new FontIconSource { Glyph = glyph },
            Content = content as UIElement,
        };
        ToolTipService.SetToolTip(tab, title);
        Tabs.TabItems.Add(tab);
        Tabs.SelectedItem = tab;
        UpdateEmptyState();
    }

    public void OpenSettingsTab()
    {
        var existing = Tabs.TabItems.OfType<TabViewItem>().FirstOrDefault(t => t.Content is SettingsView);
        if (existing is not null)
        {
            Tabs.SelectedItem = existing;
            return;
        }
        AddTab(L.T("Settings_Title"), "", new SettingsView(this));
    }

    /// <summary>The settings tab shows the file as it is now (after a reload or Orkestro Classic opening).</summary>
    private void RefreshSettingsTab()
    {
        foreach (var t in Tabs.TabItems.OfType<TabViewItem>())
        {
            if (t.Content is SettingsView s) s.Refresh();
        }
    }

    /// <summary>Tab titles follow renamed connections.</summary>
    private void UpdateTabTitles()
    {
        foreach (var t in Tabs.TabItems.OfType<TabViewItem>())
        {
            if (t.Content is ITabContent { NodeId: { } id } && FindNode(id) is { } node && node.Name.Length > 0 && (t.Header as string) != node.Name)
            {
                t.Header = node.Name;
                ToolTipService.SetToolTip(t, node.Name);
            }
        }
    }

    public void CloseTab(ITabContent content)
    {
        var tab = Tabs.TabItems.OfType<TabViewItem>().FirstOrDefault(t => ReferenceEquals(t.Content, content));
        if (tab is null) return;
        content.Close();
        Tabs.TabItems.Remove(tab);
        UpdateEmptyState();
        UpdateNativeViews();
    }

    private void CloseAllTabs()
    {
        foreach (var t in Tabs.TabItems.OfType<TabViewItem>().ToList())
        {
            if (t.Content is ITabContent c) c.Close();
        }
        Tabs.TabItems.Clear();
        UpdateEmptyState();
    }

    private void Tabs_TabCloseRequested(TabView sender, TabViewTabCloseRequestedEventArgs args)
    {
        if (args.Tab.Content is ITabContent c) CloseTab(c);
        else Tabs.TabItems.Remove(args.Tab);
    }

    private void Tabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        foreach (var t in Tabs.TabItems.OfType<TabViewItem>())
        {
            if (t.Content is ITabContent c) c.SetSelected(ReferenceEquals(t, Tabs.SelectedItem));
        }
        UpdateNativeViews();
    }

    /// <summary>Show, hide and place the Remote Desktop windows.</summary>
    public void UpdateNativeViews()
    {
        foreach (var t in Tabs.TabItems.OfType<TabViewItem>())
        {
            if (t.Content is ITabContent c) c.UpdateNative();
        }
    }

    public bool IsLocked => _locked || _store.Status == VaultStatus.Locked;
}
