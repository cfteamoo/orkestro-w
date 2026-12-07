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

    public void RebuildTree()
    {
        var selected = (ConnectionTree.SelectedItem as TreeItem)?.Id;
        _rootItems.Clear();
        if (!_store.IsOpen || _store.Status == VaultStatus.Locked)
        {
            EmptyTreeText.Visibility = Visibility.Collapsed;
            return;
        }
        var nodes = _store.File.Nodes;
        var sort = Settings.Sort;
        TreeItem Build(Node n)
        {
            var item = new TreeItem(n);
            if (n.IsFolder)
            {
                foreach (var c in TreeOps.ChildrenOf(nodes, n.Id, sort)) item.Children.Add(Build(c));
            }
            return item;
        }
        foreach (var n in TreeOps.ChildrenOf(nodes, null, sort)) _rootItems.Add(Build(n));
        EmptyTreeText.Visibility = _rootItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (selected is not null && FindItem(_rootItems, selected) is { } again) Select(again);
        if (SearchBox.Visibility == Visibility.Visible) RefreshSearch();
        UpdateTabTitles();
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

    private void TreeItem_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not TreeItem item) return;
        e.Handled = true;
        if (item.IsFolder) item.IsExpanded = !item.IsExpanded;
        else OpenConnection(item.Id);
    }

    private void ConnectionTree_KeyDown(object sender, KeyRoutedEventArgs e)
    {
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
                _ = EditAsync(item.Id);
                break;
        }
    }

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
            if (FindItem(_rootItems, a.Id) is { } folder) folder.IsExpanded = true;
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

    private static MenuFlyoutItem Item(string text, string glyph, Action click, bool enabled = true)
    {
        var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph }, IsEnabled = enabled };
        item.Click += (_, _) => click();
        return item;
    }

    private MenuFlyout NodeMenu(string id)
    {
        var menu = new MenuFlyout();
        var node = FindNode(id);
        if (node is null) return menu;
        var writable = !_store.ReadOnly;
        if (node.IsFolder)
        {
            menu.Items.Add(Item(L.T("Tree_AddRdp"), "", () => _ = NewConnectionAsync(NodeKind.Rdp, node.Id)));
            menu.Items.Add(Item(L.T("Tree_AddSsh"), "", () => _ = NewConnectionAsync(NodeKind.Ssh, node.Id)));
            menu.Items.Add(Item(L.T("Tree_AddFolder"), "", () => _ = NewFolderAsync(node.Id)));
            menu.Items.Add(new MenuFlyoutSeparator());
            menu.Items.Add(Item(L.T("Tree_Edit"), "", () => _ = EditAsync(node.Id)));
            menu.Items.Add(Item(L.T("Tree_ExportFolder"), "", () => _ = ExportShareAsync(node.Id)));
            menu.Items.Add(Item(L.T("Tree_ImportHere"), "", () => _ = ImportShareAsync(node.Id)));
            menu.Items.Add(new MenuFlyoutSeparator());
            menu.Items.Add(Item(L.T("Tree_Delete"), "", () => _ = DeleteAsync(node.Id)));
        }
        else
        {
            menu.Items.Add(Item(L.T("Tree_Open"), "", () => OpenConnection(node.Id)));
            if (FindTab(node.Id) is not null)
                menu.Items.Add(Item(L.T("Tree_OpenAnother"), "", () => OpenConnection(node.Id, newSession: true)));
            menu.Items.Add(new MenuFlyoutSeparator());
            menu.Items.Add(Item(L.T("Tree_Edit"), "", () => _ = EditAsync(node.Id)));
            menu.Items.Add(Item(L.T("Tree_Duplicate"), "", () => _ = DuplicateAsync(node.Id)));
            menu.Items.Add(Item(L.T("Tree_CopyUsername"), "", () => CopyUsername(node.Id)));
            menu.Items.Add(Item(L.T("Tree_CopyPassword"), "", () => CopyPassword(node.Id), node.Password is not null));
            menu.Items.Add(new MenuFlyoutSeparator());
            menu.Items.Add(Item(L.T("Tree_Delete"), "", () => _ = DeleteAsync(node.Id)));
        }
        if (!writable)
        {
            foreach (var i in menu.Items.OfType<MenuFlyoutItem>())
            {
                if (i.Text is var t && t != L.T("Tree_Open") && t != L.T("Tree_OpenAnother") && t != L.T("Tree_CopyUsername")
                    && t != L.T("Tree_CopyPassword") && t != L.T("Tree_ExportFolder"))
                    i.IsEnabled = false;
            }
        }
        return menu;
    }

    private MenuFlyout RootMenu()
    {
        var writable = !_store.ReadOnly;
        var menu = new MenuFlyout();
        menu.Items.Add(Item(L.T("Tree_AddRdp"), "", () => _ = NewConnectionAsync(NodeKind.Rdp, null), writable));
        menu.Items.Add(Item(L.T("Tree_AddSsh"), "", () => _ = NewConnectionAsync(NodeKind.Ssh, null), writable));
        menu.Items.Add(Item(L.T("Tree_AddFolder"), "", () => _ = NewFolderAsync(null), writable));
        menu.Items.Add(new MenuFlyoutSeparator());
        var az = new RadioMenuFlyoutItem { Text = L.T("Tree_SortAz"), GroupName = "sort", IsChecked = Settings.Sort != "manual", IsEnabled = writable };
        az.Click += async (_, _) => await SetSortAsync("az");
        var manual = new RadioMenuFlyoutItem { Text = L.T("Tree_SortManual"), GroupName = "sort", IsChecked = Settings.Sort == "manual", IsEnabled = writable };
        manual.Click += async (_, _) => await SetSortAsync("manual");
        menu.Items.Add(az);
        menu.Items.Add(manual);
        return menu;
    }

    private async Task SetSortAsync(string sort)
    {
        if (Settings.Sort == sort || !EnsureWritable()) return;
        Settings.Sort = sort;
        await SaveAsync();
        RebuildTree();
    }

    private void MenuButton_Click(object sender, RoutedEventArgs e)
    {
        var unlocked = _store.IsOpen && _store.Status == VaultStatus.Unlocked;
        var menu = new MenuFlyout();
        menu.Items.Add(Item(L.T("Menu_Settings"), "", OpenSettings, _store.IsOpen));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Item(L.T("Menu_Import"), "", () => _ = ImportShareAsync(null), unlocked && !_store.ReadOnly));
        menu.Items.Add(Item(L.T("Menu_Export"), "", () => _ = ExportShareAsync(null), unlocked));
        menu.Items.Add(Item(L.T("Menu_ImportRdm"), "", () => _ = ImportRdmAsync(), unlocked && !_store.ReadOnly));
        menu.Items.Add(Item(L.T("Menu_ExportRdm"), "", () => _ = ExportRdmAsync(), unlocked));
        if (_store.IsOpen && _store.HasMasterPassword && unlocked)
        {
            menu.Items.Add(new MenuFlyoutSeparator());
            menu.Items.Add(Item(L.T("Menu_Lock"), "", LockNow));
        }
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Item(L.T("Menu_CheckUpdates"), "\uE895", () => _ = CheckUpdatesAsync(manual: true)));
        menu.Items.Add(Item(L.T("Menu_OpenLog"), "\uE9F9", () => OpenFolder(AppPaths.OwnLocalData)));
        menu.Items.Add(Item(L.T("Menu_About"), "", () => _ = Dialogs.AboutAsync()));
        ShowMenu(menu, MenuButton);
    }

    private void AddButton_Click(object sender, RoutedEventArgs e)
    {
        if (_store.Status != VaultStatus.Unlocked) return;
        var writable = !_store.ReadOnly;
        var target = TargetFolderId();
        var menu = new MenuFlyout();
        menu.Items.Add(Item(L.T("Tree_AddRdp"), "", () => _ = NewConnectionAsync(NodeKind.Rdp, target), writable));
        menu.Items.Add(Item(L.T("Tree_AddSsh"), "", () => _ = NewConnectionAsync(NodeKind.Ssh, target), writable));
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

    // ---- .orkestro-share ----

    private async Task ExportShareAsync(string? folderId)
    {
        if (_store.Status != VaultStatus.Unlocked) return;
        var nodes = _store.File.Nodes;
        HashSet<string>? folders = null;
        var suggested = "Orkestro";
        if (folderId is not null && FindNode(folderId) is { } folder)
        {
            folders = TreeOps.DescendantIds(nodes, folderId).Where(id => nodes.First(n => n.Id == id).IsFolder).ToHashSet();
            folders.Add(folderId);
            suggested = folder.Name;
        }
        var password = await Dialogs.NewSharePasswordAsync();
        if (password is null) return;

        var picker = new FileSavePicker { SuggestedFileName = suggested, SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeChoices.Add(L.T("Share_FileType"), [ShareFile.Extension]);
        InitializeWithWindow.Initialize(picker, Hwnd);
        var file = await picker.PickSaveFileAsync();
        if (file is null) return;
        try
        {
            var entries = ShareTree.ToEntries(nodes, folders, _store.Decrypt);
            var text = await ShareFile.EncodeAsync(entries, password);
            await File.WriteAllTextAsync(file.Path, text, new System.Text.UTF8Encoding(false));
            await Dialogs.MessageAsync(L.T("Share_ExportDone"), L.P("Share_Saved", entries.Count(e => e.Password is not null)));
        }
        catch (Exception e)
        {
            Log.Error("export", e);
            await Dialogs.MessageAsync(L.T("Share_ExportFailed"), e.Message);
        }
    }

    private async Task ImportShareAsync(string? folderId)
    {
        if (_store.Status != VaultStatus.Unlocked || !EnsureWritable()) return;
        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeFilter.Add(ShareFile.Extension);
        InitializeWithWindow.Initialize(picker, Hwnd);
        var file = await picker.PickSingleFileAsync();
        if (file is null) return;
        try
        {
            var text = await File.ReadAllTextAsync(file.Path);
            if (!ShareFile.IsShareFile(text))
            {
                await Dialogs.MessageAsync(L.T("Share_ImportFailed"), L.T("Share_NotShareFile"));
                return;
            }
            List<ShareEntry>? entries = null;
            var ok = await Dialogs.PasswordAsync(L.T("Share_UnlockTitle"), L.F("Share_UnlockNote", file.Name), L.T("Share_Unlock"), async pw =>
            {
                try
                {
                    entries = await ShareFile.DecodeAsync(text, pw);
                    return null;
                }
                catch (WrongSharePasswordException)
                {
                    return L.T("Share_WrongPassword");
                }
            });
            if (!ok || entries is null) return;
            var result = ShareImport.Merge(_store.File, entries, _store.Encrypt, folderId);
            if (!await SaveAsync()) return;
            RebuildTree();
            var lines = new List<string> { L.F("Share_Counts", result.Folders, result.Rdp, result.Ssh, result.Ftp) };
            if (result.Updated > 0) lines.Add(L.P("Share_Updated", result.Updated));
            if (result.PasswordsImported > 0) lines.Add(L.P("Share_PasswordsImported", result.PasswordsImported));
            await Dialogs.MessageAsync(L.T("Share_ImportDone"), string.Join("\n", lines));
        }
        catch (VaultFormatException e)
        {
            await Dialogs.MessageAsync(L.T("Share_ImportFailed"), L.T(e.Key));
        }
        catch (Exception e)
        {
            Log.Error("import", e);
            await Dialogs.MessageAsync(L.T("Share_ImportFailed"), e.Message);
        }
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
