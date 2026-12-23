using System.Diagnostics;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Orkestro.Core.Model;
using Orkestro.Core.Vault;
using Orkestro.Services;
using Orkestro.Views;
using Windows.UI;
using WinRT.Interop;

namespace Orkestro;

/// <summary>
/// The window: one top row (menu, sidebar buttons, tabs, Windows' buttons), the connection tree
/// at the left and the sessions in tabs. The parts are in MainWindow.*.cs.
/// </summary>
public sealed partial class MainWindow : Window
{
    // Windows' protection opens 0.40-0.41's copy of the password's key once; it becomes master.key (0.42).
    private readonly VaultStore _store = new(AppPaths.Vault, new WindowsKeyProtection());
    private readonly DispatcherQueueTimer _reloadTimer;
    private readonly DispatcherQueueTimer _statusTimer;
    private FileSystemWatcher? _watcher;
    private bool _started;

    /// <summary>Dialogs and menus over the window: the Remote Desktop pictures hide meanwhile (they are separate windows and would cover them).</summary>
    private int _overlays;

    private bool _locked;

    /// <summary>The tab strip's height: Windows' own window buttons (title bar "standard").</summary>
    private const double StripHeight = 32;

    private TabViewItem? _draggedTab;
    private TabViewItem? _pressedTab;
    private bool _tabDragging;
    private bool _dropAtEnd;
    private bool _closed;
    private bool _closeAgreed;
    private bool _closeAsking;

