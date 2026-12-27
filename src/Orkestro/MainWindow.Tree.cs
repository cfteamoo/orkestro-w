using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Orkestro.Core.Model;
using Orkestro.Core.Share;
using Orkestro.Core.Vault;
using Orkestro.Services;
using Orkestro.Views;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Pickers;
using WinRT.Interop;
using TreeOps = Orkestro.Core.Model.Tree;

namespace Orkestro;

/// <summary>The connection tree: building it, search, menus and what they do.</summary>
public sealed partial class MainWindow
{
    private readonly ObservableCollection<TreeItem> _rootItems = [];
    private readonly ObservableCollection<TreeItem> _results = [];
    private DispatcherQueueTimerHolder? _collapseSave;

    // ---- building ----

    /// <summary>
    /// Bring the tree up to date with the file, in place: rows that stay are kept (only what they
    /// show changes), and only what was really added, removed or moved touches the list. Clearing
    /// the list and making every row again made the whole tree blink.
    /// </summary>
    public void RebuildTree()
    {
        if (!_store.IsOpen || _store.Status == VaultStatus.Locked)
        {
            _rootItems.Clear();
            EmptyTreeText.Visibility = Visibility.Collapsed;
            return;
        }
        var selected = (ConnectionTree.SelectedItem as TreeItem)?.Id;
        var nodes = _store.File.Nodes;
        var sort = Settings.Sort;
        void Sync(ObservableCollection<TreeItem> rows, string? parentId)
        {
            var wanted = TreeOps.ChildrenOf(nodes, parentId, sort);
            ListSync.Apply(rows, wanted.Select(n => n.Id).ToList(), row => row.Id, i => new TreeItem(wanted[i]));
            for (var i = 0; i < wanted.Count; i++)
            {
                rows[i].Update(wanted[i]);
                if (wanted[i].IsFolder) Sync(rows[i].Children, wanted[i].Id);
                else if (rows[i].Children.Count > 0) rows[i].Children.Clear();
            }
        }
        Sync(_rootItems, null);
        EmptyTreeText.Visibility = _rootItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (selected is not null && (ConnectionTree.SelectedItem as TreeItem)?.Id != selected && FindItem(_rootItems, selected) is { } again) Select(again);
        if (SearchBox.Visibility == Visibility.Visible) RefreshSearch();
        UpdateTabTitles();
        UpdateLiveTree();
    }

    /// <summary>Every row takes the look of Settings → Appearance as it is now.</summary>
    private void RefreshTreeLook()
    {
        void Each(IEnumerable<TreeItem> rows)
        {
            foreach (var row in rows)
            {
                row.RefreshLook();
                Each(row.Children);
            }
        }
        Each(_rootItems);
    }

    private static TreeItem? FindItem(IEnumerable<TreeItem> items, string id)
    {
        foreach (var i in items)
        {
            if (i.Id == id) return i;
            if (FindItem(i.Children, id) is { } found) return found;
        }
        return null;
    }

    /// <summary>The folder new things go into: the selected folder, or the folder of the selected connection.</summary>
    private string? TargetFolderId()
    {
        if (ConnectionTree.SelectedItem is not TreeItem item) return null;
        var node = FindNode(item.Id);
        if (node is null) return null;
        return node.IsFolder ? node.Id : node.ParentId;
    }

    // ---- folders opening and closing ----

    private void ConnectionTree_Expanding(TreeView sender, TreeViewExpandingEventArgs args) => SetCollapsed(args.Item as TreeItem, false);

    private void ConnectionTree_Collapsed(TreeView sender, TreeViewCollapsedEventArgs args) => SetCollapsed(args.Item as TreeItem, true);

    /// <summary>Remembered in the file; written a moment later, once for several clicks.</summary>
    private void SetCollapsed(TreeItem? item, bool collapsed)
    {
        if (item is null || FindNode(item.Id) is not { IsFolder: true } node || node.Collapsed == collapsed) return;
        node.Collapsed = collapsed;
        if (_store.ReadOnly) return;
        _collapseSave ??= new DispatcherQueueTimerHolder(DispatcherQueue, TimeSpan.FromMilliseconds(800), async () => await SaveAsync());
        _collapseSave.Restart();
    }

    // ---- drag and drop ----

    private async void ConnectionTree_DragItemsCompleted(TreeView sender, TreeViewDragItemsCompletedEventArgs args)
    {
        if (args.DropResult == Windows.ApplicationModel.DataTransfer.DataPackageOperation.None) return;
        if (!EnsureWritable())
        {
            RebuildTree();
            return;
        }
        var nodes = _store.File.Nodes;
        var parent = args.NewParentItem as TreeItem;
        var parentId = parent?.Id;
        var moved = args.Items.OfType<TreeItem>().Select(i => i.Id).ToList();
        if ((parent is not null && !parent.IsFolder) || moved.Any(id => !TreeOps.CanMove(nodes, id, parentId)))
        {
            RebuildTree();
            return;
        }
        var siblings = parent?.Children ?? _rootItems;
        if (Settings.Sort == "manual" && siblings.Any(s => moved.Contains(s.Id)))
        {
            TreeOps.SetChildren(nodes, parentId, siblings.Select(s => s.Id).ToList());
        }
        else
        {
            foreach (var id in moved)
            {
                var n = nodes.First(x => x.Id == id);
                if (n.ParentId == parentId) continue;
                n.ParentId = parentId;
                n.Order = TreeOps.NextOrder(nodes, parentId);
            }
        }
        if (parent is not null && FindNode(parent.Id) is { Collapsed: true } folder) folder.Collapsed = false;
        await SaveAsync();
        RebuildTree();
    }

