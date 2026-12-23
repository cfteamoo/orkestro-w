using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Orkestro.Core.Model;
using Orkestro.Core.Vault;
using Orkestro.Services;
using Orkestro.Views;

namespace Orkestro;

/// <summary>Tabs: sessions (RDP, SSH) and the settings.</summary>
public sealed partial class MainWindow
{
    private TabViewItem? FindTab(string nodeId) =>
        Tabs.TabItems.OfType<TabViewItem>().FirstOrDefault(t => t.Tag is ITabContent c && c.NodeId == nodeId);

    /// <summary>
    /// A tab of the connection of its own kind (an SSH connection's terminal, not its SFTP tab), signed in
    /// as saved: a "Connect as…" tab is someone else's session, never the one "Connect" goes to.
    /// </summary>
    private TabViewItem? FindTab(string nodeId, NodeKind kind) =>
        Tabs.TabItems.OfType<TabViewItem>().FirstOrDefault(t => t.Tag is ITabContent { SignIn: null } c && c.NodeId == nodeId && kind switch
        {
            NodeKind.Rdp => c is RdpSessionView,
            NodeKind.Ssh => c is SshSessionView,
            _ => c is FilesSessionView,
        });

    /// <summary>
    /// Open a connection: its tab if one is open already, or a new session. asOther ("Connect as…"):
    /// always a new tab, signed in with what is typed for it (<see cref="TypedSignIn"/>).
    /// </summary>
    public void OpenConnection(string id, bool newSession = false, bool asOther = false)
    {
        if (FindNode(id) is not { IsConnection: true } node) return;
        if (!newSession && !asOther && FindTab(id, node.Kind ?? NodeKind.Ftp) is { } existing)
        {
            Tabs.SelectedItem = existing;
            // Its session has ended ("Session ended" on the tab): connect as its button would (owner, 0.61).
            if (existing.Tag is ITabContent { IsLive: false } ended)
            {
                Log.Info("tree: double click on a server whose session has ended, its end screen's button");
                ended.Resume();
            }
            // Its tab may be the shown one already, and the double click left the keyboard in the list.
            else if (existing.Tag is SshSessionView terminal) terminal.SetSelected(true);
            return;
        }
        var signIn = asOther ? new TypedSignIn() : null;
        ITabContent? content = node.Kind switch
        {
            NodeKind.Rdp => new RdpSessionView(this, node.Id, signIn),
            NodeKind.Ssh => new SshSessionView(this, node.Id, null, signIn),
            NodeKind.Ftp => new FilesSessionView(this, node.Id, signIn),
            _ => null,
        };
        if (asOther) Log.Info($"connect as: {node.Kind} tab, sign-in to be typed");
        if (content is null) return;
        AddTab(node.Name, TabIcon(node.Kind, ConnectionIcons.IsSftp(node)), content);
    }