    public MainWindow()
    {
        InitializeComponent();
        // The lock screen's check box as every other one: 16 px (1.12-beta2).
        FormLook.SmallCheck(LockRemember);
        Hwnd = WindowNative.GetWindowHandle(this);
        Title = "Orkestro";
        // Not dimmed while one of its sessions has the keyboard.
        ActiveLook.Attach(Hwnd);
        try
        {
            AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Orkestro.ico"));
        }
        catch (Exception e)
        {
            Log.Error("icon", e);
        }

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(DragRegion);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Standard;
        AppWindow.TitleBar.ButtonBackgroundColor = Colors.Transparent;
        AppWindow.TitleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
        WindowPlacement.Restore(AppWindow);

        // The selected row: a pale accent fill with an accent border, no bar (before the rows are made).
        SelectionLook.ApplyToTree(ConnectionTree.Resources);
        SelectionLook.ApplyToList(Results.Resources);
        ConnectionTree.ItemsSource = _rootItems;
        Results.ItemsSource = _results;
        // Their scroll bars only while they scroll (owner, 0.57).
        ScrollBars.ShowOnlyWhileScrolling(ConnectionTree, "tree");
        ScrollBars.ShowOnlyWhileScrolling(Results, "search results");

        var dq = DispatcherQueue;
        _reloadTimer = dq.CreateTimer();
        _reloadTimer.Interval = TimeSpan.FromMilliseconds(700);
        _reloadTimer.IsRepeating = false;
        _reloadTimer.Tick += async (_, _) => await ReloadIfChangedAsync();
        _statusTimer = dq.CreateTimer();
        _statusTimer.Interval = TimeSpan.FromSeconds(4);
        _statusTimer.IsRepeating = false;
        _statusTimer.Tick += (_, _) => StatusBar.IsOpen = false;

        ApplyTexts();
        AddShortcuts();
        Root.Loaded += async (_, _) => await StartAsync();
        Root.ActualThemeChanged += (_, _) =>
        {
            ApplyColors();
            ApplyListLook();
            ApplySheetColors();
            foreach (var tab in Tabs.TabItems.OfType<TabViewItem>()) (tab.Tag as SshSessionView)?.FollowTheme();
        };
        Root.SizeChanged += (_, _) => UpdateDragRegion();
        InitTabFit();
        // Tabs appear at once: no sliding-in animation of the tab strip.
        Tabs.Loaded += (_, _) =>
        {
            // Only the transition that moves the tabs apart while one is dragged stays.
            foreach (var list in Descendants(Tabs).OfType<ListView>())
            {
                var transitions = new Microsoft.UI.Xaml.Media.Animation.TransitionCollection();
                transitions.Add(new Microsoft.UI.Xaml.Media.Animation.ReorderThemeTransition());
                list.ItemContainerTransitions = transitions;
                // The strip keeps its height without tabs too. WinUI's strip is as high as its tabs:
                // with none it was a few points high, its bottom line ran across the top of the window
                // and the window moved only by that line.
                list.MinHeight = StripHeight;
            }
        };
        // Dragging a tab. WinUI names the first tab as the dragged one whatever tab it is (the log
        // showed "tab 3" pressed, "tab 1" dragged): the dragged tab is the one pressed.
        Tabs.TabDragStarting += (_, e) =>
        {
            _draggedTab = _pressedTab is { } pressed && Tabs.TabItems.Contains(pressed) ? pressed : e.Tab;
            _tabDragging = true;
            _dropAtEnd = false;
            // The empty part of the strip moves the window, and Windows takes nothing dropped there
            // (the tab came back, the pointer showed "no"): while a tab is dragged it is no longer
            // the window's moving part, so a tab can be dropped after the last one.
            try
            {
                SetTitleBar(TitleBarSpot);
            }
            catch (Exception ex)
            {
                Log.Error("title bar", ex);
            }
            Log.Info($"tab drag: start, tab {Tabs.TabItems.IndexOf(_draggedTab) + 1} of {Tabs.TabItems.Count}");
        };
        Tabs.TabDragCompleted += (_, e) =>
        {
            _tabDragging = false;
            var tab = _draggedTab;
            _draggedTab = null;
            if (_dropAtEnd && tab is not null && Tabs.TabItems.Contains(tab) && Tabs.TabItems.IndexOf(tab) != Tabs.TabItems.Count - 1)
            {
                Tabs.TabItems.Remove(tab);
                Tabs.TabItems.Add(tab);
                Tabs.SelectedItem = tab;
            }
            _dropAtEnd = false;
            Log.Info($"tab drag: end {e.DropResult}, tab now {(tab is null ? 0 : Tabs.TabItems.IndexOf(tab) + 1)} of {Tabs.TabItems.Count}");
            // The window's moving part is the empty part of the strip again.
            _titleBarAt = default;
            QueueTitleBarRegion();
            // The selection as it is now, once: while the tab was dragged and dropped, WinUI selected
            // another tab for a moment, and that tab's session came on the screen (a flash).
            ApplyTabSelection();
        };
        // A press on a tab goes to the log: when a tab cannot be dragged, the log shows whether the
        // press reached the tab at all (the part of the strip that moves the window takes presses for itself).
        ConnectionTree.AddHandler(UIElement.PointerPressedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler(ConnectionTree_PointerPressed), true);
        Tabs.AddHandler(UIElement.PointerPressedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler(TabStrip_PointerPressed), true);
        Tabs.LayoutUpdated += (_, _) => QueueTitleBarRegion();
        // The Remote Desktop windows are separate windows: they follow this one when it moves.
        AppWindow.Changed += (_, e) =>
        {
            if (e.DidPositionChange || e.DidSizeChange || e.DidPresenterChange) UpdateNativeViews();
        };
        AppWindow.Closing += AppWindow_Closing;
        Closed += OnClosed;
        Root.SizeChanged += (_, _) => PlaceSheet();
    }

    public IntPtr Hwnd { get; }

    public VaultStore Store => _store;

    public AppSettings Settings => _store.File.Settings;

    /// <summary>May the Remote Desktop windows show now (no dialog, menu or lock screen over them)?</summary>
    public bool NativeAllowed => _overlays == 0 && !_locked && !IsMinimized;

