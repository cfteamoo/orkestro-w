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
            Header = new TabHeader(title),
            IconSource = new FontIconSource { Glyph = glyph },
            Tag = content,
        };
        ToolTipService.SetToolTip(tab, title);
        // Right-click on a tab: reconnect, close, close the others; Ctrl+Alt+Del for Remote Desktop.
        tab.RightTapped += (_, e) =>
        {
            e.Handled = true;
            TabMenu(content).ShowAt(tab, e.GetPosition(tab));
        };
        if (content is UIElement view)
        {
            view.Visibility = Visibility.Collapsed;
            SessionHost.Children.Add(view);
        }
        Tabs.TabItems.Add(tab);
        Tabs.SelectedItem = tab;
        UpdateEmptyState();
        UpdateTabTitles();
    }

    /// <summary>The settings window (one; a second call brings it forward).</summary>
    public void OpenSettings()
    {
        if (!_store.IsOpen) return;
        var existing = ToolWindow.Open.OfType<SettingsWindow>().FirstOrDefault();
        if (existing is not null)
        {
            existing.Activate();
            return;
        }
        new SettingsWindow(this).ShowWindow();
    }

    /// <summary>The settings window shows the file as it is now (after the file was read again).</summary>
    private void RefreshSettingsTab()
    {
        foreach (var w in ToolWindow.Open.OfType<SettingsWindow>()) w.View.Refresh();
    }

    /// <summary>Close the settings and connection windows (locking, closing the program).</summary>
    private static void CloseToolWindows()
    {
        foreach (var w in ToolWindow.Open.ToList()) w.CloseWindow();
    }

    /// <summary>
    /// Tab titles follow renamed connections; the company (the connection's folder) is shown small
    /// at the top as Settings → Appearance → Tabs says; text is white on a dark tab bar.
    /// </summary>
    private void UpdateTabTitles()
    {
        var tabs = Tabs.TabItems.OfType<TabViewItem>().ToList();
        var mode = _store.IsOpen ? Settings.TabCompanyMode : "never";
        var plain = !_store.IsOpen || Settings.TabCompanyPlain;
        var width = _store.IsOpen ? Look.CompanyWidth(Settings.TabCompanyWidth) : null;
        string TitleOf(TabViewItem t) =>
            t.Tag is ITabContent { NodeId: { } id } && FindNode(id) is { Name.Length: > 0 } n ? n.Name : (t.Header as TabHeader)?.Title.Text ?? "";
        Node? FolderOf(TabViewItem t) =>
            t.Tag is ITabContent { NodeId: { } id } && FindNode(id) is { ParentId: { } p } && FindNode(p) is { IsFolder: true } f ? f : null;
        foreach (var t in tabs)
        {
            if (t.Header is not TabHeader h) continue;
            var title = TitleOf(t);
            var folder = FolderOf(t);
            var key = title.Trim().ToLowerInvariant();
            var show = folder is not null && mode != "never" && (mode == "always" ||
                tabs.Any(o => o != t && TitleOf(o).Trim().ToLowerInvariant() == key && FolderOf(o)?.Id != folder.Id));
            var company = show ? (plain ? Look.PlainName(folder!.Name) : folder!.Name) : "";
            h.Set(title, company, width, ReferenceEquals(t, Tabs.SelectedItem) ? null : _tabText);
            ToolTipService.SetToolTip(t, company.Length > 0 ? $"{title} — {company}" : title);
        }
    }

    /// <summary>A tab's title, with the company small above it when there is one.</summary>
    private sealed partial class TabHeader : StackPanel
    {
        public TabHeader(string title)
        {
            Title.Text = title;
            Company.Visibility = Visibility.Collapsed;
            Children.Add(Company);
            Children.Add(Title);
            VerticalAlignment = VerticalAlignment.Center;
        }

        public TextBlock Company { get; } = new()
        {
            FontSize = 10,
            Opacity = 0.7,
            TextTrimming = TextTrimming.CharacterEllipsis,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, -2, 0, -2),
        };

        public TextBlock Title { get; } = new() { TextTrimming = TextTrimming.CharacterEllipsis };

        public void Set(string title, string company, double? companyWidth, Microsoft.UI.Xaml.Media.Brush? text)
        {
            Title.Text = title;
            Company.Text = company;
            Company.Visibility = company.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            Company.MaxWidth = companyWidth ?? double.PositiveInfinity;
            if (text is null)
            {
                Title.ClearValue(TextBlock.ForegroundProperty);
                Company.ClearValue(TextBlock.ForegroundProperty);
            }
            else
            {
                Title.Foreground = text;
                Company.Foreground = text;
            }
        }
    }

    private MenuFlyout TabMenu(ITabContent content)
    {
        var menu = new MenuFlyout { ShouldConstrainToRootBounds = false };
        MenuFlyoutItem Add(string text, string glyph, Action click, bool enabled = true)
        {
            var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph }, IsEnabled = enabled };
            item.Click += (_, _) => click();
            menu.Items.Add(item);
            return item;
        }
        if (content is RdpSessionView rdp)
        {
            Add(L.T("Tab_SendCad"), "\uE785", rdp.SendCtrlAltDel, rdp.IsConnected);
            menu.Items.Add(new MenuFlyoutSeparator());
        }
        if (content.NodeId is not null) Add(L.T("Session_Reconnect"), "\uE72C", content.Reconnect);
        Add(L.T("Tab_Close"), "\uE711", () => CloseTab(content));
        var others = Tabs.TabItems.OfType<TabViewItem>().Select(t => t.Tag).OfType<ITabContent>().Where(c => !ReferenceEquals(c, content)).ToList();
        Add(L.T("Tab_CloseOthers"), "", () =>
        {
            foreach (var c in others) CloseTab(c);
        }, others.Count > 0);
        return Menus.Prepare(menu);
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
        UpdateTabTitles();
    }

    /// <summary>Show, hide and place the Remote Desktop windows (the selected one last: it goes on top).</summary>
    public void UpdateNativeViews()
    {
        var tabs = Tabs.TabItems.OfType<TabViewItem>().ToList();
        foreach (var t in tabs.Where(t => !ReferenceEquals(t, Tabs.SelectedItem)).Append(Tabs.SelectedItem as TabViewItem))
        {
            if (t?.Tag is ITabContent c) c.UpdateNative();
        }
        // The selected session went to the top: the settings and connection windows go back above it.
        foreach (var w in ToolWindow.Open) w.RaiseAboveSessions();
    }

    /// <summary>Is a Remote Desktop tab the selected one (the other sessions' windows wait behind it)?</summary>
    public bool RdpTabSelected => Tabs.SelectedItem is TabViewItem { Tag: RdpSessionView };

    /// <summary>The sessions' area in the window's client area, in physical pixels.</summary>
    public (int X, int Y, int W, int H)? SessionBounds()
    {
        if (SessionHost.XamlRoot is not { } root || SessionHost.ActualWidth < 2 || SessionHost.ActualHeight < 2) return null;
        var scale = root.RasterizationScale;
        var p = SessionHost.TransformToVisual(null).TransformPoint(new Windows.Foundation.Point(0, 0));
        return ((int)Math.Round(p.X * scale), (int)Math.Round(p.Y * scale),
            (int)Math.Round(SessionHost.ActualWidth * scale), (int)Math.Round(SessionHost.ActualHeight * scale));
    }

    public bool IsLocked => _locked || _store.Status == VaultStatus.Locked;
}
