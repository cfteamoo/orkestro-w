using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Orkestro.Core.Files;
using Orkestro.Core.Model;
using Orkestro.Services;
using Orkestro.Sessions;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.System;
using WinRT.Interop;

namespace Orkestro.Views;

/// <summary>A row of the file list.</summary>
public sealed class FileRow(RemoteEntry entry)
{
    public RemoteEntry Entry { get; } = entry;

    public bool IsSelected { get; set; }
}

/// <summary>
/// A file tab (FTP/SFTP connection), as in Orkestro Classic: the server's folders with back,
/// forward, up and refresh, the path, a new folder, upload and hidden files; the list with name,
/// size, date, permissions and owner; a right-click menu; the transfers at the bottom.
/// Double-click opens a folder, or a file in its program (downloaded to a temporary folder);
/// Edit opens it in Notepad and sends it back on every save. Files dropped from Explorer are
/// uploaded; files dragged to Explorer are downloaded there.
/// </summary>
public sealed partial class FilesSessionView : Grid, ITabContent
{
    private const double RowHeight = 26;
    private static readonly GridLength[] Columns = [new(1, GridUnitType.Star), new(84), new(132), new(92), new(84)];

    private readonly MainWindow _window;
    private readonly CancellationTokenSource _life = new();
    private readonly Stack<string> _back = new();
    private readonly Stack<string> _forward = new();
    private readonly List<Transfer> _transfers = [];
    private readonly Queue<TaskCompletionSource> _waiting = new();
    private int _running;
    private readonly Dictionary<string, Edited> _edited = new(StringComparer.Ordinal);

    /// <summary>Files being fetched to be edited: "Edit" again meanwhile does nothing (a second copy would be one nobody watches).</summary>
    private readonly HashSet<string> _fetching = new(StringComparer.Ordinal);

    /// <summary>The files here in the temporary folder, as they came: one changed since is not deleted with the tab.</summary>
    private readonly Dictionary<string, FileStamp?> _came = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Folders handed over to Explorer (dragged out), and when: it copies from them for a while.</summary>
    private readonly List<(string Folder, DateTime At)> _draggedOut = [];
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _transferTimer;