    private void AddTab(string title, IconSource icon, ITabContent content)
    {
        // The tab strip shows only the titles; sessions live in SessionHost, the whole area under it
        // (TabView's own content area sized them to their content: one line high).
        var tab = new TabViewItem
        {
            Header = new TabHeader(title),
            IconSource = icon,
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
        content.LiveChanged += UpdateLiveTree;
        content.LiveChanged += UpdateTabTitles; // an ended session's tab turns grey
        UpdateEmptyState();
        UpdateTabTitles();
        UpdateLiveTree();
    }

    /// <summary>Orkestro's own icon font (ConnectionIcons), as in the list.</summary>
    private static IconSource TabIcon(NodeKind? kind, bool sftp) => ConnectionIcons.TabIcon(ConnectionIcons.GlyphFor(kind, sftp));

    /// <summary>
    /// An SSH connection's "Open SFTP": its file tab (the one open, or a new one). From a "Connect as…" tab
    /// (signIn), the files of the same user: that user's file tab, or a new one with the same sign-in.
    /// </summary>
    public void OpenSftp(string nodeId, TypedSignIn? signIn = null)
    {
        if (FindNode(nodeId) is not { Kind: NodeKind.Ssh } node) return;
        TabViewItem? existing;
        if (signIn is null) existing = FindTab(nodeId, NodeKind.Ftp);
        else
        {
            var user = signIn.IsTyped ? signIn.User : null;
            existing = user is null ? null : Tabs.TabItems.OfType<TabViewItem>().FirstOrDefault(t =>
                t.Tag is FilesSessionView { SignIn: { IsTyped: true } own } f && f.NodeId == nodeId && own.User == user);
        }
        if (existing is not null)
        {
            Tabs.SelectedItem = existing;
            return;
        }
        AddTab(node.Name, TabIcon(NodeKind.Ftp, sftp: true), new FilesSessionView(this, node.Id, signIn?.Copy()));
    }

    /// <summary>
    /// A file tab's "Open in terminal": an SSH session of the same server, in that folder (from a "Connect
    /// as…" tab, with the same sign-in).
    /// </summary>
    public void OpenTerminal(string nodeId, string dir, TypedSignIn? signIn = null)
    {
        if (FindNode(nodeId) is not { IsConnection: true } node) return;
        AddTab(node.Name, TabIcon(NodeKind.Ssh, sftp: false), new SshSessionView(this, node.Id, dir, signIn?.Copy()));
    }

    /// <summary>A "Connect as…" tab's sign-in was typed: its title gets the user name.</summary>
    public void SignInTyped() => UpdateTabTitles();

    /// <summary>
    /// The servers whose sessions are open or being opened show as connected in the list (bold,
    /// a green icon), as in Orkestro Classic; an ended or failed session does not.
    /// </summary>
    private void UpdateLiveTree()
    {
        var live = Tabs.TabItems.OfType<TabViewItem>().Select(t => t.Tag).OfType<ITabContent>()
            .Where(c => c.IsLive && c.NodeId is not null).Select(c => c.NodeId!).ToHashSet();
        void Each(IEnumerable<TreeItem> rows)
        {
            foreach (var row in rows)
            {
                row.IsLive = !row.IsFolder && live.Contains(row.Id);
                Each(row.Children);
            }
        }
        Each(_rootItems);
        foreach (var row in _results) row.IsLive = !row.IsFolder && live.Contains(row.Id);
    }

    /// <summary>
    /// The list follows the tabs (as in Orkestro Classic): the selected session's server is
    /// selected, the folders above it opened, its row brought into view. Not while a name is typed.
    /// </summary>
    private void RevealSelectedTab()
    {
        if (!_store.IsOpen || _store.Status != VaultStatus.Unlocked) return;
        if (Tabs.SelectedItem is not TabViewItem { Tag: ITabContent { NodeId: { } id } }) return;
        if (AnyRenaming(_rootItems) || FindNode(id) is null) return;
        RevealInTree(id);
        BringRowIntoView(id, 3);
    }

    /// <summary>
    /// The rows of a folder just opened are drawn a frame or two later (a folder inside it, later
    /// again): each try opens and selects what is drawn by then, until the row is there to scroll to.
    /// </summary>
    private void BringRowIntoView(string id, int tries)
    {
        Frames.After(2, () =>
        {
            if (FindItem(_rootItems, id) is not { } item || AnyRenaming(_rootItems)) return;
            if (ConnectionTree.ContainerFromItem(item) is UIElement row)
            {
                if (!ReferenceEquals(ConnectionTree.SelectedItem, item)) Select(item);
                row.StartBringIntoView();
            }
            else if (tries > 1)
            {
                RevealInTree(id);
                BringRowIntoView(id, tries - 1);
            }
        });
    }

    private static bool AnyRenaming(IEnumerable<TreeItem> rows) => rows.Any(r => r.IsRenaming || AnyRenaming(r.Children));

    /// <summary>The settings, drawn as a window inside this one.</summary>
    public void OpenSettings()
    {
        if (!_store.IsOpen || _sheet is SettingsSheet) return;
        ShowSheet(new SettingsSheet(this));
    }

    /// <summary>Settings → Appearance → Interface changed: the settings window again in the new sizes, on Appearance.</summary>
    public void ReopenSettingsOnAppearance()
    {
        if (_sheet is not SettingsSheet old) return;
        CloseSheet(old);
        var settings = new SettingsSheet(this);
        settings.View.ShowAppearance();
        ShowSheet(settings);
    }

    /// <summary>The settings show the file as it is now (after the file was read again).</summary>
    private void RefreshSettingsTab()
    {
        if (_sheet is SettingsSheet s) s.View.Refresh();
    }

    /// <summary>Close the settings or connection window (locking, closing the program).</summary>
    private void CloseSheets()
    {
        if (_sheet is not null) CloseSheet(_sheet);
    }

    private Sheet? _sheet;

    /// <summary>
    /// Show a window drawn inside this one (settings, connection properties), in the middle over a
    /// darkened window; the Remote Desktop sessions hide behind their pictures meanwhile, as for a
    /// dialog. One at a time: false when another is open.
    /// </summary>
    public bool ShowSheet(Sheet sheet)
    {
        if (_sheet is not null) return false;
        _sheet = sheet;
        BeginOverlay();
        SheetFrame.Child = sheet;
        PlaceSheet();
        ApplySheetColors();
        SheetLayer.Visibility = Visibility.Visible;
        // After a menu it was chosen in has closed (closing, it puts the focus back into the list).
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (ReferenceEquals(_sheet, sheet)) sheet.OnShown();
        });
        return true;
    }

    public void CloseSheet(Sheet sheet)
    {
        if (!ReferenceEquals(_sheet, sheet)) return;
        _sheet = null;
        SheetLayer.Visibility = Visibility.Collapsed;
        SheetFrame.Child = null;
        EndOverlay();
        sheet.NotifyClosed();
    }

    /// <summary>The size the window asks for, smaller when the main window is small.</summary>
    private void PlaceSheet()
    {
        if (_sheet is null) return;
        var w = Root.ActualWidth > 0 ? Root.ActualWidth : 1200;
        var h = Root.ActualHeight > 0 ? Root.ActualHeight : 800;
        SheetFrame.Width = Math.Max(320, Math.Min(_sheet.SheetWidth, w - 48));
        SheetFrame.Height = Math.Max(200, Math.Min(_sheet.SheetHeight, h - 48));
    }

    private void ApplySheetColors()
    {
        var dark = Root.ActualTheme == ElementTheme.Dark;
        SheetFrame.Background = new SolidColorBrush(dark ? Windows.UI.Color.FromArgb(0xff, 0x20, 0x20, 0x20) : Windows.UI.Color.FromArgb(0xff, 0xf3, 0xf3, 0xf3));
        SheetFrame.BorderBrush = new SolidColorBrush(dark ? Windows.UI.Color.FromArgb(0xff, 0x40, 0x40, 0x40) : Windows.UI.Color.FromArgb(0xff, 0xc8, 0xc8, 0xc8));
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
        // A "Connect as…" tab: "name (user)" (owner, 0.45), once the user name is typed.
        string TitleOf(TabViewItem t) =>
            t.Tag is ITabContent { NodeId: { } id } c && FindNode(id) is { Name.Length: > 0 } n
                ? c.SignIn is { IsTyped: true, User.Length: > 0 } s ? L.F("Tab_TitleAs", n.Name, s.User) : n.Name
                : (t.Header as TabHeader)?.Title.Text ?? "";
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
            // An ended session (owner, 0.61): its title and icon grey, as anything not working is in Windows; the × as it is.
            var ended = t.Tag is ITabContent { IsLive: false };
            h.Set(title, company, width, ended ? _tabEnded : ReferenceEquals(t, Tabs.SelectedItem) ? null : _tabText);
            // WinUI draws a tab's icon once, from its IconSource, copying the colour then (0.62: setting the colour
            // later did not reach the icon): a new IconSource with the colour, so WinUI draws the icon again.
            var want = ended ? _tabEnded : null;
            if (t.IconSource is FontIconSource icon && !ReferenceEquals(icon.Foreground, want))
            {
                var redrawn = new FontIconSource { Glyph = icon.Glyph, FontFamily = icon.FontFamily, FontSize = icon.FontSize };
                if (want is not null) redrawn.Foreground = want;
                t.IconSource = redrawn;
            }
            ToolTipService.SetToolTip(t, company.Length > 0 ? $"{title} — {company}" : title);
        }
        QueueTabFit(); // titles changed: they may fit now, or not
    }

    /// <summary>A tab's title, with the company small above it when there is one.</summary>
    internal sealed partial class TabHeader : StackPanel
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

        /// <summary>
        /// How wide the title (and the company over it) is uncut, in the tab's own font — bold when the tab is
        /// selected (0.60: the longest titles are cut first when the tabs do not fit).
        /// </summary>
        public double NaturalWidth(TextBlock measure, bool selected)
        {
            double Width(TextBlock text)
            {
                measure.Text = text.Text;
                measure.FontFamily = text.FontFamily;
                measure.FontSize = text.FontSize;
                // WinUI makes the selected tab's text semibold.
                measure.FontWeight = selected ? Microsoft.UI.Text.FontWeights.SemiBold : text.FontWeight;
                measure.FontStyle = text.FontStyle;
                measure.CharacterSpacing = text.CharacterSpacing;
                measure.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
                return measure.DesiredSize.Width;
            }
            var width = Width(Title);
            if (Company.Visibility == Visibility.Visible) width = Math.Max(width, Math.Min(Width(Company), Company.MaxWidth));
            return Math.Ceiling(width) + 1;
        }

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

    /// <summary>
    /// A tab's menu, in Orkestro X's order (owner, 0.44): the sign-in to copy, Edit…, then what the session does
    /// (Reconnect; RDP: Ctrl+Alt+Del; SSH: Open SFTP), then RDP's connection details and Close.
    /// </summary>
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
        // What is about the session only (1.15, as in Orkestro X 1.1): copying and Edit… are in the tree's menu.
        var node = content.NodeId is { } id ? FindNode(id) : null;
        if (content.NodeId is not null) Add(L.T("Session_Reconnect"), "\uE72C", content.Reconnect);
        if (content is RdpSessionView rdp) Add(L.T("Tab_SendCad"), "\uE785", () => rdp.SendCtrlAltDel(menu), rdp.IsConnected);
        if (content is SshSessionView && node is not null) menu.Items.Add(Drawn(L.T("Tree_OpenSftp"), ConnectionIcons.Sftp, () => OpenSftp(node.Id, content.SignIn)));
        menu.Items.Add(new MenuFlyoutSeparator());
        if (content is RdpSessionView info) Add(L.T("Tab_Info"), "\uE946", () => _ = info.ShowInfoAsync());
        Add(L.T("Tab_Close"), "\uE711", () => _ = UserClosesTabAsync(content));
        WithoutIcons(menu.Items);
        return Menus.Prepare(menu);
    }

    /// <summary>
    /// The user closes a tab. A file tab with transfers under way, or with edits that are not on the server or may
    /// still be made, asks first (1.16): they were lost without a word.
    /// </summary>
    private async Task UserClosesTabAsync(ITabContent content)
    {
        if (content is FilesSessionView files && files.Unfinished() is { } unfinished)
        {
            if (_askingToCloseTab) return;
            _askingToCloseTab = true;
            try
            {
                if (!await Dialogs.ConfirmAsync(L.F("Files_CloseTitle", FindNode(content.NodeId)?.Name ?? ""), unfinished, L.T("Common_Close"))) return;
            }
            finally
            {
                _askingToCloseTab = false;
            }
        }
        CloseTab(content);
    }

    private bool _askingToCloseTab;

    /// <summary>What closing every tab would cut short or lose (the file tabs'); null: nothing.</summary>
    public string? UnfinishedFiles()
    {
        var all = Tabs.TabItems.OfType<TabViewItem>().Select(t => (t.Tag as FilesSessionView)?.Unfinished()).OfType<string>().ToList();
        return all.Count > 0 ? string.Join("\n\n", all) : null;
    }

    public void CloseTab(ITabContent content)
    {
        var tab = Tabs.TabItems.OfType<TabViewItem>().FirstOrDefault(t => ReferenceEquals(t.Tag, content));
        if (tab is null) return;
        // What comes instead (the next tab, or the empty window) is drawn first; the session itself
        // (its Remote Desktop window, its terminal) ends a few frames later. Ending it at once showed,
        // for a moment, what had been under it.
        Tabs.TabItems.Remove(tab);
        // A terminal gives the keyboard to the tab shown instead before it goes, as when another tab is chosen
        // (0.66): removed with the keyboard, the keyboard was nowhere for a moment (version for the flicker on closing).
        var hadKeyboard = content is SshSessionView { HasKeyboard: true };
        if (content is SshSessionView terminal) terminal.SetShown(false);
        ActiveLook.Watch("closing a tab");
        // No longer the shown tab: its Remote Desktop window leaves the screen once what comes instead
        // is drawn (it stayed on it until the session ended, over the tab shown instead).
        content.SetSelected(false);
        content.LiveChanged -= UpdateLiveTree;
        content.LiveChanged -= UpdateTabTitles;
        // A terminal is only transparent for now and leaves the window with its end, below (1.17-beta3). Taken out,
        // WebView2 drops its picture at once, and the plain light grey WinUI keeps under it showed until WinUI
        // drew the next tab: a white flash of the whole area, on some closings.
        var view = content as UIElement;
        if (view is not null and not SshSessionView) SessionHost.Children.Remove(view);
        UpdateEmptyState();
        UpdateNativeViews();
        UpdateLiveTree();
        UpdateTaskbarProgress();
        Log.Info($"tab closed: {content.GetType().Name}{(hadKeyboard ? " (it had the keyboard)" : "")}, {Tabs.TabItems.Count} left");
        Frames.After(3, () =>
        {
            // Does nothing for a view that is out already.
            if (view is not null) SessionHost.Children.Remove(view);
            content.Close();
            Log.Info("tab closed: session ended");
        });
    }

    /// <summary>The file transfers of every tab on the taskbar button.</summary>
    public void UpdateTaskbarProgress()
    {
        if (_closed) return;
        long done = 0, total = 0;
        var active = false;
        var unknown = false;
        foreach (var tab in Tabs.TabItems.OfType<TabViewItem>())
        {
            if (tab.Tag is not FilesSessionView files) continue;
            var p = files.TransferProgress();
            if (!p.Active) continue;
            active = true;
            if (p.Total < 0) unknown = true;
            else
            {
                done += p.Done;
                total += p.Total;
            }
        }
        Taskbar.Show(Hwnd, done, unknown && total == 0 ? 0 : total, active);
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
        UpdateTaskbarProgress();
    }

    /// <summary>
    /// The shown terminal's own tab clicked: the keyboard goes back to the terminal, as when another tab is chosen
    /// (1.17-beta4; it stayed on the tab).
    /// </summary>
    private void Tabs_Tapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e)
    {
        var at = e.OriginalSource as DependencyObject;
        while (at is not null and not TabViewItem) at = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(at);
        if (at is TabViewItem { Tag: SshSessionView terminal } && ReferenceEquals(at, Tabs.SelectedItem)) terminal.SetSelected(true);
    }

    private void Tabs_TabCloseRequested(TabView sender, TabViewTabCloseRequestedEventArgs args)
    {
        if (args.Tab.Tag is ITabContent c) _ = UserClosesTabAsync(c);
        else Tabs.TabItems.Remove(args.Tab);
    }

    private void Tabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // While a tab is dragged, and when it is dropped, WinUI selects other tabs for a moment
        // (by number first, then the tab itself): the selection is shown once the drag is over.
        if (_tabDragging)
        {
            Log.Info($"tab selection while dragging: tab {Tabs.TabItems.IndexOf(Tabs.SelectedItem) + 1}, left for the end of the drag");
            return;
        }
        ApplyTabSelection();
        QueueTabFit(); // the selected title is bold: a little wider
    }

    /// <summary>Show the selected tab's session; the others stay as they are, hidden.</summary>
    private void ApplyTabSelection()
    {
        // While a tab is being closed or moved there is no selected tab for a moment: nothing to
        // show for that (the sessions would leave the screen and come back).
        if (Tabs.SelectedItem is null && Tabs.TabItems.Count > 0) return;
        foreach (var t in Tabs.TabItems.OfType<TabViewItem>())
        {
            if (t.Tag is not ITabContent c) continue;
            var selected = ReferenceEquals(t, Tabs.SelectedItem);
            // Only the selected session shows; the others stay as they are, hidden. A terminal is only
            // made transparent: hidden for good, WebView2 dropped its picture after half a minute or so
            // and drew it again when shown, the text flickered.
            if (c is SshSessionView terminal) terminal.SetShown(selected);
            else if (c is UIElement view) view.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
            c.SetSelected(selected);
        }
        UpdateNativeViews();
        UpdateTabTitles();
        RevealSelectedTab();
    }

    /// <summary>
    /// Place the Remote Desktop windows and decide which one is on the screen: the selected tab's
    /// first, then the others leave it.
    /// </summary>
    public void UpdateNativeViews()
    {
        var tabs = Tabs.TabItems.OfType<TabViewItem>().ToList();
        foreach (var t in tabs.OrderBy(t => ReferenceEquals(t, Tabs.SelectedItem) ? 0 : 1))
        {
            if (t.Tag is ITabContent c) c.UpdateNative();
        }
    }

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

    /// <summary>The keyboard to the selected tab (out of a terminal that is no longer shown).</summary>
    public void FocusSelectedTab() => (Tabs.SelectedItem as Control)?.Focus(FocusState.Programmatic);
}
