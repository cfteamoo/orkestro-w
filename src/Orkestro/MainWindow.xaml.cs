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
    private readonly VaultStore _store = new(AppPaths.Vault);
    private readonly DispatcherQueueTimer _reloadTimer;
    private readonly DispatcherQueueTimer _statusTimer;
    private FileSystemWatcher? _watcher;
    private bool _started;

    /// <summary>Dialogs and menus over the window: the Remote Desktop pictures hide meanwhile (they are separate windows and would cover them).</summary>
    private int _overlays;

    private bool _locked;

    public MainWindow()
    {
        InitializeComponent();
        Hwnd = WindowNative.GetWindowHandle(this);
        Title = "Orkestro";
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

        ConnectionTree.ItemsSource = _rootItems;
        Results.ItemsSource = _results;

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
        Root.ActualThemeChanged += (_, _) => ApplyColors();
        Root.SizeChanged += (_, _) => UpdateDragRegion();
        // The Remote Desktop windows are separate windows: they follow this one when it moves.
        AppWindow.Changed += (_, e) =>
        {
            if (e.DidPositionChange || e.DidSizeChange || e.DidPresenterChange) UpdateNativeViews();
        };
        Closed += OnClosed;
    }

    public IntPtr Hwnd { get; }

    public VaultStore Store => _store;

    public AppSettings Settings => _store.File.Settings;

    /// <summary>May the Remote Desktop windows show now (no dialog, menu or lock screen over them)?</summary>
    public bool NativeAllowed => _overlays == 0 && !_locked && !IsMinimized;

    private bool IsMinimized => AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized };

    public ElementTheme ActualTheme => Root.ActualTheme;

    public XamlRoot XamlRoot => Root.XamlRoot;

    // ---- start ----

    private async Task StartAsync()
    {
        if (_started) return;
        _started = true;
        UpdateDragRegion();

        VaultStatus status;
        try
        {
            status = await _store.OpenAsync();
        }
        catch (VaultFormatException e)
        {
            ShowError(L.T("Vault_OpenFailed"), L.F(e.Key, e.Args));
            return;
        }
        catch (VaultException e)
        {
            ShowError(L.T("Vault_OpenFailed"), L.T(e.Key));
            return;
        }
        catch (Exception e)
        {
            Log.Error("open", e);
            ShowError(L.T("Vault_OpenFailed"), e.Message);
            return;
        }

        ApplySettingsToUi();
        StartWatching();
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
            await _store.BackupIfNewVersionAsync(AppPaths.Version);
            if (Settings.BackupEnabled) await _store.AutoBackupIfDueAsync(Settings.BackupFrequency, Settings.BackupKeep);
        }
        catch (Exception e)
        {
            Log.Error("backup on start", e);
        }
    }

    /// <summary>Ctrl+Shift shortcuts, so the terminal and Remote Desktop keep every Ctrl+letter.</summary>
    private void AddShortcuts()
    {
        var mods = Windows.System.VirtualKeyModifiers.Control | Windows.System.VirtualKeyModifiers.Shift;
        var find = new KeyboardAccelerator { Key = Windows.System.VirtualKey.F, Modifiers = mods };
        find.Invoked += (_, a) =>
        {
            a.Handled = true;
            if (_store.IsOpen && _store.Status == VaultStatus.Unlocked) ToggleSearch(true);
        };
        var close = new KeyboardAccelerator { Key = Windows.System.VirtualKey.W, Modifiers = mods };
        close.Invoked += (_, a) =>
        {
            a.Handled = true;
            if (Tabs.SelectedItem is TabViewItem { Tag: ITabContent c }) CloseTab(c);
        };
        var settings = new KeyboardAccelerator { Key = (Windows.System.VirtualKey)188, Modifiers = mods }; // comma
        settings.Invoked += (_, a) =>
        {
            a.Handled = true;
            if (_store.IsOpen) OpenSettings();
        };
        var lockNow = new KeyboardAccelerator { Key = Windows.System.VirtualKey.L, Modifiers = mods };
        lockNow.Invoked += (_, a) =>
        {
            a.Handled = true;
            if (_store.IsOpen && _store.HasMasterPassword && _store.Status == VaultStatus.Unlocked) LockNow();
        };
        Root.KeyboardAccelerators.Add(find);
        Root.KeyboardAccelerators.Add(close);
        Root.KeyboardAccelerators.Add(settings);
        Root.KeyboardAccelerators.Add(lockNow);
        Root.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
    }

    private void ShowError(string title, string text)
    {
        ErrorTitle.Text = title;
        ErrorText.Text = text;
        ErrorOverlay.Visibility = Visibility.Visible;
        SetSidebarEnabled(false);
    }

    private void SetSidebarEnabled(bool on)
    {
        AddButton.IsEnabled = on;
        NewFolderButton.IsEnabled = on;
        SearchButton.IsEnabled = on;
    }

    private void ApplyTexts()
    {
        ToolTipService.SetToolTip(MenuButton, L.T("Menu_Title"));
        ToolTipService.SetToolTip(AddButton, L.T("Toolbar_NewConnection"));
        ToolTipService.SetToolTip(NewFolderButton, L.T("Toolbar_NewFolder"));
        ToolTipService.SetToolTip(SearchButton, L.T("Toolbar_Search"));
        ToolTipService.SetToolTip(SidebarSplitter, L.T("Toolbar_Resize"));
        SearchBox.PlaceholderText = L.T("Search_Placeholder");
        EmptyTreeText.Text = L.T("Tree_Empty");
        EmptyTabsText.Text = L.T("Tabs_Empty");
        LockTitle.Text = L.T("Lock_Title");
        LockPassword.PlaceholderText = L.T("Lock_Password");
        UnlockButton.Content = L.T("Lock_Unlock");
        ErrorFolderButton.Content = L.T("Settings_OpenFolder");
    }

    /// <summary>Theme and sidebar width from the settings.</summary>
    public void ApplySettingsToUi()
    {
        if (!_store.IsOpen) return;
        Root.RequestedTheme = Settings.Theme switch
        {
            "light" => ElementTheme.Light,
            "dark" => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
        SidebarColumn.Width = new GridLength(Settings.SidebarWidth);
        Tabs.TabWidthMode = Settings.TabWidthMode == "fixed" ? TabViewWidthMode.Equal : TabViewWidthMode.SizeToContent;
        ApplyColors();
    }

    /// <summary>
    /// The owner's colours: a white sidebar and a grey tab bar (#e1e2e6) in the light theme,
    /// darker ones in the dark theme.
    /// </summary>
    private void ApplyColors()
    {
        var dark = Root.ActualTheme == ElementTheme.Dark;
        Root.Background = new SolidColorBrush(dark ? Rgb(0x1c, 0x1c, 0x1c) : Rgb(0xe1, 0xe2, 0xe6));
        SidebarBackground.Background = new SolidColorBrush(dark ? Rgb(0x26, 0x26, 0x26) : Rgb(0xff, 0xff, 0xff));
        var tb = AppWindow.TitleBar;
        tb.ButtonForegroundColor = dark ? Colors.White : Colors.Black;
        tb.ButtonInactiveForegroundColor = dark ? Rgb(0x9a, 0x9a, 0x9a) : Rgb(0x70, 0x70, 0x70);
        tb.ButtonHoverBackgroundColor = dark ? Color.FromArgb(0x20, 0xff, 0xff, 0xff) : Color.FromArgb(0x18, 0, 0, 0);
        tb.ButtonHoverForegroundColor = dark ? Colors.White : Colors.Black;
        tb.ButtonPressedBackgroundColor = dark ? Color.FromArgb(0x30, 0xff, 0xff, 0xff) : Color.FromArgb(0x28, 0, 0, 0);
        tb.ButtonPressedForegroundColor = dark ? Colors.White : Colors.Black;
    }

    private static Color Rgb(byte r, byte g, byte b) => Color.FromArgb(0xff, r, g, b);

    /// <summary>Keep the empty part of the tab row clear of Windows' own buttons.</summary>
    private void UpdateDragRegion()
    {
        var scale = Root.XamlRoot?.RasterizationScale ?? 1.0;
        DragRegion.MinWidth = AppWindow.TitleBar.RightInset / scale + 48;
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

    private void OnClosed(object sender, WindowEventArgs args)
    {
        _watcher?.Dispose();
        foreach (var tab in Tabs.TabItems.OfType<TabViewItem>())
        {
            if (tab.Tag is ITabContent content) content.Close();
        }
        SettingsWindow.CloseOpen();
        WindowPlacement.Save(AppWindow);
        Log.Info("closed");
    }

    private void OpenDataFolder_Click(object sender, RoutedEventArgs e) => OpenFolder(AppPaths.DocumentsFolder);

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