    private bool IsMinimized => AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized };

    public ElementTheme ActualTheme => Root.ActualTheme;

    /// <summary>The theme of Settings → Appearance (Default: as in Windows), for the other windows.</summary>
    public ElementTheme RequestedTheme => Root.RequestedTheme;

    public XamlRoot XamlRoot => Root.XamlRoot;

    // ---- start ----

    private async Task StartAsync()
    {
        if (_started) return;
        _started = true;
        UpdateDragRegion();
        // Files of earlier tabs still open in a program when their tab closed, old mstsc files and installers (1.16).
        Afterwork.Run("old temporary files", () =>
        {
            var before = DateTime.UtcNow.AddDays(-1);
            var gone = new[] { AppPaths.TempFiles, AppPaths.TempMstsc, AppPaths.TempUpdate }.Sum(f => Orkestro.Core.Files.TempFiles.CleanOld(f, before));
            if (gone > 0) Log.Info($"old temporary files deleted: {gone}");
        });
        await OpenVaultAsync();
    }

    /// <summary>Open the connections file: at the start, and once a backup took the place of one that didn't open.</summary>
    private async Task OpenVaultAsync()
    {
        VaultStatus status;
        try
        {
            // Password files in the default backup folder open the file too (master.key lost while a chosen folder is used).
            _store.OtherBackupDir = AppPaths.DefaultBackupFolder;
            status = await _store.OpenAsync();
            // The key's copy is lost: the password file may be in the chosen backup folder, which is looked for only now
            // (a network folder can take a while to answer).
            if (status == VaultStatus.Locked && _store.Remembered is RememberedKeyState.Missing or RememberedKeyState.DidNotFit
                && await RefreshBackupFolderAsync()) status = await _store.OpenAsync();
        }
        catch (VaultFormatException e)
        {
            // A newer version's file is not damaged: that version opens it, a backup would only lose what is new in it.
            ShowError(L.T("Vault_OpenFailed"), L.F(e.Key, e.Args), restore: e.Key != "Vault_NewerSchema");
            return;
        }
        catch (VaultException e)
        {
            ShowError(L.T("Vault_OpenFailed"), L.T(e.Key), restore: true);
            return;
        }
        catch (Exception e)
        {
            // Not read at all (another program holds it, no right to it): nothing says the file itself is damaged.
            Log.Error("open", e);
            ShowError(L.T("Vault_OpenFailed"), e.Message, restore: false);
            return;
        }

        ApplySettingsToUi();
        StartWatching();
        if (_store.HasMasterPassword) Log.Info($"master password: remembered key {_store.Remembered}");
        if (status == VaultStatus.Locked) ShowLock();
        else await AfterUnlockAsync();
    }

    private async Task AfterUnlockAsync()
    {
        _locked = false;
        LockOverlay.Visibility = Visibility.Collapsed;
        LockPassword.Password = "";
        RebuildTree();
        UpdateEmptyState();
        try
        {
            await GatherBackupsAsync();
            await _store.BackupIfNewVersionAsync(AppPaths.Version);
            if (Settings.BackupEnabled) await _store.AutoBackupIfDueAsync(Settings.BackupFrequency, Settings.BackupKeep);
        }
        catch (Exception e)
        {
            Log.Error("backup on start", e);
        }
        // Settings → Backups opens at once: the backups are checked now, away from the window (1.12-beta2).
        _ = Task.Run(async () =>
        {
            try
            {
                await _store.ListBackupsAsync();
            }
            catch (Exception e)
            {
                Log.Error("backups check", e);
            }
        });
        // After the backup of a new version: moving to a default password of its own re-encrypts it too.
        await EnsurePasswordAsync();
        StartVpnWatch();
        // Settings → General → Check at start and once a day (on by default, as in Orkestro Classic).
        if (Settings.CheckUpdates) _ = CheckUpdatesAsync(manual: false);
        StartHourlyLook();
    }

    private DispatcherQueueTimer? _hourly;
    private DateTime _looked;
    private bool _looking;

    /// <summary>
    /// What a start does, for a program that stays open for weeks (1.17, as Orkestro X 1.2): every hour it looks
    /// whether a backup is due, and once a day whether there is a new version. By the clock on the wall, looked at every
    /// five minutes: so after a night of sleep it doesn't wait for another hour.
    /// </summary>
    private void StartHourlyLook()
    {
        _looked = DateTime.UtcNow;
        if (_hourly is not null) return;
        _hourly = DispatcherQueue.CreateTimer();
        _hourly.Interval = TimeSpan.FromMinutes(5);
        _hourly.Tick += async (_, _) => await LookAgainAsync();
        _hourly.Start();
    }

    private async Task LookAgainAsync()
    {
        if (_looking || _closed || (DateTime.UtcNow - _looked).Duration() < TimeSpan.FromHours(1)) return;
        // Not during a question or in the settings (a password change, another backup folder): five minutes later.
        if (IsLocked || !_store.IsOpen || _overlays > 0) return;
        _looked = DateTime.UtcNow;
        _looking = true;
        try
        {
            // "Every start" is about starts.
            if (Settings.BackupEnabled && Settings.BackupFrequency != "launch")
            {
                await RefreshBackupFolderAsync();
                var (frequency, keep) = (Settings.BackupFrequency, Settings.BackupKeep);
                // Away from the window: the backup folder can be a slow one, on the network.
                var made = await Task.Run(() => _store.AutoBackupIfDueAsync(frequency, keep));
                if (made is not null) Log.Info("backup: a due one made while open");
            }
        }
        catch (Exception e)
        {
            Log.Error("hourly backup", e);
        }
        finally
        {
            _looking = false;
        }
        if (!_closed && Settings.CheckUpdates) await LookForUpdateAsync();
    }

    /// <summary>Ctrl+Shift shortcuts, so the terminal and Remote Desktop keep every Ctrl+letter.</summary>
    private void AddShortcuts()
    {
        var mods = Windows.System.VirtualKeyModifiers.Control | Windows.System.VirtualKeyModifiers.Shift;
        var find = new KeyboardAccelerator { Key = Windows.System.VirtualKey.F, Modifiers = mods };
        find.Invoked += (_, a) =>
        {
            a.Handled = true;
            // In a terminal it is the terminal's search, as in Windows Terminal (0.63).
            if (Tabs.SelectedItem is TabViewItem { Tag: SshSessionView ssh } && ssh.HasKeyboard)
            {
                ssh.Find();
                return;
            }
            if (_store.IsOpen && _store.Status == VaultStatus.Unlocked) ToggleSearch(true);
        };
        var close = new KeyboardAccelerator { Key = Windows.System.VirtualKey.W, Modifiers = mods };
        close.Invoked += (sender, a) =>
        {
            a.Handled = true;
            if (Tabs.SelectedItem is TabViewItem { Tag: ITabContent c }) _ = UserClosesTabAsync(c);
        };
        var sidebar = new KeyboardAccelerator { Key = Windows.System.VirtualKey.S, Modifiers = mods };
        sidebar.Invoked += (_, a) =>
        {
            a.Handled = true;
            ToggleSidebar();
        };
        // Ctrl+, opens the settings (as in Orkestro Classic and most Windows programs).
        var settings = new KeyboardAccelerator { Key = (Windows.System.VirtualKey)188, Modifiers = Windows.System.VirtualKeyModifiers.Control };
        settings.Invoked += (_, a) =>
        {
            a.Handled = true;
            if (_store.IsOpen) OpenSettings();
        };
        Root.KeyboardAccelerators.Add(settings);
        Root.KeyboardAccelerators.Add(sidebar);
        Root.KeyboardAccelerators.Add(find);
        Root.KeyboardAccelerators.Add(close);
        Root.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
    }

    private void ShowError(string title, string text, bool restore)
    {
        ErrorRestoreButton.Visibility = restore ? Visibility.Visible : Visibility.Collapsed;
        ErrorTitle.Text = title;
        ErrorText.Text = text;
        ErrorOverlay.Visibility = Visibility.Visible;
        SetSidebarEnabled(false);
    }

    private void SetSidebarEnabled(bool on)
    {
        _toolbarEnabled = on;
        foreach (var b in ToolbarPanel.Children.OfType<Button>()) b.IsEnabled = on;
    }

    private void ApplyTexts()
    {
        ToolTipService.SetToolTip(MenuButton, L.T("Menu_Title"));
        BuildToolbar();
        ToolTipService.SetToolTip(SidebarSplitter, L.T("Toolbar_Resize"));
        SearchBox.PlaceholderText = L.T("Search_Placeholder");
        EmptyTreeText.Text = L.T("Tree_Empty");
        EmptyTabsText.Text = L.T("Tabs_Empty");
        LockTitle.Text = L.T("Lock_Title");
        LockNote.Text = L.T("Lock_RememberedMissing");
        LockRemember.Content = L.T("Master_Remember");
        LockPassword.PlaceholderText = L.T("Lock_Password");
        UnlockButton.Content = L.T("Lock_Unlock");
        ErrorRestoreButton.Content = L.T("Recover_Button");
        ErrorFolderButton.Content = L.T("Settings_OpenFolder");
    }

    /// <summary>Theme and sidebar width from the settings.</summary>
    public void ApplySettingsToUi()
    {
        if (!_store.IsOpen) return;
        // Settings → Appearance → Interface: the connection and settings windows made from now on.
        FormLook.Compact = Settings.ClassicSizes;
        Root.RequestedTheme = Settings.Theme switch
        {
            "light" => ElementTheme.Light,
            "dark" => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
        ApplySidebar();
        // "Medium" and "Like Windows": WinUI's tabs of one width, which it reads from the app's TabViewItemMaxWidth
        // each time it lays them out (180 or 240 px, 0.65); "by title": as wide as their titles.
        var widthMode = Settings.TabWidthMode == "dynamic" ? TabViewWidthMode.SizeToContent : TabViewWidthMode.Equal;
        var oneWidth = Settings.TabFixedWidth;
        var widthChanged = !Equals(Microsoft.UI.Xaml.Application.Current.Resources["TabViewItemMaxWidth"], oneWidth);
        if (widthChanged) Microsoft.UI.Xaml.Application.Current.Resources["TabViewItemMaxWidth"] = oneWidth;
        if (Tabs.TabWidthMode != widthMode) Tabs.TabWidthMode = widthMode;
        else if (widthChanged && widthMode == TabViewWidthMode.Equal)
        {
            // Same mode, other width: WinUI lays the tabs out again when the mode changes.
            Tabs.TabWidthMode = TabViewWidthMode.SizeToContent;
            Tabs.TabWidthMode = TabViewWidthMode.Equal;
        }
        QueueTabFit();
        var drag = !Settings.LockTreeDrag;
        ConnectionTree.CanDragItems = drag;
        ConnectionTree.AllowDrop = drag;
        ConnectionTree.CanReorderItems = drag;
        // Only what a setting changed is made again: making the toolbar and the tree again for
        // every setting made the window flicker.
        var s = Settings;
        var toolbar = string.Join('|', s.ToolbarButtons) + $"|{s.Language}";
        if (toolbar != _toolbarLook)
        {
            _toolbarLook = toolbar;
            BuildToolbar();
        }
        ApplyColors();
        ApplyListLook();
    }

    private string _toolbarLook = "";
    private string _listLook = "";
    private bool _sidebarHidden;

    /// <summary>The sidebar's width, or no sidebar (☰ → View → Hide the sidebar: then ☰ is at the left of the tabs).</summary>
    private void ApplySidebar()
    {
        var width = _sidebarHidden ? 0 : Settings.SidebarWidth;
        if (SidebarColumn.Width.Value != width) SidebarColumn.Width = new GridLength(width);
        var show = _sidebarHidden ? Visibility.Collapsed : Visibility.Visible;
        SidebarBackground.Visibility = show;
        SidebarEdge.Visibility = show;
        SidebarTop.Visibility = show;
        Sidebar.Visibility = show;
        SidebarSplitter.Visibility = show;
        TabMenuButton.Visibility = _sidebarHidden ? Visibility.Visible : Visibility.Collapsed;
    }

    public void ToggleSidebar()
    {
        if (!_store.IsOpen) return;
        _sidebarHidden = !_sidebarHidden;
        ApplySidebar();
    }

    /// <summary>Settings → Appearance → connection list: text, rows, icons (the rows take the new look in place).</summary>
    private void ApplyListLook()
    {
        if (!_store.IsOpen) return;
        var accent = new Windows.UI.ViewManagement.UISettings().GetColorValue(Windows.UI.ViewManagement.UIColorType.Accent);
        var dark = Root.ActualTheme == ElementTheme.Dark;
        SelectionLook.Update(accent, dark);
        var s = Settings;
        var look = $"{s.ListFontSize}|{s.ListFontWeight}|{s.ListRowHeight}|{s.ListIconSize}|{s.IconColorMode}|{s.IconColor}|{s.IconCustomColor}|{dark}|{accent}|"
            + string.Join('|', new[] { "folder", "rdp", "ssh", "ftp" }.Select(k => $"{s.TypeColor(k)}{s.TypeCustomColor(k)}"));
        if (look == _listLook) return;
        _listLook = look;
        ListLook.Update(s, dark, accent);
        RefreshTreeLook();
        RebuildTree();
    }

    /// <summary>White text for tabs on a dark tab bar (Settings → Appearance); null: the theme's own.</summary>
    private Brush? _tabText;

    /// <summary>An ended session's tab: Windows' disabled text (36 % black, or white on a dark tab bar).</summary>
    private Brush _tabEnded = new SolidColorBrush(Color.FromArgb(0x5C, 0, 0, 0));

    private static readonly bool MicaSupported = Microsoft.UI.Composition.SystemBackdrops.MicaController.IsSupported();

    /// <summary>The selected tab's colour, which is also the sessions' area under it (one brush, in the TabView's resources).</summary>
    private SolidColorBrush SelectedTabBrush => (SolidColorBrush)Tabs.Resources["TabViewItemHeaderBackgroundSelected"];

    /// <summary>
    /// The colours of Settings → Appearance. By default "As in Windows": the tab bar is Windows'
    /// own window material (Mica, as File Explorer and Notepad: tinted by the desktop picture, grey
    /// while the window is not active), the sidebar, the selected tab and the sessions' area a light
    /// layer over it. Without Mica (Windows 10) a grey tab bar (#e1e2e6) and a white sidebar; darker
    /// ones in the dark theme.
    /// </summary>
    private void ApplyColors()
    {
        var dark = Root.ActualTheme == ElementTheme.Dark;
        string? sidebar = null;
        string? bar = null;
        var lightText = false;
        if (_store.IsOpen)
        {
            sidebar = Look.SidebarColor(Settings.SidebarColor, Settings.SidebarCustomColor, dark);
            (bar, lightText) = Look.TabBarColor(Settings.TabBarColor, Settings.TabBarCustomColor, dark);
        }
        var barColor = bar is null ? (dark ? Rgb(0x1c, 0x1c, 0x1c) : Rgb(0xe1, 0xe2, 0xe6)) : Hex(bar);
        var mica = bar is null && MicaSupported;
        try
        {
            if (mica && SystemBackdrop is not OrkestroMica)
                SystemBackdrop = new OrkestroMica();
            else if (!mica && SystemBackdrop is not null)
                SystemBackdrop = null;
        }
        catch (Exception e)
        {
            Log.Error("mica", e);
            mica = false;
        }
        // Over Mica the window itself is clear: the material shows through.
        Root.Background = mica ? null : new SolidColorBrush(barColor);
        // The light layer of Windows over Mica (as File Explorer's), or the opaque colour of a session's area.
        var layer = SelectedTabBrush;
        layer.Color = mica
            ? (dark ? Color.FromArgb(0x73, 0x3a, 0x3a, 0x3a) : Color.FromArgb(0xb3, 0xff, 0xff, 0xff))
            : (dark ? Rgb(0x28, 0x28, 0x28) : Rgb(0xf9, 0xf9, 0xf9));
        SessionHost.Background = layer;
        SidebarBackground.Background = sidebar is not null ? new SolidColorBrush(Hex(sidebar))
            : mica ? layer
            : new SolidColorBrush(dark ? Rgb(0x26, 0x26, 0x26) : _store.IsOpen ? Rgb(0xff, 0xff, 0xff) : Rgb(0xec, 0xed, 0xee));
        var light = lightText || dark;
        _tabText = lightText ? new SolidColorBrush(Colors.White) : null;
        _tabEnded = new SolidColorBrush(light ? Color.FromArgb(0x5D, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x5C, 0, 0, 0));
        var tb = AppWindow.TitleBar;
        tb.ButtonForegroundColor = light ? Colors.White : Colors.Black;
        tb.ButtonInactiveForegroundColor = light ? Rgb(0xc0, 0xc0, 0xc0) : Rgb(0x70, 0x70, 0x70);
        tb.ButtonHoverBackgroundColor = light ? Color.FromArgb(0x20, 0xff, 0xff, 0xff) : Color.FromArgb(0x18, 0, 0, 0);
        tb.ButtonHoverForegroundColor = light ? Colors.White : Colors.Black;
        tb.ButtonPressedBackgroundColor = light ? Color.FromArgb(0x30, 0xff, 0xff, 0xff) : Color.FromArgb(0x28, 0, 0, 0);
        tb.ButtonPressedForegroundColor = light ? Colors.White : Colors.Black;
        UpdateTabTitles();
    }

    private static Color Hex(string hex)
    {
        var (r, g, b) = Look.Rgb(hex);
        return Rgb(r, g, b);
    }

    private static Color Rgb(byte r, byte g, byte b) => Color.FromArgb(0xff, r, g, b);

    /// <summary>Keep the empty part of the tab row clear of Windows' own buttons.</summary>
    private void UpdateDragRegion()
    {
        var scale = Root.XamlRoot?.RasterizationScale ?? 1.0;
        CaptionSpace.Width = AppWindow.TitleBar.RightInset / scale;
    }

    private void TabStrip_PointerPressed(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
    {
        var at = e.OriginalSource as DependencyObject;
        while (at is not null and not TabViewItem) at = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(at);
        _pressedTab = at as TabViewItem;
        // The shown tab chosen again: the list's selection comes back to its server (as in Orkestro Classic).
        if (at is TabViewItem shown && ReferenceEquals(shown, Tabs.SelectedItem)) RevealSelectedTab();
        if (at is TabViewItem tab)
            Log.Info($"tab press: tab {Tabs.TabItems.IndexOf(tab) + 1} of {Tabs.TabItems.Count}{(ReferenceEquals(tab, Tabs.SelectedItem) ? ", selected" : "")}");
        else
            Log.Info("tab press: beside the tabs");
    }

    private (double X, double Width) _titleBarAt;
    private bool _titleBarQueued;

    /// <summary>A tab dragged over the empty part of the strip: dropped there, it goes to the end.</summary>
    private void DragRegion_DragOver(object sender, DragEventArgs e)
    {
        if (!_tabDragging || _draggedTab is null) return;
        e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Move;
        e.DragUIOverride.IsCaptionVisible = false;
    }

    private void DragRegion_Drop(object sender, DragEventArgs e)
    {
        if (!_tabDragging || _draggedTab is null) return;
        // Moved when the drag is over (TabDragCompleted): not while WinUI is still dragging it.
        _dropAtEnd = true;
        e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Move;
        Log.Info("tab drag: dropped after the last tab");
    }

    private void QueueTitleBarRegion()
    {
        if (_titleBarQueued || _tabDragging || _closed) return;
        if (DragRegion.XamlRoot is null || DragRegion.ActualWidth < 1) return;
        var x = DragRegion.TransformToVisual(null).TransformPoint(new Windows.Foundation.Point(0, 0)).X;
        var at = (Math.Round(x), Math.Round(DragRegion.ActualWidth));
        if (at == _titleBarAt) return;
        var movedOnly = _titleBarAt.Width > 0 && at.Item2 == _titleBarAt.Width;
        _titleBarAt = at;
        _titleBarQueued = true;
        // WinUI works out which part of the tab strip moves the window only when that part's size
        // changes (or the window's). Told again whenever the part moved, so it never lies over a tab.
        DispatcherQueue.TryEnqueue(() =>
        {
            _titleBarQueued = false;
            // Closed meanwhile (the log showed "window has already been closed"), or a tab dragged.
            if (_closed || _tabDragging) return;
            try
            {
                SetTitleBar(DragRegion);
                if (movedOnly) Log.Info("title bar part moved without resizing: told again");
            }
            catch (Exception e)
            {
                Log.Error("title bar", e);
            }
        });
    }

    private void UpdateEmptyState()
    {
        EmptyTabsPanel.Visibility = Tabs.TabItems.Count == 0 && !_locked && ErrorOverlay.Visibility != Visibility.Visible
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    // ---- status line under the tree ----

    public void ShowStatus(string message, InfoBarSeverity severity = InfoBarSeverity.Informational)
    {
        StatusBar.Severity = severity;
        StatusBar.Message = message;
        StatusBar.IsOpen = true;
        _statusTimer.Stop();
        _statusTimer.Start();
    }

    // ---- dialogs over the Remote Desktop windows ----

    public void BeginOverlay()
    {
        _overlays++;
        UpdateNativeViews();
    }

    public void EndOverlay()
    {
        _overlays = Math.Max(0, _overlays - 1);
        UpdateNativeViews();
    }

    // ---- sidebar width ----

    private bool _resizing;
    private double _resizeStartX;
    private double _resizeStartWidth;

    private void Splitter_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        _resizing = true;
        _resizeStartX = e.GetCurrentPoint(Root).Position.X;
        _resizeStartWidth = SidebarColumn.ActualWidth;
        SidebarSplitter.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void Splitter_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_resizing) return;
        var x = e.GetCurrentPoint(Root).Position.X;
        SidebarColumn.Width = new GridLength(Math.Clamp(_resizeStartWidth + x - _resizeStartX, 220, 520));
        e.Handled = true;
    }

    private async void Splitter_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_resizing) return;
        _resizing = false;
        SidebarSplitter.ReleasePointerCapture(e.Pointer);
        await SaveSidebarWidthAsync();
    }

    private async void Splitter_PointerCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        if (!_resizing) return;
        _resizing = false;
        await SaveSidebarWidthAsync();
    }

    private async Task SaveSidebarWidthAsync()
    {
        if (!_store.IsOpen || _store.ReadOnly) return;
        var width = (int)Math.Round(SidebarColumn.ActualWidth);
        if (width == Settings.SidebarWidth) return;
        Settings.SidebarWidth = width;
        await SaveAsync();
    }

    // ---- closing ----

    /// <summary>
    /// Closing the window with connections open asks first, "Close N open connections?" (as Orkestro Classic
    /// and Orkestro X). Only a close by the user comes here (the title bar, Alt+F4, the taskbar); closing for an
    /// update does not.
    /// </summary>
    private async void AppWindow_Closing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_closeAgreed || (OpenConnections() == 0 && UnfinishedFiles() is null)) return;
        args.Cancel = true;
        if (_closeAsking) return;
        if (!await ConfirmCloseAsync()) return;
        _closeAgreed = true;
        Close();
    }

    /// <summary>Tabs whose session is on (connecting or connected).</summary>
    private int OpenConnections() => Tabs.TabItems.OfType<TabViewItem>().Count(t => t.Tag is ITabContent { IsLive: true });

    /// <summary>
    /// "Close N open connections?", with the file transfers and edits that would be lost (1.16): true when there is
    /// nothing to ask about or the answer is Close.
    /// </summary>
    private async Task<bool> ConfirmCloseAsync()
    {
        var open = OpenConnections();
        var unfinished = UnfinishedFiles();
        if (open == 0 && unfinished is null) return true;
        if (_closeAsking) return false;
        _closeAsking = true;
        try
        {
            if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } p) p.Restore();
            var detail = string.Join("\n\n", new[] { open > 0 ? L.T("Quit_Detail") : null, unfinished }.OfType<string>());
            // Something would be lost: Close is not what Enter does then.
            var ok = await Dialogs.ConfirmAsync(open > 0 ? L.P("Quit_Question", open) : L.T("Quit_Plain"), detail, L.T("Quit_Button"), yesIsDefault: unfinished is null);
            Log.Info($"closing with {open} open connection(s){(unfinished is null ? "" : ", files unfinished")}: {(ok ? "agreed" : "cancelled")}");
            return ok;
        }
        finally
        {
            _closeAsking = false;
        }
    }

    private void OnClosed(object sender, WindowEventArgs args)
    {
        _closed = true;
        CloseSheets();
        _vpnTimer?.Stop();
        _hourly?.Stop();
        var disconnectVpns = _store.IsOpen && _store.Status == VaultStatus.Unlocked && Settings.VpnDisconnectOnQuit;
        _watcher?.Dispose();
        _vpn?.BeginQuit();
        foreach (var tab in Tabs.TabItems.OfType<TabViewItem>())
        {
            if (tab.Tag is ITabContent content) content.Close();
        }
        // The servers are told goodbye while their VPN is still there.
        Afterwork.Finish(TimeSpan.FromSeconds(1.5));
        _vpn?.Quit(disconnectVpns);
        WindowPlacement.Save(AppWindow);
        Log.Info("closed");
    }

    private void OpenDataFolder_Click(object sender, RoutedEventArgs e) => OpenFolder(AppPaths.DocumentsFolder);

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        var count = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var d in Descendants(child)) yield return d;
        }
    }

    public static void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception e)
        {
            Log.Error("open folder", e);
        }
    }

    public static void OpenUrl(string url)
    {
        try
        {
            if (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception e)
        {
            Log.Error("open url", e);
        }
    }
}