    // ---- opening ----

    private static bool _rowLogged;

    /// <summary>Once a run: the padding a row of the list really got (it is set on the row in MainWindow.xaml).</summary>
    private void TreeItem_Loaded(object sender, RoutedEventArgs e)
    {
        if (_rowLogged || sender is not TreeViewItem item) return;
        if (Find(item, "ContentPresenterGrid") is not Grid grid) return;
        _rowLogged = true;
        var name = Find(item, "RowName") as TextBlock;
        Log.Info($"tree row {item.ActualHeight:0.#} px: padding {grid.Padding}, margin {grid.Margin}, content {grid.ActualHeight:0.#} px, text {name?.ActualHeight:0.#} px ({name?.TextLineBounds})");
    }

    private static FrameworkElement? Find(DependencyObject parent, string name)
    {
        for (var i = 0; i < Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(parent, i);
            if (child is FrameworkElement { Name: var n } element && n == name) return element;
            if (Find(child, name) is { } found) return found;
        }
        return null;
    }

    private void TreeItem_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not TreeItem item) return;
        e.Handled = true;
        if (Settings.IconOpensProperties && OnRowIcon(e.OriginalSource)) EditFromIcon(item);
        else if (item.IsFolder) item.IsExpanded = !item.IsExpanded;
        else OpenConnection(item.Id);
    }

    // ---- a row's icon opens Edit (1.17, as Orkestro X 1.2): the selected row's by a click, any other's by a double click ----

    /// <summary>The last press was on this row's icon; was the row selected before it?</summary>
    private (string Id, bool WasSelected)? _iconPress;

    private static bool OnRowIcon(object source)
    {
        for (var at = source as DependencyObject; at is not null and not TreeViewItem; at = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(at))
            if (at is FrameworkElement { Name: "RowIcon" }) return true;
        return false;
    }

    /// <summary>Before the row takes the press (it selects itself then).</summary>
    private void RowIcon_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        _iconPress = null;
        if (Settings.IconOpensProperties && (sender as FrameworkElement)?.DataContext is TreeItem item)
            _iconPress = (item.Id, ReferenceEquals(ConnectionTree.SelectedItem, item));
    }

    /// <summary>A press anywhere else in the list.</summary>
    private void ConnectionTree_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (!OnRowIcon(e.OriginalSource)) _iconPress = null;
        LockedRow_Pressed(e);
    }

    private void RowIcon_Tapped(object sender, TappedRoutedEventArgs e)
    {
        if (!Settings.IconOpensProperties || (sender as FrameworkElement)?.DataContext is not TreeItem item) return;
        if (_iconPress is { WasSelected: true } press && press.Id == item.Id) EditFromIcon(item);
        else item.OpensEdit = !item.IsRenaming && ReferenceEquals(ConnectionTree.SelectedItem, item); // selected now, the pointer still on it
    }

    private void RowIcon_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is TreeItem item)
            item.OpensEdit = Settings.IconOpensProperties && !item.IsRenaming && ReferenceEquals(ConnectionTree.SelectedItem, item);
    }

    private void RowIcon_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is TreeItem item) item.OpensEdit = false;
    }

    /// <summary>
    /// Edit, and after it back to the tab on the screen: the keyboard, and the list on its connection (the row was only
    /// looked at). Without a tab the row stays selected.
    /// </summary>
    private async void EditFromIcon(TreeItem item)
    {
        if (_sheet is not null || item.IsRenaming) return;
        item.OpensEdit = false;
        try
        {
            await EditAsync(item.Id);
        }
        catch (Exception e)
        {
            Log.Error("edit from the icon", e);
        }
        if (_closed || Tabs.SelectedItem is not TabViewItem { Tag: ITabContent content }) return;
        RevealSelectedTab();
        // Once the window over it has gone and given the focus back.
        Frames.After(2, () =>
        {
            if (!_closed && _sheet is null && _overlays == 0 && Tabs.SelectedItem is TabViewItem { Tag: ITabContent now } && ReferenceEquals(now, content)) content.SetSelected(true);
        });
    }

    /// <summary>As in Orkestro Classic: a click on a connected server shows its tab (not one on its icon, 1.17).</summary>
    private void ConnectionTree_ItemInvoked(TreeView sender, TreeViewItemInvokedEventArgs args)
    {
        if (args.InvokedItem is TreeItem { IsLive: true } item && _iconPress?.Id != item.Id && FindTab(item.Id) is { } tab && !ReferenceEquals(tab, Tabs.SelectedItem))
            Tabs.SelectedItem = tab;
    }

    private void ConnectionTree_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.OriginalSource is TextBox) return; // a name being typed in the row
        if (ConnectionTree.SelectedItem is not TreeItem item) return;
        switch (e.Key)
        {
            case Windows.System.VirtualKey.Enter:
                e.Handled = true;
                if (item.IsFolder) item.IsExpanded = !item.IsExpanded;
                else OpenConnection(item.Id);
                break;
            case Windows.System.VirtualKey.Delete:
                e.Handled = true;
                _ = DeleteAsync(item.Id);
                break;
            case Windows.System.VirtualKey.F2:
                e.Handled = true;
                StartRename(item.Id);
                break;
            // As in Orkestro Classic, while the list has the keyboard (the terminal and Remote
            // Desktop keep their Ctrl+letters): Ctrl+O edits, Ctrl+D duplicates a connection.
            case Windows.System.VirtualKey.O when CtrlDown():
                e.Handled = true;
                _ = EditAsync(item.Id);
                break;
            case Windows.System.VirtualKey.D when CtrlDown() && !item.IsFolder:
                e.Handled = true;
                _ = DuplicateAsync(item.Id);
                break;
        }
    }

    private static bool CtrlDown() =>
        Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Control).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

    // ---- search ----

    private void SearchButton_Click(object sender, RoutedEventArgs e) => ToggleSearch(SearchBox.Visibility != Visibility.Visible);

    public void ToggleSearch(bool on)
    {
        SearchBox.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (on)
        {
            SearchBox.Focus(FocusState.Programmatic);
            RefreshSearch();
        }
        else
        {
            SearchBox.Text = "";
            Results.Visibility = Visibility.Collapsed;
            ConnectionTree.Visibility = Visibility.Visible;
        }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => RefreshSearch();

    private void RefreshSearch()
    {
        var q = SearchBox.Text;
        var searching = q.Trim().Length > 0;
        Results.Visibility = searching ? Visibility.Visible : Visibility.Collapsed;
        ConnectionTree.Visibility = searching ? Visibility.Collapsed : Visibility.Visible;
        _results.Clear();
        if (!searching || _store.Status == VaultStatus.Locked) return;
        var nodes = _store.File.Nodes;
        foreach (var n in TreeOps.Search(nodes, q))
        {
            var path = string.Join(" / ", TreeOps.Ancestry(nodes, n.Id).SkipLast(1).Select(f => f.Name));
            var detail = n.IsFolder ? path : path.Length > 0 ? $"{n.Host} · {path}" : n.Host;
            _results.Add(new TreeItem(n, detail));
        }
        UpdateLiveTree();
        if (_results.Count > 0) Results.SelectedIndex = 0;
    }

    private void SearchBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Escape)
        {
            e.Handled = true;
            ToggleSearch(false);
        }
        else if (e.Key == Windows.System.VirtualKey.Enter && Results.SelectedItem is TreeItem item)
        {
            e.Handled = true;
            OpenFromResults(item);
        }
        else if (e.Key == Windows.System.VirtualKey.Down && _results.Count > 0)
        {
            e.Handled = true;
            Results.Focus(FocusState.Keyboard);
        }
    }

    /// <summary>The rows draw their selection themselves (SelectionLook).</summary>
    private void Results_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        foreach (var row in e.RemovedItems.OfType<TreeItem>()) row.IsSelected = false;
        foreach (var row in e.AddedItems.OfType<TreeItem>()) row.IsSelected = true;
    }

    private void Results_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (Results.SelectedItem is TreeItem item) OpenFromResults(item);
    }

    private void Results_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter && Results.SelectedItem is TreeItem item)
        {
            e.Handled = true;
            OpenFromResults(item);
        }
        else if (e.Key == Windows.System.VirtualKey.Escape)
        {
            e.Handled = true;
            ToggleSearch(false);
        }
    }

    private void OpenFromResults(TreeItem item)
    {
        if (item.IsFolder)
        {
            ToggleSearch(false);
            RevealInTree(item.Id);
        }
        else
        {
            OpenConnection(item.Id);
        }
    }

    /// <summary>Open the folders above a node and select it.</summary>
    private void RevealInTree(string id)
    {
        foreach (var a in TreeOps.Ancestry(_store.File.Nodes, id).SkipLast(1))
        {
            if (FindItem(_rootItems, a.Id) is not { } folder) continue;
            folder.IsExpanded = true;
            SetCollapsed(folder, false); // stays open, as if opened by hand
        }
        if (FindItem(_rootItems, id) is { } item) Select(item);
    }

    /// <summary>Select a row; one whose folder hasn't been drawn yet is selected once it is.</summary>
    private void Select(TreeItem item)
    {
        try
        {
            ConnectionTree.SelectedItem = item;
        }
        catch (Exception e)
        {
            Log.Error("select", e);
        }
    }

    private void Results_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is not TreeItem item) return;
        e.Handled = true;
        Results.SelectedItem = item;
        ShowMenu(NodeMenu(item.Id), e.OriginalSource as FrameworkElement ?? Results, e.GetPosition(e.OriginalSource as UIElement));
    }

    // ---- menus ----

    private void TreeItem_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not TreeItem item) return;
        e.Handled = true;
        ConnectionTree.SelectedItem = item;
        ShowMenu(NodeMenu(item.Id), fe, e.GetPosition(fe));
    }

    private void ConnectionTree_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (e.Handled || _store.Status == VaultStatus.Locked) return;
        e.Handled = true;
        ShowMenu(RootMenu(), ConnectionTree, e.GetPosition(ConnectionTree));
    }

    /// <summary>Menus are separate windows, so they show over a Remote Desktop picture too.</summary>
    private static void ShowMenu(MenuFlyout menu, FrameworkElement target, Windows.Foundation.Point? at = null)
    {
        menu.ShouldConstrainToRootBounds = false;
        Menus.Prepare(menu);
        if (at is { } p) menu.ShowAt(target, new FlyoutShowOptions { Position = p });
        else menu.ShowAt(target);
    }

    /// <summary>A menu item with an icon of Orkestro's own font (ConnectionIcons).</summary>
    private static MenuFlyoutItem Drawn(string text, string glyph, Action click, bool enabled = true)
    {
        var item = Item(text, "", click, enabled);
        item.Icon = ConnectionIcons.Icon(glyph, 16);
        return item;
    }

    private static MenuFlyoutItem Item(string text, string glyph, Action click, bool enabled = true)
    {
        var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph }, IsEnabled = enabled };
        item.Click += (_, _) => click();
        return item;
    }

    private static MenuFlyoutSubItem Sub(string text, string glyph, params MenuFlyoutItemBase[] items)
    {
        var sub = new MenuFlyoutSubItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
        foreach (var i in items) sub.Items.Add(i);
        return sub;
    }

    private static MenuFlyoutItem Item(string text, string glyph, string keys, Action click, bool enabled = true)
    {
        var item = Item(text, glyph, click, enabled);
        item.KeyboardAcceleratorTextOverride = keys;
        return item;
    }

    private MenuFlyoutSubItem AddMenu(string? folderId, bool writable) => Sub(L.T("Tree_Add"), "\uE710",
        Drawn(L.T("Tree_AddFolder"), ConnectionIcons.NewFolder, () => _ = NewFolderAsync(folderId), writable),
        new MenuFlyoutSeparator(),
        Drawn(L.T("Tree_AddRdp"), ConnectionIcons.Rdp, () => _ = NewConnectionAsync(NodeKind.Rdp, folderId), writable),
        Drawn(L.T("Tree_AddSsh"), ConnectionIcons.Ssh, () => _ = NewConnectionAsync(NodeKind.Ssh, folderId), writable),
        Drawn(L.T("Tree_AddFtp"), ConnectionIcons.Ftp, () => _ = NewConnectionAsync(NodeKind.Ftp, folderId), writable));

    /// <summary>
    /// The right-click menu of a connection or a folder: Orkestro Classic's items, names and keys, no icons (always
    /// since 1.12-beta2, when the "Classic menus" setting went).
    /// </summary>
    private MenuFlyout NodeMenu(string id)
    {
        var node = FindNode(id);
        return node is null ? new MenuFlyout() : ClassicNodeMenu(node, !_store.ReadOnly);
    }

    /// <summary>
    /// Tree → "Connect with mstsc" (RDP, owner 0.44): the connection's VPN first, by the rules of a tab, then its
    /// address is checked, then Windows' own Remote Desktop Connection window opens with its settings shown and the
    /// address, port and user name filled in (0.59, owner: he presses Connect himself, changing any setting first;
    /// no password goes there). The program doesn't follow mstsc afterwards: the VPN stays up as if turned on in the
    /// VPN panel (<see cref="VpnController.EnsureUnheldAsync"/>).
    /// </summary>
    private async Task OpenInMstscAsync(string id)
    {
        if (FindNode(id) is not { Kind: NodeKind.Rdp } node) return;
        var host = node.Host.Trim();
        if (host.Length == 0)
        {
            await Dialogs.MessageAsync(L.T("Tree_OpenMstsc"), L.T("Mstsc_NoAddress"));
            return;
        }
        Log.Info("mstsc: starting");
        var vpn = await Vpn.EnsureUnheldAsync(node, node, name => ShowStatus(L.F("Vpn_Step", name)));
        if (vpn.Cancelled) return;
        if (vpn.Error is not null)
        {
            await Dialogs.MessageAsync(L.T("Vpn_Failed"), vpn.Error);
            return;
        }
        ShowStatus(L.F("Session_ConnectingTo", host));
        if (await AddressCheck.RunAsync(host, node.Port, vpn.Fresh) is { } unreachable)
        {
            await Dialogs.MessageAsync(L.T("Session_Failed"), unreachable);
            return;
        }
        try
        {
            // A connection file of its own (address, port, user name), opened for editing: the window, not a connection.
            var folder = AppPaths.TempMstsc;
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, Orkestro.Core.Net.MstscFile.FileName(node.Name));
            await File.WriteAllTextAsync(file, Orkestro.Core.Net.MstscFile.Text(host, node.Port, node.Username, node.Domain), System.Text.Encoding.Unicode);
            var start = new System.Diagnostics.ProcessStartInfo("mstsc.exe") { UseShellExecute = false };
            start.ArgumentList.Add("/edit");
            start.ArgumentList.Add(file);
            System.Diagnostics.Process.Start(start);
            Log.Info("mstsc: the window opened with the address and the user name");
        }
        catch (Exception e)
        {
            Log.Error("mstsc", e);
            await Dialogs.MessageAsync(L.T("Tree_OpenMstsc"), L.F("Mstsc_Failed", e.Message));
        }
    }

    /// <summary>The classic menus have no icons (as in Orkestro Classic).</summary>
    private static void WithoutIcons(IList<MenuFlyoutItemBase> items)
    {
        foreach (var item in items)
        {
            switch (item)
            {
                case MenuFlyoutSubItem sub:
                    sub.Icon = null;
                    WithoutIcons(sub.Items);
                    break;
                case MenuFlyoutItem plain:
                    plain.Icon = null;
                    break;
            }
        }
    }

    /// <summary>
    /// The right-click menu of a connection or a folder, in the order of Orkestro X 1.1 (owner, 1.15): what is
    /// copied, connecting, the name, deleting, and the documentation and Edit… last. A folder: the same,
    /// without the first two groups.
    /// </summary>
    private MenuFlyout ClassicNodeMenu(Node node, bool writable)
    {
        var menu = new MenuFlyout();
        if (node.IsFolder)
        {
            menu.Items.Add(AddMenu(node.Id, writable));
            menu.Items.Add(Item(L.T("Tree_Rename"), "", "F2", () => StartRename(node.Id), writable));
            menu.Items.Add(new MenuFlyoutSeparator());
            menu.Items.Add(Item(L.T("Menu_ImportAny"), "", () => _ = ImportAnyAsync(node.Id), writable));
            menu.Items.Add(Sub(L.T("Tree_Export"), "",
                Item(L.T("Tree_ExportRdmShort"), "", () => _ = ExportRdmAsync(node.Id)),
                Item(L.T("Tree_ExportShareShort"), "", () => _ = ExportShareAsync(node.Id))));
        }
        else
        {
            menu.Items.Add(Item(L.T("Tree_CopyUsername"), "", () => CopyUsername(node.Id), node.Username.Length > 0));
            menu.Items.Add(Item(L.T("Tree_CopyPassword"), "", () => CopyPassword(node.Id), node.Password is not null));
            // The address, with ":port" when the port is not the usual one.
            menu.Items.Add(Item(L.T("Tree_CopyAddress"), "", () => CopyAddress(node.Id), node.Host.Trim().Length > 0));
            menu.Items.Add(new MenuFlyoutSeparator());
            menu.Items.Add(Item(L.T("Tree_Open"), "", () => OpenConnection(node.Id)));
            menu.Items.Add(Item(L.T("Tree_OpenAs"), "", () => OpenConnection(node.Id, asOther: true)));
            if (node.Kind == NodeKind.Rdp) menu.Items.Add(Item(L.T("Tree_OpenMstsc"), "", () => _ = OpenInMstscAsync(node.Id)));
            if (node.Kind == NodeKind.Ssh)
            {
                // A second session: always in the menu, usable while one is open (as in Orkestro X).
                menu.Items.Add(Item(L.T("Tree_OpenAnother"), "", () => OpenConnection(node.Id, newSession: true), FindTab(node.Id, NodeKind.Ssh) is not null));
                menu.Items.Add(Drawn(L.T("Tree_OpenSftp"), ConnectionIcons.Sftp, () => OpenSftp(node.Id)));
            }
            menu.Items.Add(new MenuFlyoutSeparator());
            menu.Items.Add(Item(L.T("Tree_Rename"), "", "F2", () => StartRename(node.Id), writable));
            menu.Items.Add(Item(L.T("Tree_Duplicate"), "", "Ctrl+D", () => _ = DuplicateAsync(node.Id), writable));
        }
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Item(L.T("Tree_Delete"), "", "Del", () => _ = DeleteAsync(node.Id), writable));
        menu.Items.Add(new MenuFlyoutSeparator());
        // Settings → General → Documentation on (1.14; connections only).
        if (!node.IsFolder && Docs.Enabled) menu.Items.Add(Item(L.T("Docs_Open"), "", () => _ = OpenDocsAsync(node.Id)));
        menu.Items.Add(Item(L.T("Tree_Edit"), "", "Ctrl+O", () => _ = EditAsync(node.Id), writable));
        WithoutIcons(menu.Items);
        return menu;
    }

    // ---- renaming in the list ----

    /// <summary>The name becomes a box in the row: Enter keeps the new name, Esc the old one.</summary>
    private void StartRename(string id)
    {
        if (!EnsureWritable() || FindItem(_rootItems, id) is not { } item) return;
        RevealInTree(id);
        item.IsRenaming = true;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (ConnectionTree.ContainerFromItem(item) is not DependencyObject row) return;
            if (Descendants(row).OfType<TextBox>().FirstOrDefault() is not { } box) return;
            box.Text = FindNode(id)?.Name ?? item.Name;
            box.Focus(FocusState.Programmatic);
            box.SelectAll();
        });
    }

    private async Task EndRenameAsync(TextBox box, bool keep)
    {
        if (box.DataContext is not TreeItem { IsRenaming: true } item) return;
        item.IsRenaming = false;
        var name = box.Text.Trim();
        if (!keep || name.Length == 0 || FindNode(item.Id) is not { } node || node.Name == name) return;
        node.Name = name;
        item.Name = name;
        if (await SaveAsync())
        {
            if (Settings.Sort != "manual") RebuildTree();
            UpdateTabTitles();
        }
    }

    private void RenameBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (sender is not TextBox box) return;
        if (e.Key == Windows.System.VirtualKey.Enter)
        {
            e.Handled = true;
            _ = EndRenameAsync(box, keep: true);
            ConnectionTree.Focus(FocusState.Programmatic);
        }
        else if (e.Key == Windows.System.VirtualKey.Escape)
        {
            e.Handled = true;
            _ = EndRenameAsync(box, keep: false);
            ConnectionTree.Focus(FocusState.Programmatic);
        }
    }

    private void RenameBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox box) _ = EndRenameAsync(box, keep: true);
    }

    /// <summary>
    /// The right-click menu of the list's empty part (owner, 1.2): as every right-click menu, words only (no icons),
    /// the folder first; under them the setting of Settings → Appearance, its check mark at the right.
    /// </summary>
    private MenuFlyout RootMenu()
    {
        var writable = !_store.ReadOnly;
        var menu = new MenuFlyout();
        menu.Items.Add(Item(L.T("Tree_NewFolderItem"), "", () => _ = NewFolderAsync(null), writable));
        menu.Items.Add(Item(L.T("Tree_NewRdpItem"), "", () => _ = NewConnectionAsync(NodeKind.Rdp, null), writable));
        menu.Items.Add(Item(L.T("Tree_NewSshItem"), "", () => _ = NewConnectionAsync(NodeKind.Ssh, null), writable));
        menu.Items.Add(Item(L.T("Tree_NewFtpItem"), "", () => _ = NewConnectionAsync(NodeKind.Ftp, null), writable));
        menu.Items.Add(new MenuFlyoutSeparator());
        var locked = TreeLocked; // lifted for a time: not ticked, and a click locks at once
        menu.Items.Add(Item(L.T("Tree_LockDrag"), "", locked ? "\u2713" : "", async () =>
        {
            await SetDragLockAsync(!locked);
        }, writable));
        // An empty icon still keeps its place at the left (1.2-beta2 had the words pushed right): none at all.
        WithoutIcons(menu.Items);
        return menu;
    }

    private async Task SetSortAsync(string sort)
    {
        if (Settings.Sort == sort || !EnsureWritable()) return;
        Settings.Sort = sort;
        await SaveAsync();
        RebuildTree();
    }

    /// <summary>The ☰ menu, in the order of Orkestro Classic for Windows.</summary>
    private void MenuButton_Click(object sender, RoutedEventArgs e)
    {
        var unlocked = _store.IsOpen && _store.Status == VaultStatus.Unlocked;
        var writable = unlocked && !_store.ReadOnly;
        var selected = unlocked ? (ConnectionTree.SelectedItem as TreeItem)?.Id : null;
        var session = (Tabs.SelectedItem as TabViewItem)?.Tag as ITabContent;
        var menu = new MenuFlyout();
        var add = AddMenu(unlocked ? TargetFolderId() : null, writable);
        add.IsEnabled = writable;
        menu.Items.Add(add);
        menu.Items.Add(new MenuFlyoutSeparator());
        // As in Orkestro Classic: one Import… for both kinds of file.
        menu.Items.Add(Item(L.T("Menu_ImportAny"), "", () => _ = ImportAnyAsync(null), writable));
        menu.Items.Add(Item(L.T("Menu_ExportRdm"), "", () => _ = ExportRdmAsync(), unlocked));
        menu.Items.Add(Item(L.T("Menu_ExportShareClassic"), "", () => _ = ExportShareAsync(null), unlocked));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Item(L.T("Tab_Close"), "\uE711", "Ctrl+Shift+W", () =>
        {
            if (session is not null) _ = UserClosesTabAsync(session);
        }, session is not null));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Sub(L.T("Menu_Edit"), "\uE70F",
            Item(L.T("Menu_Find"), "\uE721", "Ctrl+Shift+F", () => ToggleSearch(true), unlocked),
            new MenuFlyoutSeparator(),
            Item(L.T("Tree_Rename"), "\uE8AC", "F2", () => StartRename(selected!), writable && selected is not null),
            Item(L.T("Tree_Delete"), "\uE74D", "Del", () => _ = DeleteAsync(selected!), writable && selected is not null)));
        menu.Items.Add(Sub(L.T("Menu_View"), "\uE890",
            Item(_sidebarHidden ? L.T("Menu_ShowSidebar") : L.T("Menu_HideSidebar"), "\uE8A0", "Ctrl+Shift+S", ToggleSidebar, unlocked),
            new MenuFlyoutSeparator(),
            Item(L.T("Menu_FontBigger"), "\uE8E8", "Ctrl+=", () => _ = SetTerminalFontAsync(Settings.SshFontSize + 1), writable),
            Item(L.T("Menu_FontSmaller"), "\uE8E7", "Ctrl+-", () => _ = SetTerminalFontAsync(Settings.SshFontSize - 1), writable),
            Item(L.T("Menu_FontReset"), "\uE8D2", "Ctrl+0", () => _ = SetTerminalFontAsync(AppSettings.DefaultSshFontSize), writable)));
        menu.Items.Add(Sub(L.T("Menu_Tools"), "\uE90F",
            Item(L.T("Tab_SendCad"), "\uE785", () => (session as RdpSessionView)?.SendCtrlAltDel(menu), session is RdpSessionView { IsConnected: true })));
        menu.Items.Add(Sub(L.T("Menu_Help"), "\uE897",
            Item(L.T("Menu_About"), "\uE946", () => _ = Dialogs.AboutAsync()),
            Item(L.T("Menu_GitHub"), "\uE774", () => OpenLink(AppPaths.RepositoryUrl)),
            new MenuFlyoutSeparator(),
            Item(L.T("Menu_OpenLog"), "\uE9F9", () => OpenFolder(AppPaths.OwnLocalData))));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Item(L.T("Menu_SettingsClassic"), "\uE713", "Ctrl+,", OpenSettings, _store.IsOpen));
        menu.Items.Add(Item(L.T("Menu_CheckUpdates"), "\uE895", () => _ = CheckUpdatesAsync(manual: true)));
        // With the default password a lock keeps no one out: everyone knows it (owner, 0.44).
        if (_store.IsOpen && _store.HasMasterPassword && unlocked && !_store.UsesDefaultPassword)
            menu.Items.Add(Item(L.T("Menu_Lock"), "\uE72E", () => _ = UserLocksAsync()));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Item(L.T("Menu_Exit"), "\uE7E8", "Alt+F4", () => _ = ExitAsync()));
        WithoutIcons(menu.Items);
        ShowMenu(menu, sender as FrameworkElement ?? MenuButton);
    }

    /// <summary>☰ → Exit: as closing the window (open connections are asked about first).</summary>
    private async Task ExitAsync()
    {
        if (!await ConfirmCloseAsync()) return;
        _closeAgreed = true;
        Close();
    }

    /// <summary>☰ → View, or Ctrl+= / Ctrl+- / Ctrl+0 in a terminal: the terminals' text size, open ones included.</summary>
    public async Task SetTerminalFontAsync(int size)
    {
        size = Math.Clamp(size, 9, 28);
        if (Settings.SshFontSize == size || _store.ReadOnly) return;
        Settings.SshFontSize = size;
        foreach (var tab in Tabs.TabItems.OfType<TabViewItem>())
        {
            if (tab.Tag is SshSessionView ssh) ssh.SetFontSize(size);
        }
        if (await SaveAsync()) ShowStatus(L.F("Menu_FontNow", size));
    }

    private void AddButton_Click(object sender, RoutedEventArgs e)
    {
        if (_store.Status != VaultStatus.Unlocked) return;
        var writable = !_store.ReadOnly;
        var target = TargetFolderId();
        var menu = new MenuFlyout();
        menu.Items.Add(Drawn(L.T("Tree_AddRdp"), ConnectionIcons.Rdp, () => _ = NewConnectionAsync(NodeKind.Rdp, target), writable));
        menu.Items.Add(Drawn(L.T("Tree_AddSsh"), ConnectionIcons.Ssh, () => _ = NewConnectionAsync(NodeKind.Ssh, target), writable));
        menu.Items.Add(Drawn(L.T("Tree_AddFtp"), ConnectionIcons.Ftp, () => _ = NewConnectionAsync(NodeKind.Ftp, target), writable));
        ShowMenu(menu, (FrameworkElement)sender);
    }

    private void NewFolderButton_Click(object sender, RoutedEventArgs e)
    {
        if (_store.Status != VaultStatus.Unlocked) return;
        _ = NewFolderAsync(TargetFolderId());
    }

    // ---- commands ----

    private async Task NewConnectionAsync(NodeKind kind, string? parentId)
    {
        if (!EnsureWritable()) return;
        var node = Node.NewConnection(kind, "", parentId, TreeOps.NextOrder(_store.File.Nodes, parentId));
        if (kind == NodeKind.Ftp)
        {
            // Settings → FTP/SFTP → the protocol of new connections, with its standard port.
            node.Set("encryption", Settings.FtpDefaultProtocol);
            node.Port = node.DefaultPort;
        }
        if (!await ConnectionEditor.EditAsync(this, node, isNew: true)) return;
        _store.File.AddNode(node);
        if (parentId is not null && FindNode(parentId) is { Collapsed: true } folder) folder.Collapsed = false;
        if (await SaveAsync())
        {
            RebuildTree();
            RevealInTree(node.Id);
        }
    }

    private async Task NewFolderAsync(string? parentId)
    {
        if (!EnsureWritable()) return;
        var node = Node.NewFolder(L.T("Tree_NewFolderName"), parentId, TreeOps.NextOrder(_store.File.Nodes, parentId));
        if (!await ConnectionEditor.EditAsync(this, node, isNew: true)) return;
        _store.File.AddNode(node);
        if (parentId is not null && FindNode(parentId) is { Collapsed: true } folder) folder.Collapsed = false;
        if (await SaveAsync())
        {
            RebuildTree();
            RevealInTree(node.Id);
        }
    }

    private async Task EditAsync(string id)
    {
        if (!EnsureWritable() || FindNode(id) is not { } node) return;
        // The editor works on a copy: Cancel leaves the file as it was.
        var copy = new Node((System.Text.Json.Nodes.JsonObject)node.Json.DeepClone());
        if (!await ConnectionEditor.EditAsync(this, copy, isNew: false)) return;
        if (FindNode(id) is not { } current) return; // reloaded meanwhile
        foreach (var key in current.Json.Select(p => p.Key).ToList()) current.Json.Remove(key);
        foreach (var (key, value) in copy.Json.ToList())
        {
            copy.Json.Remove(key);
            current.Json[key] = value;
        }
        if (await SaveAsync()) RebuildTree();
    }

    private async Task DuplicateAsync(string id)
    {
        if (!EnsureWritable() || FindNode(id) is not { IsConnection: true } node) return;
        var copy = new Node((System.Text.Json.Nodes.JsonObject)node.Json.DeepClone())
        {
            Id = TreeOps.NewId(),
            Name = $"{node.Name} ({L.T("Tree_CopySuffix")})",
        };
        copy.Order = node.Order + 0.5;
        _store.File.AddNode(copy);
        TreeOps.SetChildren(_store.File.Nodes, node.ParentId,
            TreeOps.ChildrenOf(_store.File.Nodes, node.ParentId, "manual").Select(n => n.Id).ToList());
        if (await SaveAsync())
        {
            RebuildTree();
            RevealInTree(copy.Id);
        }
    }

    private async Task DeleteAsync(string id)
    {
        if (!EnsureWritable() || FindNode(id) is not { } node) return;
        var below = TreeOps.DescendantIds(_store.File.Nodes, id);
        var text = node.IsFolder ? L.F("Tree_ConfirmDeleteFolder", node.Name) : L.F("Tree_ConfirmDeleteConnection", node.Name);
        if (below.Count > 0) text += "\n\n" + L.P("Tree_DeleteInside", below.Count);
        if (!await Dialogs.ConfirmAsync(L.T("Tree_Delete"), text, L.T("Tree_Delete"))) return;
        below.Add(id);
        _store.File.RemoveNodes(below);
        if (await SaveAsync()) RebuildTree();
    }

    private void CopyUsername(string id)
    {
        if (FindNode(id) is { } node) CopyUsernameText(node.Username);
    }

    /// <summary>A user name to the clipboard, with a note.</summary>
    public void CopyUsernameText(string username)
    {
        if (username.Length == 0)
        {
            ShowStatus(L.T("Toast_NoUsername"), InfoBarSeverity.Warning);
            return;
        }
        var package = new DataPackage();
        package.SetText(username);
        Clipboard.SetContent(package);
        ShowStatus(L.T("Toast_UsernameCopied"), InfoBarSeverity.Success);
    }

    /// <summary>"Copy Address" (1.15): the address, with ":port" when the port is not the usual one.</summary>
    private void CopyAddress(string id)
    {
        if (FindNode(id) is { } node) CopyAddressText(node.AddressToCopy);
    }

    /// <summary>An address to the clipboard, with a note.</summary>
    public void CopyAddressText(string? address)
    {
        if (string.IsNullOrEmpty(address))
        {
            ShowStatus(L.T("Toast_NoAddress"), InfoBarSeverity.Warning);
            return;
        }
        var package = new DataPackage();
        package.SetText(address);
        Clipboard.SetContent(package);
        ShowStatus(L.T("Toast_AddressCopied"), InfoBarSeverity.Success);
    }

    /// <summary>The password stays on the clipboard for 60 seconds, and never goes to the clipboard history.</summary>
    private void CopyPassword(string id)
    {
        if (FindNode(id) is { } node) CopyPasswordText(DecryptPassword(node));
    }

    /// <summary>A password to the clipboard for 60 seconds, never to the clipboard history.</summary>
    public void CopyPasswordText(string? password)
    {
        if (string.IsNullOrEmpty(password))
        {
            ShowStatus(L.T("Toast_NoPassword"), InfoBarSeverity.Warning);
            return;
        }
        var package = new DataPackage();
        package.SetText(password);
        Clipboard.SetContentWithOptions(package, new ClipboardContentOptions { IsAllowedInHistory = false, IsRoamable = false });
        ShowStatus(L.T("Toast_PasswordCopied"), InfoBarSeverity.Success);
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(60);
        timer.IsRepeating = false;
        timer.Tick += async (_, _) =>
        {
            try
            {
                var content = Clipboard.GetContent();
                if (content.Contains(StandardDataFormats.Text) && await content.GetTextAsync() == password) Clipboard.Clear();
            }
            catch (Exception)
            {
                // the clipboard is busy; leave it
            }
        };
        timer.Start();
    }

}

/// <summary>A one-shot timer that can be pushed back.</summary>
internal sealed class DispatcherQueueTimerHolder
{
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _timer;

    public DispatcherQueueTimerHolder(Microsoft.UI.Dispatching.DispatcherQueue queue, TimeSpan delay, Action action)
    {
        _timer = queue.CreateTimer();
        _timer.Interval = delay;
        _timer.IsRepeating = false;
        _timer.Tick += (_, _) => action();
    }

    public void Restart()
    {
        _timer.Stop();
        _timer.Start();
    }
}