    private readonly Button _backButton;
    private readonly Button _forwardButton;
    private readonly Button _upButton;
    private readonly Button _hiddenButton;
    private readonly TextBox _path = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 0) };
    private readonly ProgressBar _progress = new() { IsIndeterminate = true, Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Bottom };
    private readonly ListView _list = new();
    private readonly TextBlock _message = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, IsHitTestVisible = false };
    private readonly TextBlock _status = new() { FontSize = 12, Margin = new Thickness(13, 3, 13, 4) };
    private readonly InfoBar _bar = new() { IsClosable = true, IsOpen = false, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(12) };
    private readonly StackPanel _transferRows = new();
    private readonly Grid _transferBox = new() { Visibility = Visibility.Collapsed };

    private static readonly string[] ColumnNames = ["Files_ColName", "Files_ColSize", "Files_ColModified", "Files_ColPerms", "Files_ColOwner"];
    private static readonly FileSort[] SortColumns = [FileSort.Name, FileSort.Size, FileSort.Modified, FileSort.Permissions, FileSort.Owner];
    private readonly TextBlock[] _headers = new TextBlock[5];
    private FileSort _sort = FileSort.Name;
    private bool _descending;

    private IFileBackend? _files;
    private List<RemoteEntry> _entries = [];
    private string _dir = "";
    private string? _temp;
    private bool _connecting;
    private bool _closing;
    private bool _everConnected;
    private bool _draggingOut;
    private int _attempt;

    public FilesSessionView(MainWindow window, string nodeId, TypedSignIn? signIn = null)
    {
        _window = window;
        NodeId = nodeId;
        SignIn = signIn;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // toolbar
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // column names
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // the list
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // "7 items"
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // transfers

        // Toolbar: back, forward, up, refresh — the path — new folder, upload, hidden files.
        var bar = new Grid { Height = 40, Padding = new Thickness(6, 0, 6, 0) };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var nav = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _backButton = ToolButton("", L.T("Files_Back"), () => _ = GoBackAsync());
        _forwardButton = ToolButton("", L.T("Files_Forward"), () => _ = GoForwardAsync());
        _upButton = ToolButton("", L.T("Files_Up"), () => _ = GoUpAsync());
        nav.Children.Add(_backButton);
        nav.Children.Add(_forwardButton);
        nav.Children.Add(_upButton);
        nav.Children.Add(ToolButton("", L.T("Files_Refresh"), () => _ = RefreshAsync()));
        bar.Children.Add(nav);
        _path.KeyDown += Path_KeyDown;
        AutomationProperties.SetName(_path, L.T("Files_Path"));
        Grid.SetColumn(_path, 1);
        bar.Children.Add(_path);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        // "New folder": Orkestro's own icon, on its own folder (ConnectionIcons).
        var newFolder = ToolButton(ConnectionIcons.NewFolder, L.T("Files_NewFolder"), () => _ = NewFolderAsync());
        ((FontIcon)newFolder.Content).FontFamily = ConnectionIcons.Family;
        actions.Children.Add(newFolder);
        actions.Children.Add(ToolButton("", L.T("Files_Upload"), () => _ = PickAndUploadAsync()));
        _hiddenButton = ToolButton("", "", () => _ = ToggleHiddenAsync());
        actions.Children.Add(_hiddenButton);
        Grid.SetColumn(actions, 2);
        bar.Children.Add(actions);
        Grid.SetColumnSpan(_progress, 3);
        bar.Children.Add(_progress);
        Children.Add(bar);

        // The column names, over the list's columns.
        var header = RowGrid();
        header.Padding = new Thickness(13, 0, 13, 0);
        header.Height = 26;
        // A click on a column's name sorts by it; again: the other way round (▲ ▼), as in Orkestro Classic.
        for (var i = 0; i < ColumnNames.Length; i++)
        {
            var t = new TextBlock
            {
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Style = FormLook.Styled("OrkSecondaryText"),
                HorizontalAlignment = i == 1 ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                Margin = i == 1 ? new Thickness(0, 0, 12, 0) : new Thickness(0),
            };
            _headers[i] = t;
            var cell = new Border { Child = t, Background = SelectionLook.None };
            var column = SortColumns[i];
            cell.Tapped += (_, _) => SortBy(column);
            Grid.SetColumn(cell, i);
            header.Children.Add(cell);
        }
        UpdateHeaders();
        var headerBox = new Grid();
        headerBox.Children.Add(header);
        headerBox.Children.Add(new Border { Style = FormLook.Styled("OrkDivider"), VerticalAlignment = VerticalAlignment.Bottom });
        Grid.SetRow(headerBox, 1);
        Children.Add(headerBox);

        // The list: rows filled in code as they come on the screen (no bindings, virtualized).
        _list.SelectionMode = ListViewSelectionMode.Extended;
        _list.CanDragItems = true;
        _list.AllowDrop = true;
        _list.ItemTemplate = (DataTemplate)XamlReader.Load("<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"><Grid /></DataTemplate>");
        _list.ItemContainerStyle = ItemStyle();
        SelectionLook.ApplyToList(_list.Resources);
        _list.ContainerContentChanging += List_ContainerContentChanging;
        _list.SelectionChanged += List_SelectionChanged;
        _list.DoubleTapped += List_DoubleTapped;
        _list.RightTapped += List_RightTapped;
        _list.KeyDown += List_KeyDown;
        _list.DragItemsStarting += List_DragItemsStarting;
        _list.DragItemsCompleted += (_, _) => _draggingOut = false;
        _list.DragOver += List_DragOver;
        _list.Drop += List_Drop;
        Grid.SetRow(_list, 2);
        Children.Add(_list);
        _message.Style = FormLook.Styled("OrkSecondaryText");
        Grid.SetRow(_message, 2);
        Children.Add(_message);
        _bar.ActionButton = null;
        Grid.SetRow(_bar, 2);
        Children.Add(_bar);

        _status.Style = FormLook.Styled("OrkSecondaryText");
        Grid.SetRow(_status, 3);
        Children.Add(_status);

        // Transfers: what goes and what went, newest at the bottom.
        _transferBox.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _transferBox.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _transferBox.Children.Add(new Border { Style = FormLook.Styled("OrkDivider"), VerticalAlignment = VerticalAlignment.Top });
        var transfersHead = new Grid { Padding = new Thickness(13, 6, 9, 2) };
        transfersHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        transfersHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        transfersHead.Children.Add(new TextBlock { Text = L.T("Files_Transfers"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Style = FormLook.Styled("OrkSecondaryText") });
        var clear = new HyperlinkButton { Content = L.T("Files_Clear"), FontSize = 12, Padding = new Thickness(4, 0, 4, 0) };
        clear.Click += (_, _) => ClearTransfers();
        Grid.SetColumn(clear, 1);
        transfersHead.Children.Add(clear);
        _transferBox.Children.Add(transfersHead);
        var scroll = new ScrollViewer { MaxHeight = 140, Content = _transferRows, Padding = new Thickness(13, 0, 9, 6) };
        Grid.SetRow(scroll, 1);
        _transferBox.Children.Add(scroll);
        Grid.SetRow(_transferBox, 4);
        Children.Add(_transferBox);

        _transferTimer = DispatcherQueue.CreateTimer();
        _transferTimer.Interval = TimeSpan.FromMilliseconds(250);
        _transferTimer.Tick += (_, _) =>
        {
            foreach (var t in _transfers.Where(t => t.State == TransferState.Running)) Paint(t);
        };

        UpdateHiddenButton();
        UpdateButtons();
        Loaded += (_, _) =>
        {
            if (_attempt == 0) _ = ConnectAsync();
        };
    }

    public string? NodeId { get; }

    public TypedSignIn? SignIn { get; }

    // ---- the tab ----

    /// <summary>A new tab is a session being opened.</summary>
    public bool IsLive { get; private set; } = true;

    public event Action? LiveChanged;

    private void SetLive(bool live)
    {
        if (IsLive == live) return;
        IsLive = live;
        LiveChanged?.Invoke();
    }

    public void SetSelected(bool selected)
    {
        if (selected && _files is not null) DispatcherQueue.TryEnqueue(() => _list.Focus(FocusState.Programmatic));
    }

    public void UpdateNative()
    {
        // Nothing of its own outside the window.
    }

    public void Reconnect()
    {
        if (_closing) return;
        _ = ConnectAsync();
    }

    public void Close()
    {
        if (_closing) return;
        _closing = true;
        _life.Cancel();
        _transferTimer.Stop();
        foreach (var t in _transfers) t.Cancel.Cancel();
        // Before the edited files are let go of: which of the temporary files are still needed.
        var keep = FilesToKeep();
        foreach (var e in _edited.Values) e.Watcher.Dispose();
        _edited.Clear();
        _window.Vpn.Cancel(this);
        _window.Vpn.Release(this);
        var files = _files;
        _files = null;
        // An FTP or SFTP server can take a moment to say goodbye: not on the window's thread.
        if (files is not null) Afterwork.Run("files close", files.Dispose);
        if (_temp is { } temp) Afterwork.Run("files temporary folder", () => TempFiles.Clean(temp, keep));
        Log.Info("files closed");
    }

    /// <summary>
    /// The temporary files that stay when the tab closes (the next start takes them, a day later): an edit the server
    /// doesn't have, a file still open in the editor, one changed here after it was opened, and what Explorer may
    /// still be copying. Everything else goes with the tab (1.16): there may be passwords in it.
    /// </summary>
    private Func<FileInfo, bool> FilesToKeep()
    {
        var edited = _edited.Values.Where(e => e.File.Unsent || e.MayBeOpen()).Select(e => e.File.Local).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var watched = _edited.Values.Select(e => e.File.Local).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var came = _came.Where(c => !watched.Contains(c.Key)).ToDictionary(c => c.Key, c => c.Value, StringComparer.OrdinalIgnoreCase);
        var dragged = _draggedOut.Where(d => DateTime.UtcNow - d.At < TimeSpan.FromMinutes(10)).Select(d => d.Folder + Path.DirectorySeparatorChar).ToList();
        return file => edited.Contains(file.FullName)
            || (came.TryGetValue(file.FullName, out var stamp) && FileStamp.Of(file.FullName) != stamp)
            || dragged.Any(d => file.FullName.StartsWith(d, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// What closing this tab would cut short or lose, in words, to be asked about first (1.16); null: nothing.
    /// </summary>
    public string? Unfinished()
    {
        static string Names(IEnumerable<Edited> files)
        {
            var names = files.Select(e => RemotePath.Name(e.Remote)).ToList();
            return string.Join(", ", names.Take(5)) + (names.Count > 5 ? "…" : "");
        }
        var lines = new List<string>();
        var transfers = _transfers.Count(t => !t.OfEdited && t.State is TransferState.Queued or TransferState.Running);
        if (transfers > 0) lines.Add(L.F("Files_CloseTransfers", transfers));
        var unsent = _edited.Values.Where(e => e.File.Unsent).ToList();
        if (unsent.Count > 0) lines.Add(L.F("Files_CloseUnsent", Names(unsent)));
        var open = _edited.Values.Where(e => !e.File.Unsent && e.MayBeOpen()).ToList();
        if (open.Count > 0) lines.Add(L.F("Files_CloseEditing", Names(open)));
        return lines.Count > 0 ? string.Join("\n\n", lines) : null;
    }

    // ---- connecting ----

    private async Task ConnectAsync()
    {
        if (_connecting || _closing) return;
        var node = _window.FindNode(NodeId);
        if (node is null) return;
        _connecting = true;
        var attempt = ++_attempt;
        SetLive(true);
        try
        {
            _bar.IsOpen = false;
            ShowMessage(L.F("Session_ConnectingTo", node.Host));
            _progress.Visibility = Visibility.Visible;
            var vpn = await _window.Vpn.EnsureAsync(node, this, name => ShowMessage(L.F("Vpn_Step", name)));
            if (_closing || vpn.Cancelled) return;
            if (vpn.Error is not null)
            {
                Fail(L.T("Vpn_Failed"), vpn.Error);
                return;
            }
            // An SSH connection's "Open SFTP": the same server, its files over SSH.
            var protocol = node.Kind == NodeKind.Ssh ? "sftp" : node.Get("encryption") ?? "explicit";
            var user = node.Username;
            var password = _window.DecryptPassword(node);
            // SFTP needs both; FTP signs in anonymously with no user name, so only a missing password is asked for.
            var ask = protocol == "sftp" ? user.Length == 0 || password is null : user.Length > 0 && password is null;
            // "Connect as…": never the saved sign-in; asked for once, then the typed one (Reconnect too).
            if (SignIn is { } typed)
            {
                ask = !typed.IsTyped;
                user = typed.User;
                password = typed.IsTyped ? typed.Password : null;
            }
            if (ask)
            {
                var unreachable = await AddressCheck.RunAsync(node.Host, node.Port, vpn.Fresh);
                if (_closing) return;
                if (unreachable is not null)
                {
                    Fail(L.T("Session_Failed"), unreachable);
                    return;
                }
                var c = await Dialogs.CredentialsAsync(node.Host, withDomain: false, user, "");
                if (_closing) return;
                if (c is null)
                {
                    // Cancelled: a tab never connected closes (as Remote Desktop's); otherwise it says the session ended.
                    if (!_everConnected) _window.CloseTab(this);
                    else Fail(L.T("Session_Ended"), "");
                    return;
                }
                user = c.Value.User;
                password = c.Value.Password;
                if (SignIn is { } typedNow)
                {
                    typedNow.Set(user, "", password);
                    _window.SignInTyped();
                }
            }
            ShowMessage(L.F("Session_ConnectingTo", node.Host));
            var server = new FileServer(node.Host, node.Port, protocol, user, password ?? "", _window.Settings.FilesParallel);
            var checkKeys = TrustCheck.HostKeyCheckOn(node, _window.Settings);
            Func<CertificateInfo, bool>? checkCertificate = protocol is "explicit" or "implicit" && TrustCheck.CertificateCheckOn(node, _window.Settings)
                ? info => TrustCheck.Ask(DispatcherQueue, () => TrustCheck.CertificateAsync(_window, info))
                : null;
            var files = await FileBackends.ConnectAsync(server,
                info => !checkKeys || TrustCheck.Ask(DispatcherQueue, () => TrustCheck.HostKeyAsync(_window, info)),
                checkCertificate, _life.Token);
            if (_closing || attempt != _attempt)
            {
                _ = Task.Run(files.Dispose);
                return;
            }
            var old = _files;
            _files = files;
            if (old is not null) _ = Task.Run(old.Dispose);
            _everConnected = true;
            Log.Info($"files connected ({protocol})");
            var start = _dir.Length > 0 ? _dir : node.Get("startDir") is { Length: > 0 } dir ? dir : files.Home;
            await NavigateAsync(start, remember: false);
        }
        catch (Exception e) when (!_closing)
        {
            Log.Error("files connect", e);
            var key = FileBackends.Explain(e);
            Fail(L.T("Session_Failed"), key.Length > 0 ? L.T(key) : e.Message);
        }
        catch (Exception)
        {
            // the tab closed meanwhile
        }
        finally
        {
            _connecting = false;
            if (!_closing) _progress.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>The session is gone (or never came): the bar says why, with Reconnect.</summary>
    private void Fail(string title, string message)
    {
        SetLive(false);
        ShowMessage("");
        _bar.Title = title;
        _bar.Message = message;
        _bar.Severity = InfoBarSeverity.Error;
        var again = new Button { Content = L.T("Session_Reconnect") };
        again.Click += (_, _) => _ = ConnectAsync();
        _bar.ActionButton = again;
        _bar.IsOpen = true;
    }

    /// <summary>One thing went wrong: said in the bar; when the connection is gone, Reconnect.</summary>
    private void OperationFailed(Exception e)
    {
        if (_closing) return;
        Log.Error("files", e);
        var key = FileBackends.Explain(e);
        var text = key.Length > 0 ? L.T(key) : e.Message;
        if (_files is { IsConnected: false })
        {
            Fail(L.T("Session_Ended"), text);
            return;
        }
        _bar.Title = L.T("Files_Failed");
        _bar.Message = text;
        _bar.Severity = InfoBarSeverity.Warning;
        _bar.ActionButton = null;
        _bar.IsOpen = true;
    }

    private void ShowMessage(string text)
    {
        _message.Text = text;
        _message.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---- folders ----

    private async Task NavigateAsync(string path, bool remember = true, string? select = null)
    {
        if (_files is not { } files || _closing) return;
        var target = path.Trim().Length > 0 ? path.Trim() : files.Home;
        _progress.Visibility = Visibility.Visible;
        try
        {
            var list = await files.ListAsync(target, _life.Token);
            if (_closing) return;
            if (remember && _dir.Length > 0 && _dir != target)
            {
                _back.Push(_dir);
                _forward.Clear();
            }
            _dir = target;
            _entries = list.ToList();
            _bar.IsOpen = false;
            ShowEntries(select);
            SetLive(true);
        }
        catch (Exception e) when (!_closing)
        {
            OperationFailed(e);
        }
        catch (Exception)
        {
            // the tab closed meanwhile
        }
        finally
        {
            if (!_closing)
            {
                _progress.Visibility = Visibility.Collapsed;
                _path.Text = _dir;
                UpdateButtons();
            }
        }
    }

    private Task RefreshAsync(string? select = null) => NavigateAsync(_dir, remember: false, select: select ?? SelectedNames().FirstOrDefault());

    private async Task GoBackAsync()
    {
        if (_back.Count == 0) return;
        var to = _back.Pop();
        _forward.Push(_dir);
        await NavigateAsync(to, remember: false);
    }

    private async Task GoForwardAsync()
    {
        if (_forward.Count == 0) return;
        var to = _forward.Pop();
        _back.Push(_dir);
        await NavigateAsync(to, remember: false);
    }

    private async Task GoUpAsync()
    {
        var up = RemotePath.Parent(_dir);
        if (up.Length == 0 || up == _dir) return;
        await NavigateAsync(up, select: RemotePath.Name(_dir));
    }

    private void UpdateButtons()
    {
        _backButton.IsEnabled = _back.Count > 0;
        _forwardButton.IsEnabled = _forward.Count > 0;
        var up = RemotePath.Parent(_dir);
        _upButton.IsEnabled = up.Length > 0 && up != _dir;
    }

    private void Path_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            _ = NavigateAsync(_path.Text);
        }
        else if (e.Key == VirtualKey.Escape)
        {
            e.Handled = true;
            _path.Text = _dir;
            _list.Focus(FocusState.Programmatic);
        }
    }

    private async Task ToggleHiddenAsync()
    {
        _window.Settings.FilesShowHidden = !_window.Settings.FilesShowHidden;
        UpdateHiddenButton();
        ShowEntries(SelectedNames().FirstOrDefault());
        await _window.SaveAsync();
    }

    private void UpdateHiddenButton()
    {
        var shown = _window.Settings.FilesShowHidden;
        ((FontIcon)_hiddenButton.Content).Glyph = shown ? "" : "";
        var tip = shown ? L.T("Files_HideHidden") : L.T("Files_ShowHidden");
        ToolTipService.SetToolTip(_hiddenButton, tip);
        AutomationProperties.SetName(_hiddenButton, tip);
    }

    private void SortBy(FileSort column)
    {
        if (column == _sort) _descending = !_descending;
        else
        {
            _sort = column;
            _descending = false;
        }
        UpdateHeaders();
        ShowEntries(SelectedNames().FirstOrDefault());
    }

    private void UpdateHeaders()
    {
        for (var i = 0; i < _headers.Length; i++)
        {
            var name = L.T(ColumnNames[i]);
            _headers[i].Text = SortColumns[i] == _sort ? name + (_descending ? " ▼" : " ▲") : name;
        }
    }

    private void ShowEntries(string? select = null)
    {
        var rows = FileFormat.Sorted(_entries, _window.Settings.FilesShowHidden, _sort, _descending).Select(e => new FileRow(e)).ToList();
        _list.ItemsSource = rows;
        _status.Text = L.P("Files_Items", rows.Count);
        ShowMessage(rows.Count == 0 ? L.T("Files_Empty") : "");
        if (select is not null && rows.FirstOrDefault(r => r.Entry.Name == select) is { } row)
        {
            _list.SelectedItem = row;
            _list.ScrollIntoView(row);
        }
    }

    private List<RemoteEntry> Selected() => _list.SelectedItems.OfType<FileRow>().Select(r => r.Entry).ToList();

    private List<string> SelectedNames() => Selected().Select(e => e.Name).ToList();

    // ---- the rows ----

    private static Grid RowGrid()
    {
        var grid = new Grid();
        foreach (var width in Columns) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        return grid;
    }

    private static Style ItemStyle()
    {
        var style = new Style(typeof(ListViewItem));
        if (Application.Current.Resources.TryGetValue("DefaultListViewItemStyle", out var based) && based is Style b) style.BasedOn = b;
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
        style.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(4, 0, 4, 0)));
        style.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 0d));
        style.Setters.Add(new Setter(FrameworkElement.HeightProperty, RowHeight));
        style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
        style.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Stretch));
        return style;
    }

    private void List_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.InRecycleQueue || args.Item is not FileRow row || args.ItemContainer.ContentTemplateRoot is not Grid grid) return;
        if (grid.Children.Count == 0) BuildRow(grid);
        FillRow(grid, row);
        args.Handled = true;
    }

    private static void BuildRow(Grid grid)
    {
        foreach (var width in Columns) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        grid.Padding = new Thickness(8, 0, 8, 0);
        grid.BorderThickness = new Thickness(1);
        grid.CornerRadius = new CornerRadius(4);
        var name = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        name.Children.Add(new FontIcon { FontSize = 16 });
        name.Children.Add(new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
        grid.Children.Add(name);
        for (var i = 1; i < Columns.Length; i++)
        {
            var t = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Style = FormLook.Styled("OrkSecondaryText"),
                HorizontalAlignment = i == 1 ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                Margin = i == 1 ? new Thickness(0, 0, 12, 0) : new Thickness(0),
            };
            if (i == 3) t.FontFamily = new FontFamily("Consolas"); // rwxr-xr-x in columns
            Grid.SetColumn(t, i);
            grid.Children.Add(t);
        }
    }

    private static readonly string[] SizeUnitKeys = ["Size_B", "Size_KB", "Size_MB", "Size_GB", "Size_TB"];

    private static string SizeText(long bytes) => FileFormat.Size(bytes, SizeUnitKeys.Select(L.T).ToArray(), CultureInfo.CurrentCulture);

    /// <summary>Windows' icon font (the value of WinUI's SymbolThemeFontFamily).</summary>
    private static readonly FontFamily SymbolFont = new("Segoe Fluent Icons,Segoe MDL2 Assets");

    private static void FillRow(Grid grid, FileRow row)
    {
        var e = row.Entry;
        var name = (StackPanel)grid.Children[0];
        var icon = (FontIcon)name.Children[0];
        // Folders: Orkestro's own folder, as in the tree; links and files: Windows' icons. Rows are reused:
        // the font is set both ways.
        if (e.IsDirectory)
        {
            icon.FontFamily = ConnectionIcons.Family;
            icon.Glyph = ConnectionIcons.Folder;
        }
        else
        {
            icon.FontFamily = SymbolFont;
            icon.Glyph = e.IsLink ? "\uE71B" : "\uE8A5";
        }
        icon.Foreground = e.IsDirectory ? ListLook.Current.IconFor(NodeKind.Folder) : ListLook.Current.IconFor(NodeKind.Ftp);
        var text = (TextBlock)name.Children[1];
        text.Text = e.Name;
        text.FontSize = ListLook.Current.FontSize;
        text.Opacity = e.IsHidden ? 0.6 : 1;
        ((TextBlock)grid.Children[1]).Text = e.IsDirectory ? "" : SizeText(e.Size);
        ((TextBlock)grid.Children[2]).Text = e.Modified is { } m ? m.ToString("g", CultureInfo.CurrentCulture) : "";
        ((TextBlock)grid.Children[3]).Text = FileFormat.Permissions(e.Mode);
        ((TextBlock)grid.Children[4]).Text = e.Owner;
        Paint(grid, row);
    }

    private static void Paint(Grid grid, FileRow row)
    {
        grid.Background = row.IsSelected ? SelectionLook.Fill : SelectionLook.None;
        grid.BorderBrush = row.IsSelected ? SelectionLook.Border : SelectionLook.None;
    }

    private void List_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        foreach (var row in e.RemovedItems.OfType<FileRow>()) Repaint(row, false);
        foreach (var row in e.AddedItems.OfType<FileRow>()) Repaint(row, true);
    }

    private void Repaint(FileRow row, bool selected)
    {
        row.IsSelected = selected;
        if (_list.ContainerFromItem(row) is ListViewItem { ContentTemplateRoot: Grid grid }) Paint(grid, row);
    }

    /// <summary>The row under a click (null: the empty part of the list).</summary>
    private FileRow? RowAt(object? source)
    {
        var at = source as DependencyObject;
        while (at is not null and not ListViewItem) at = VisualTreeHelper.GetParent(at);
        return at is ListViewItem item ? _list.ItemFromContainer(item) as FileRow : null;
    }

    private void List_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (RowAt(e.OriginalSource) is not { } row) return;
        e.Handled = true;
        _ = ActivateAsync(row.Entry);
    }

    private void List_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        var selected = Selected();
        switch (e.Key)
        {
            case VirtualKey.Enter when selected.Count == 1:
                e.Handled = true;
                _ = ActivateAsync(selected[0]);
                break;
            case VirtualKey.Back:
                e.Handled = true;
                _ = GoUpAsync();
                break;
            case VirtualKey.F2 when selected.Count == 1:
                e.Handled = true;
                _ = RenameAsync(selected[0]);
                break;
            case VirtualKey.Delete when selected.Count > 0:
                e.Handled = true;
                _ = DeleteAsync(selected);
                break;
            case VirtualKey.F5:
                e.Handled = true;
                _ = RefreshAsync();
                break;
        }
    }

    // ---- the right-click menu (Orkestro Classic's items) ----

    private void List_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (_files is null) return;
        e.Handled = true;
        var row = RowAt(e.OriginalSource);
        if (row is not null && !row.IsSelected)
        {
            _list.SelectedItems.Clear();
            _list.SelectedItem = row;
        }
        var menu = row is null ? FolderMenu() : EntryMenu(Selected());
        menu.ShouldConstrainToRootBounds = false;
        Menus.Prepare(menu);
        var target = e.OriginalSource as FrameworkElement ?? _list;
        menu.ShowAt(target, new Microsoft.UI.Xaml.Controls.Primitives.FlyoutShowOptions { Position = e.GetPosition(target) });
    }

    private static MenuFlyoutItem Item(string text, Action click, string keys = "", bool enabled = true)
    {
        var item = new MenuFlyoutItem { Text = text, IsEnabled = enabled };
        if (keys.Length > 0) item.KeyboardAcceleratorTextOverride = keys;
        item.Click += (_, _) => click();
        return item;
    }

    private MenuFlyout EntryMenu(List<RemoteEntry> entries)
    {
        var menu = new MenuFlyout();
        var one = entries.Count == 1 ? entries[0] : null;
        var file = one is { IsDirectory: false };
        menu.Items.Add(Item(L.T("Files_Edit"), () => _ = EditAsync(one!), L.T("Files_EditHint"), file));
        menu.Items.Add(Item(L.T("Files_Open"), () => _ = OpenAsync(one!), "", one is not null));
        menu.Items.Add(Item(L.T("Files_Download"), () => _ = DownloadAsync(entries)));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Item(L.T("Files_Rename"), () => _ = RenameAsync(one!), "F2", one is not null));
        menu.Items.Add(Item(L.T("Files_Perms"), () => _ = ChangeModeAsync(one!), "", one is not null));
        menu.Items.Add(Item(L.T("Files_CopyPath"), () => CopyPath(string.Join("\n", entries.Select(x => x.Path)))));
        if (_files is { IsSftp: true })
            menu.Items.Add(Item(L.T("Files_OpenTerminal"), () => OpenTerminal(one is { IsDirectory: true } ? one.Path : _dir)));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Item(L.T("Files_Delete"), () => _ = DeleteAsync(entries), "Del"));
        return menu;
    }

    private MenuFlyout FolderMenu()
    {
        var menu = new MenuFlyout();
        menu.Items.Add(Item(L.T("Files_NewFolder"), () => _ = NewFolderAsync()));
        menu.Items.Add(Item(L.T("Files_Upload"), () => _ = PickAndUploadAsync()));
        menu.Items.Add(Item(L.T("Files_Refresh"), () => _ = RefreshAsync(), "F5"));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Item(L.T("Files_CopyPath"), () => CopyPath(_dir)));
        if (_files is { IsSftp: true }) menu.Items.Add(Item(L.T("Files_OpenTerminal"), () => OpenTerminal(_dir)));
        return menu;
    }

    private void CopyPath(string text)
    {
        var package = new DataPackage();
        package.SetText(text);
        Clipboard.SetContent(package);
        _window.ShowStatus(L.T("Files_PathCopied"), InfoBarSeverity.Success);
    }

    private void OpenTerminal(string dir)
    {
        if (NodeId is not null) _window.OpenTerminal(NodeId, dir, SignIn);
    }

    // ---- commands ----

    private async Task NewFolderAsync()
    {
        if (_files is not { } files) return;
        var name = await Dialogs.TextAsync(L.T("Files_NewFolder"), L.T("Files_FolderName"), "", L.T("Common_Ok"),
            t => RemotePath.IsValidName(t) ? null : L.T("Files_InvalidName"));
        if (name is null) return;
        try
        {
            await files.CreateFolderAsync(RemotePath.Combine(_dir, name), _life.Token);
            await RefreshAsync(name);
        }
        catch (Exception e)
        {
            OperationFailed(e);
        }
    }

    private async Task RenameAsync(RemoteEntry entry)
    {
        if (_files is not { } files) return;
        var stem = entry.IsDirectory ? entry.Name.Length : Path.GetFileNameWithoutExtension(entry.Name).Length;
        var name = await Dialogs.TextAsync(L.T("Files_RenameTitle"), L.T("Files_NewName"), entry.Name, L.T("Common_Ok"),
            t => RemotePath.IsValidName(t) ? null : L.T("Files_InvalidName"), stem == 0 ? -1 : stem);
        if (name is null || name == entry.Name) return;
        try
        {
            await files.RenameAsync(entry.Path, RemotePath.Combine(RemotePath.Parent(entry.Path), name), _life.Token);
            await RefreshAsync(name);
        }
        catch (Exception e)
        {
            OperationFailed(e);
        }
    }

    private async Task ChangeModeAsync(RemoteEntry entry)
    {
        if (_files is not { } files) return;
        var text = await Dialogs.TextAsync(L.F("Files_PermsTitle", entry.Name), L.T("Files_PermsHint"),
            entry.Mode is { } m ? FileFormat.Octal(m) : entry.IsDirectory ? "755" : "644", L.T("Common_Ok"),
            t => FileFormat.ParseMode(t) is null ? L.T("Files_PermsInvalid") : null);
        if (text is null || FileFormat.ParseMode(text) is not { } mode) return;
        try
        {
            await files.ChangeModeAsync(entry.Path, mode, _life.Token);
            await RefreshAsync(entry.Name);
        }
        catch (Exception e)
        {
            OperationFailed(e);
        }
    }

    private async Task DeleteAsync(List<RemoteEntry> entries)
    {
        if (_files is not { } files || entries.Count == 0) return;
        var question = entries.Count == 1 ? L.F("Files_ConfirmDelete", entries[0].Name) : L.F("Files_ConfirmDeleteMany", entries.Count);
        if (!await Dialogs.ConfirmAsync(L.T("Files_Delete"), question, L.T("Files_Delete"))) return;
        try
        {
            foreach (var e in entries)
            {
                if (e.IsDirectory && !e.IsLink) await files.DeleteFolderAsync(e.Path, _life.Token);
                else await files.DeleteFileAsync(e.Path, _life.Token);
            }
        }
        catch (Exception e)
        {
            OperationFailed(e);
        }
        await RefreshAsync();
    }

    /// <summary>
    /// A double-click or Enter: a folder opens (a link is tried as a folder first); a file as
    /// Settings → FTP/SFTP says: in its program, edited, downloaded, or text edited and the rest downloaded.
    /// </summary>
    private async Task ActivateAsync(RemoteEntry entry)
    {
        if (await OpenedAsFolderAsync(entry)) return;
        switch (_window.Settings.FilesDoubleClick)
        {
            case "edit":
                await EditAsync(entry);
                break;
            case "download":
                await DownloadAsync([entry]);
                break;
            case "auto" when FileFormat.IsBinary(entry.Name):
                await DownloadAsync([entry]);
                break;
            case "auto":
                await EditAsync(entry);
                break;
            default:
                await OpenAsync(entry);
                break;
        }
    }

    private async Task<bool> OpenedAsFolderAsync(RemoteEntry entry)
    {
        if (_files is not { } files) return true;
        if (entry.IsDirectory)
        {
            await NavigateAsync(entry.Path);
            return true;
        }
        if (!entry.IsLink) return false;
        try
        {
            if (!await files.IsFolderAsync(entry.Path, _life.Token)) return false;
            await NavigateAsync(entry.Path);
            return true;
        }
        catch (Exception)
        {
            return false; // not a folder: a file
        }
    }

    /// <summary>"Open": a folder opens; a file opens in its program (downloaded to a temporary folder).</summary>
    private async Task OpenAsync(RemoteEntry entry)
    {
        if (await OpenedAsFolderAsync(entry)) return;
        var local = await DownloadToTempAsync(entry);
        if (local is null) return;
        try
        {
            Process.Start(new ProcessStartInfo(local) { UseShellExecute = true });
        }
        catch (Exception e)
        {
            Log.Error("files open", e);
            await Dialogs.MessageAsync(L.T("Files_Failed"), e.Message);
        }
    }

    /// <summary>
    /// In the editor of Settings (Notepad out of the box); every save is sent back to the server. A file already being
    /// edited comes from the server again, unless this computer has a save the server doesn't have: that one opens.
    /// </summary>
    private async Task EditAsync(RemoteEntry entry)
    {
        if (_files is null) return;
        if (_edited.TryGetValue(entry.Path, out var edited) && edited.File.Unsent)
        {
            SendEdited(edited);
            await StartEditorAsync(edited);
            return;
        }
        if (!_fetching.Add(entry.Path)) return;
        try
        {
            // Into a folder of its own: until it is here, the copy being edited stays as it is (1.16; a download that
            // failed took it away, and its later saves were not sent any more).
            if (await DownloadToTempAsync(entry) is not { } local || _closing) return;
            if (edited is null)
            {
                edited = Watch(entry.Path, local);
            }
            else if (edited.File.Unsent)
            {
                Log.Info("files: saved while the server's copy was on its way, the save stays");
            }
            else
            {
                try
                {
                    File.Move(local, edited.File.Local, overwrite: true);
                    edited.File.Downloaded();
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // Its editor holds it: nothing has changed.
                    Log.Error("files edit again", e);
                    await Dialogs.MessageAsync(L.T("Files_Failed"), e.Message);
                    return;
                }
            }
        }
        finally
        {
            _fetching.Remove(entry.Path);
        }
        await StartEditorAsync(edited);
    }

    /// <summary>Its saves go back to the server from now on.</summary>
    private Edited Watch(string remote, string local)
    {
        var watcher = new FileSystemWatcher(Path.GetDirectoryName(local)!, Path.GetFileName(local))
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
        };
        var edited = new Edited(remote, new EditedFile(local), watcher);
        // A moment after the last write: some editors write a file in several steps. What a download itself wrote is no
        // save: the file is then as it came (EditedFile).
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(800);
        timer.IsRepeating = false;
        timer.Tick += (_, _) => SendEdited(edited);
        void Changed(object? s, FileSystemEventArgs a) => DispatcherQueue.TryEnqueue(() =>
        {
            if (!_closing) timer.Start();
        });
        watcher.Changed += Changed;
        watcher.Created += Changed;
        watcher.Renamed += (s, a) => Changed(s, a);
        watcher.EnableRaisingEvents = true;
        _edited[remote] = edited;
        return edited;
    }

    private async Task StartEditorAsync(Edited edited)
    {
        try
        {
            // Settings → FTP/SFTP → the editor; Notepad when none is chosen (or it is gone).
            var editor = _window.Settings.FilesEditor;
            if (editor.Length == 0 || !File.Exists(editor)) editor = "notepad.exe";
            edited.Started(editor, Process.Start(new ProcessStartInfo(editor) { ArgumentList = { edited.File.Local }, UseShellExecute = false }));
        }
        catch (Exception e)
        {
            Log.Error("files edit", e);
            await Dialogs.MessageAsync(L.T("Files_Failed"), e.Message);
        }
    }

    private void SendEdited(Edited edited)
    {
        if (_closing) return;
        _ = edited.File.SendAsync(async () =>
        {
            if (_closing) return false;
            Log.Info("files: an edited file saved, sent back");
            var t = AddTransfer(RemotePath.Name(edited.Remote), upload: true, ofEdited: true);
            return await RunAsync(t, async (files, ct) =>
            {
                t.Total = new FileInfo(edited.File.Local).Length;
                // Notepad may still hold the file a moment: read it the way it allows.
                await using var stream = await OpenSharedAsync(edited.File.Local, ct);
                await files.UploadAsync(stream, edited.Remote, n => t.Done = n, ct);
            }, after: () => RefreshIfShown(RemotePath.Parent(edited.Remote)));
        });
    }

    private static async Task<FileStream> OpenSharedAsync(string path, CancellationToken ct)
    {
        for (var i = 0; ; i++)
        {
            try
            {
                return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            }
            catch (IOException) when (i < 10)
            {
                await Task.Delay(200, ct);
            }
        }
    }

    // ---- downloads ----

    private async Task DownloadAsync(List<RemoteEntry> entries)
    {
        if (entries.Count == 0 || await DownloadFolderAsync() is not { } folder) return;
        foreach (var e in entries) _ = DownloadToAsync(e, folder, reveal: true);
    }

    /// <summary>Settings → FTP/SFTP → where downloads go: Downloads, a folder of one's own, or asked each time (null: cancelled).</summary>
    private async Task<string?> DownloadFolderAsync()
    {
        var s = _window.Settings;
        if (s.FilesDownloadMode == "custom" && Directory.Exists(s.FilesDownloadDir)) return s.FilesDownloadDir;
        if (s.FilesDownloadMode != "ask") return DownloadsFolder();
        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.Downloads };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, _window.Hwnd);
        var folder = await picker.PickSingleFolderAsync();
        return folder?.Path;
    }

    /// <summary>A file (or a folder with all that is in it) into a folder here; its path, or null when it did not come.</summary>
    private async Task<string?> DownloadToAsync(RemoteEntry entry, string folder, bool reveal)
    {
        var local = Path.Combine(folder, LocalNames.Free(LocalNames.Safe(entry.Name), n => File.Exists(Path.Combine(folder, n)) || Directory.Exists(Path.Combine(folder, n))));
        var t = AddTransfer(entry.Name, upload: false);
        var ok = await RunAsync(t, async (files, ct) =>
        {
            if (!entry.IsDirectory)
            {
                t.Total = entry.Size;
                await DownloadFileAsync(files, entry.Path, local, n => t.Done = n, ct);
                return;
            }
            // A folder: what is in it first (to know how much), then file after file.
            var all = new List<(RemoteEntry Entry, string Local)>();
            await CollectAsync(files, entry.Path, local, all, ct);
            t.Total = all.Where(a => !a.Entry.IsDirectory).Sum(a => Math.Max(0, a.Entry.Size));
            Directory.CreateDirectory(local);
            long before = 0;
            foreach (var (e, path) in all)
            {
                if (e.IsDirectory)
                {
                    Directory.CreateDirectory(path);
                    continue;
                }
                var start = before;
                await DownloadFileAsync(files, e.Path, path, n => t.Done = start + n, ct);
                before += Math.Max(0, e.Size);
            }
        });
        if (!ok) return null;
        if (reveal) t.LocalPath = local;
        Paint(t);
        return local;
    }

    private async Task CollectAsync(IFileBackend files, string remote, string local, List<(RemoteEntry, string)> all, CancellationToken ct)
    {
        foreach (var e in await files.ListAsync(remote, ct))
        {
            var path = Path.Combine(local, LocalNames.Safe(e.Name));
            all.Add((e, path));
            if (e.IsDirectory && !e.IsLink) await CollectAsync(files, e.Path, path, all, ct);
        }
    }

    private static async Task DownloadFileAsync(IFileBackend files, string remote, string local, Action<long> progress, CancellationToken ct)
    {
        try
        {
            await using var stream = new FileStream(local, FileMode.Create, FileAccess.Write, FileShare.None);
            await files.DownloadAsync(remote, stream, progress, ct);
        }
        catch (Exception)
        {
            // A half-written file is not left behind.
            try
            {
                File.Delete(local);
            }
            catch (Exception)
            {
                // it stays
            }
            throw;
        }
    }

    /// <summary>A new folder in this tab's temporary one (one for each file, so names never clash).</summary>
    private string NewTempFolder()
    {
        _temp ??= Path.Combine(AppPaths.TempFiles, Guid.NewGuid().ToString("N")[..12]);
        var folder = Path.Combine(_temp, Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>Into this tab's temporary folder.</summary>
    private async Task<string?> DownloadToTempAsync(RemoteEntry entry)
    {
        var folder = NewTempFolder();
        var local = Path.Combine(folder, LocalNames.Safe(entry.Name));
        var t = AddTransfer(entry.Name, upload: false);
        var ok = await RunAsync(t, async (files, ct) =>
        {
            t.Total = entry.Size;
            await DownloadFileAsync(files, entry.Path, local, n => t.Done = n, ct);
        });
        if (!ok) return null;
        _came[local] = FileStamp.Of(local);
        return local;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out string path);

    /// <summary>The user's Downloads folder (wherever it was moved to).</summary>
    private static string DownloadsFolder()
    {
        try
        {
            if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out var path) == 0 && Directory.Exists(path)) return path;
        }
        catch (Exception e)
        {
            Log.Error("downloads folder", e);
        }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }

    // ---- uploads ----

    private async Task PickAndUploadAsync()
    {
        if (_files is null) return;
        var picker = new FileOpenPicker();
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, _window.Hwnd);
        var picked = await picker.PickMultipleFilesAsync();
        if (picked is null || picked.Count == 0) return;
        await UploadAsync(picked.Select(f => f.Path).ToList(), _dir);
    }

    /// <summary>Files and folders from this computer into a folder of the server (asked first if names are taken).</summary>
    private async Task UploadAsync(List<string> paths, string folder)
    {
        if (_files is null || paths.Count == 0) return;
        // Names already there: Settings → FTP/SFTP says replace, skip, or ask (what is inside a folder is always replaced).
        if (folder == _dir)
        {
            static string NameOf(string p) => Path.GetFileName(p.TrimEnd(Path.DirectorySeparatorChar));
            var taken = paths.Where(p => _entries.Any(e => e.Name == NameOf(p))).ToList();
            if (taken.Count > 0)
            {
                var choice = _window.Settings.FilesConflict;
                if (choice == "ask")
                {
                    var names = string.Join("\n", taken.Take(10).Select(NameOf)) + (taken.Count > 10 ? "\n…" : "");
                    var answer = await Dialogs.ChoiceAsync(L.T("Files_ReplaceTitle"), L.F("Files_ReplaceText", folder, names), L.T("Files_Replace"), L.T("Files_Skip"));
                    if (answer == ContentDialogResult.None) return;
                    choice = answer == ContentDialogResult.Primary ? "replace" : "skip";
                }
                if (choice == "skip") paths = paths.Except(taken).ToList();
                if (paths.Count == 0) return;
            }
        }
        foreach (var path in paths)
        {
            var name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar));
            var remote = RemotePath.Combine(folder, name);
            var t = AddTransfer(name, upload: true);
            _ = RunAsync(t, async (files, ct) =>
            {
                if (File.Exists(path))
                {
                    t.Total = new FileInfo(path).Length;
                    await using var stream = File.OpenRead(path);
                    await files.UploadAsync(stream, remote, n => t.Done = n, ct);
                    return;
                }
                if (!Directory.Exists(path)) return;
                var all = Directory.EnumerateFileSystemEntries(path, "*", SearchOption.AllDirectories).ToList();
                t.Total = all.Where(File.Exists).Sum(f => new FileInfo(f).Length);
                if (!await files.ExistsAsync(remote, ct)) await files.CreateFolderAsync(remote, ct);
                long before = 0;
                foreach (var item in all.OrderBy(p => p.Length))
                {
                    var relative = Path.GetRelativePath(path, item).Replace(Path.DirectorySeparatorChar, '/');
                    var target = RemotePath.Combine(remote, relative);
                    if (Directory.Exists(item))
                    {
                        if (!await files.ExistsAsync(target, ct)) await files.CreateFolderAsync(target, ct);
                        continue;
                    }
                    var start = before;
                    await using var stream = File.OpenRead(item);
                    await files.UploadAsync(stream, target, n => t.Done = start + n, ct);
                    before += new FileInfo(item).Length;
                }
            }, after: () => RefreshIfShown(folder));
        }
    }

    private void RefreshIfShown(string folder)
    {
        if (!_closing && RemotePath.Trim(folder) == RemotePath.Trim(_dir)) _ = RefreshAsync();
    }

    // ---- drag and drop ----

    /// <summary>Into Explorer: the files come down when they are dropped (into a temporary folder Explorer copies from).</summary>
    private void List_DragItemsStarting(object sender, DragItemsStartingEventArgs e)
    {
        var entries = e.Items.OfType<FileRow>().Select(r => r.Entry).ToList();
        if (_files is null || entries.Count == 0)
        {
            e.Cancel = true;
            return;
        }
        _draggingOut = true;
        e.Data.RequestedOperation = DataPackageOperation.Copy;
        e.Data.SetDataProvider(StandardDataFormats.StorageItems, request =>
        {
            var deferral = request.GetDeferral();
            DispatcherQueue.TryEnqueue(async () =>
            {
                try
                {
                    var folder = NewTempFolder();
                    var items = new List<IStorageItem>();
                    foreach (var entry in entries)
                    {
                        var local = await DownloadToAsync(entry, folder, reveal: false);
                        if (local is null) continue;
                        items.Add(entry.IsDirectory ? await StorageFolder.GetFolderFromPathAsync(local) : await StorageFile.GetFileFromPathAsync(local));
                    }
                    request.SetData(items);
                    _draggedOut.Add((folder, DateTime.UtcNow));
                    Log.Info($"files dragged out: {items.Count}");
                }
                catch (Exception ex)
                {
                    Log.Error("files drag out", ex);
                }
                finally
                {
                    deferral.Complete();
                }
            });
        });
    }

    private void List_DragOver(object sender, DragEventArgs e)
    {
        if (_files is null || _draggingOut || !e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        e.AcceptedOperation = DataPackageOperation.Copy;
        e.DragUIOverride.Caption = L.F("Files_DropHint", _dir);
    }

    private async void List_Drop(object sender, DragEventArgs e)
    {
        if (_files is null || _draggingOut || !e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        var deferral = e.GetDeferral();
        List<string> paths;
        try
        {
            paths = (await e.DataView.GetStorageItemsAsync()).Select(i => i.Path).Where(p => !string.IsNullOrEmpty(p)).ToList();
        }
        catch (Exception ex)
        {
            Log.Error("files drop", ex);
            return;
        }
        finally
        {
            deferral.Complete();
        }
        await UploadAsync(paths, _dir);
    }

    // ---- transfers ----

    private enum TransferState
    {
        Queued,
        Running,
        Done,
        Failed,
        Canceled,
    }

    private sealed class Transfer
    {
        public required string Name { get; init; }
        public bool Upload { get; init; }
        /// <summary>A save of a file being edited here.</summary>
        public bool OfEdited { get; init; }
        public long Total { get; set; } = -1;
        private long _done;
        public long Done
        {
            get => Interlocked.Read(ref _done);
            set => Interlocked.Exchange(ref _done, value);
        }
        public TransferState State { get; set; } = TransferState.Queued;
        public string Error { get; set; } = "";
        public string? LocalPath { get; set; }
        public DateTime Started { get; set; }
        public CancellationTokenSource Cancel { get; } = new();
        public Grid Row { get; } = new() { ColumnSpacing = 8, Height = 24, Background = SelectionLook.None };
        public TextBlock Status { get; } = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        public ProgressBar Bar { get; } = new() { Height = 3, MinHeight = 3, Maximum = 1, Visibility = Visibility.Collapsed, Margin = new Thickness(22, 0, 0, 2) };
        public HyperlinkButton CancelLink { get; } = new() { FontSize = 12, Padding = new Thickness(4, 0, 4, 0) };
    }

    /// <summary>A server's file being edited here, the editor it is open in, and what watches for its saves.</summary>
    private sealed class Edited(string remote, EditedFile file, FileSystemWatcher watcher)
    {
        private Process? _editor;
        private DateTime _started;
        private string _program = "";

        public string Remote { get; } = remote;
        public EditedFile File { get; } = file;
        public FileSystemWatcher Watcher { get; } = watcher;

        public void Started(string program, Process? editor)
        {
            _editor?.Dispose();
            (_editor, _started, _program) = (editor, DateTime.UtcNow, Path.GetFileNameWithoutExtension(program));
        }

        /// <summary>
        /// The editor may still have the file. One that ended after a while is done with it; one that ended at once
        /// handed the file over to a copy already running (Notepad, Notepad++), so any copy running may have it.
        /// </summary>
        public bool MayBeOpen()
        {
            if (_program.Length == 0) return false;
            try
            {
                if (_editor is { } own)
                {
                    if (!own.HasExited) return true;
                    if (own.ExitTime.ToUniversalTime() - _started > TimeSpan.FromSeconds(5)) return false;
                }
                using var self = Process.GetCurrentProcess();
                var others = Process.GetProcessesByName(_program);
                var any = others.Any(p => p.SessionId == self.SessionId);
                foreach (var p in others) p.Dispose();
                return any;
            }
            catch (Exception)
            {
                return true; // it can't be told: as if it were
            }
        }
    }

    private Transfer AddTransfer(string name, bool upload, bool ofEdited = false)
    {
        var t = new Transfer { Name = name, Upload = upload, OfEdited = ofEdited };
        t.Row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        t.Row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        t.Row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        t.Row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        t.Row.Children.Add(new FontIcon { Glyph = upload ? "" : "", FontSize = 14, VerticalAlignment = VerticalAlignment.Center });
        var title = new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        Grid.SetColumn(title, 1);
        t.Row.Children.Add(title);
        t.Status.Style = FormLook.Styled("OrkSecondaryText");
        Grid.SetColumn(t.Status, 2);
        t.Row.Children.Add(t.Status);
        t.CancelLink.Content = L.T("Files_Cancel");
        t.CancelLink.Click += (_, _) => t.Cancel.Cancel();
        Grid.SetColumn(t.CancelLink, 3);
        t.Row.Children.Add(t.CancelLink);
        // A finished download: a click shows it in Explorer.
        t.Row.Tapped += (_, _) =>
        {
            if (t.State != TransferState.Done || t.LocalPath is not { } path) return;
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { "/select,", path }, UseShellExecute = false });
            }
            catch (Exception e)
            {
                Log.Error("files show", e);
            }
        };
        var block = new StackPanel();
        block.Children.Add(t.Row);
        block.Children.Add(t.Bar);
        _transferRows.Children.Add(block);
        _transfers.Add(t);
        _transferBox.Visibility = Visibility.Visible;
        Paint(t);
        return t;
    }

    /// <summary>
    /// A place among the transfers running (Settings → FTP/SFTP → transfers at the same time, read
    /// each time, so a change counts at once). All on the window's thread: no locks.
    /// </summary>
    private async Task EnterAsync(CancellationToken ct)
    {
        if (_running < _window.Settings.FilesParallel)
        {
            _running++;
            return;
        }
        var turn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _waiting.Enqueue(turn);
        using (ct.Register(() => turn.TrySetCanceled()))
        {
            await turn.Task; // given the place of a finished one
        }
    }

    private void Leave()
    {
        while (_waiting.TryDequeue(out var next))
        {
            if (next.TrySetResult()) return; // its place goes to the next one waiting
        }
        _running--;
    }

    /// <summary>Transfers wait for a place (<see cref="EnterAsync"/>); true when this one went through.</summary>
    private async Task<bool> RunAsync(Transfer t, Func<IFileBackend, CancellationToken, Task> work, Action? after = null)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(t.Cancel.Token, _life.Token);
        var ct = linked.Token;
        try
        {
            await EnterAsync(ct);
        }
        catch (OperationCanceledException)
        {
            t.State = TransferState.Canceled;
            if (!_closing) Paint(t);
            return false;
        }
        try
        {
            if (_files is not { } files) throw new InvalidOperationException("not connected");
            t.State = TransferState.Running;
            t.Started = DateTime.UtcNow;
            _transferTimer.Start();
            Paint(t);
            await work(files, ct);
            t.State = TransferState.Done;
            return true;
        }
        catch (OperationCanceledException)
        {
            t.State = TransferState.Canceled;
            return false;
        }
        catch (Exception e)
        {
            Log.Error("files transfer", e);
            t.State = TransferState.Failed;
            var key = FileBackends.Explain(e);
            t.Error = key.Length > 0 ? L.T(key) : e.Message;
            return false;
        }
        finally
        {
            Leave();
            if (!_closing)
            {
                Paint(t);
                if (!_transfers.Any(x => x.State == TransferState.Running)) _transferTimer.Stop();
                if (t.State == TransferState.Done) after?.Invoke();
            }
        }
    }

    /// <summary>The transfers waiting or under way, for the taskbar button (total -1: none of their sizes known yet).</summary>
    public (long Done, long Total, bool Active) TransferProgress()
    {
        long done = 0, total = 0;
        var active = false;
        foreach (var t in _transfers)
        {
            if (t.State is not (TransferState.Queued or TransferState.Running)) continue;
            active = true;
            if (t.Total < 0) continue;
            total += t.Total;
            done += Math.Min(t.Done, t.Total);
        }
        return (done, total > 0 ? total : -1, active);
    }

    private void Paint(Transfer t)
    {
        var running = t.State == TransferState.Running;
        t.CancelLink.Visibility = t.State is TransferState.Queued or TransferState.Running ? Visibility.Visible : Visibility.Collapsed;
        t.Bar.Visibility = running && t.Total > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (running && t.Total > 0) t.Bar.Value = Math.Clamp((double)t.Done / t.Total, 0, 1);
        t.Status.Text = t.State switch
        {
            TransferState.Queued => L.T("Files_Queued"),
            TransferState.Running => L.F("Files_Progress", SizeText(t.Done), t.Total >= 0 ? SizeText(t.Total) : "?", SizeText(Speed(t))),
            TransferState.Done => L.F("Files_Done", SizeText(Math.Max(t.Done, t.Total))),
            TransferState.Canceled => L.T("Files_Canceled"),
            _ => L.F("Files_TransferFailed", t.Error),
        };
        ToolTipService.SetToolTip(t.Row, t.State == TransferState.Done && t.LocalPath is not null ? L.T("Files_ShowInFolder") : null);
        _window.UpdateTaskbarProgress();
    }

    private static long Speed(Transfer t)
    {
        var seconds = (DateTime.UtcNow - t.Started).TotalSeconds;
        return seconds < 0.5 ? 0 : (long)(t.Done / seconds);
    }

    private void ClearTransfers()
    {
        foreach (var t in _transfers.Where(t => t.State is TransferState.Done or TransferState.Failed or TransferState.Canceled).ToList())
        {
            _transfers.Remove(t);
            if (t.Row.Parent is StackPanel block) _transferRows.Children.Remove(block);
        }
        _transferBox.Visibility = _transfers.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---- helpers ----

    private static Button ToolButton(string glyph, string tip, Action click)
    {
        var b = new Button
        {
            Content = new FontIcon { Glyph = glyph, FontSize = 16 },
            Width = 34,
            Height = 32,
            Padding = new Thickness(0),
            Style = FormLook.Styled("OrkIconButton"),
        };
        if (tip.Length > 0)
        {
            ToolTipService.SetToolTip(b, tip);
            AutomationProperties.SetName(b, tip);
        }
        b.Click += (_, _) => click();
        return b;
    }
}
