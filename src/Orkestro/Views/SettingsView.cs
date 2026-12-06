using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Orkestro.Core.Localization;
using Orkestro.Core.Model;
using Orkestro.Core.Vault;
using Orkestro.Services;

namespace Orkestro.Views;

/// <summary>
/// The settings, in a tab: sections in a list at the left, the open section at the right, one row
/// per setting (name and hint at the left, its switch or list at the right), as in Windows 11's
/// Settings. They are stored in the connections file.
/// </summary>
public sealed partial class SettingsView : Grid, ITabContent
{
    private enum Section
    {
        General,
        Rdp,
        Ssh,
        Security,
        Backups,
        About,
    }

    private readonly MainWindow _window;
    private readonly ListView _nav = new() { SelectionMode = ListViewSelectionMode.Single, Margin = new Thickness(4, 0, 4, 0) };
    private readonly StackPanel _panel = new() { Spacing = 4, MaxWidth = 860, HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(28, 20, 28, 40) };
    private readonly StackPanel _backups = new() { Spacing = 4 };
    private Section _section = Section.General;
    private bool _building;

    public SettingsView(MainWindow window)
    {
        _window = window;
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var left = new StackPanel { Padding = new Thickness(4, 20, 4, 12), Spacing = 8 };
        left.Children.Add(new TextBlock { Text = L.T("Settings_Title"), Style = St("SubtitleTextBlockStyle"), Margin = new Thickness(16, 0, 0, 4) });
        left.Children.Add(_nav);
        var leftBorder = new Border { Child = left, BorderBrush = Res("DividerStrokeColorDefaultBrush"), BorderThickness = new Thickness(0, 0, 1, 0) };
        Children.Add(leftBorder);

        var scroll = new ScrollViewer { Content = _panel };
        SetColumn(scroll, 1);
        Children.Add(scroll);

        AddNav(Section.General, "", L.T("Settings_General"));
        AddNav(Section.Rdp, "", L.T("Settings_NavRdp"));
        AddNav(Section.Ssh, "", L.T("Settings_Ssh"));
        AddNav(Section.Security, "", L.T("Settings_Security"));
        AddNav(Section.Backups, "", L.T("Backup_Title"));
        AddNav(Section.About, "", L.T("Settings_NavAbout"));
        _nav.SelectionChanged += (_, _) =>
        {
            if (_nav.SelectedItem is ListViewItem { Tag: Section s })
            {
                _section = s;
                Build();
            }
        };
        _nav.SelectedIndex = 0;
    }

    public string? NodeId => null;

    private AppSettings S => _window.Settings;

    public void Refresh() => Build();

    private void AddNav(Section section, string glyph, string text)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        content.Children.Add(new FontIcon { Glyph = glyph, FontSize = 16 });
        content.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        _nav.Items.Add(new ListViewItem { Content = content, Tag = section });
    }

    private void Build()
    {
        _building = true;
        _panel.Children.Clear();
        if (!_window.Store.IsOpen)
        {
            _building = false;
            return;
        }
        switch (_section)
        {
            case Section.General:
                BuildGeneral();
                break;
            case Section.Rdp:
                BuildRdp();
                break;
            case Section.Ssh:
                BuildSsh();
                break;
            case Section.Security:
                BuildSecurity();
                break;
            case Section.Backups:
                BuildBackups();
                break;
            case Section.About:
                BuildAbout();
                break;
        }
        _building = false;
    }

    // ---- sections ----

    private void BuildGeneral()
    {
        Title(L.T("Settings_General"));
        Combo(L.T("Settings_Language"), "", new[] { ("en", "English"), ("ru", "Русский") }, S.Language, async v =>
        {
            S.Language = v;
            if (!await _window.SaveAsync()) return;
            if (await Dialogs.ConfirmAsync(L.T("Settings_Language"), L.T("Settings_LanguageRestart"), L.T("Settings_RestartNow"))) App.Restart();
        });
        Combo(L.T("Settings_Theme"), "", new[] { ("system", L.T("Theme_System")), ("light", L.T("Theme_Light")), ("dark", L.T("Theme_Dark")) }, S.Theme, async v =>
        {
            S.Theme = v;
            if (await _window.SaveAsync()) _window.ApplySettingsToUi();
        });
        Combo(L.T("Settings_Sort"), "", new[] { ("az", L.T("Tree_SortAz")), ("manual", L.T("Tree_SortManual")) }, S.Sort, async v =>
        {
            S.Sort = v;
            if (await _window.SaveAsync()) _window.RebuildTree();
        });
        Combo(L.T("Settings_TabWidth"), "", new[] { ("dynamic", L.T("TabWidth_Dynamic")), ("fixed", L.T("TabWidth_Fixed")) }, S.TabWidthMode, async v =>
        {
            S.TabWidthMode = v;
            if (await _window.SaveAsync()) _window.ApplySettingsToUi();
        });
    }

    private void BuildRdp()
    {
        Title(L.T("Settings_Rdp"));
        Hint(L.T("Settings_RdpHint"));
        Combo(L.T("Settings_RdpResolution"), "", ConnectionEditor.Resolutions.Select(r => (r, ConnectionEditor.ResolutionText(r))).ToList(), S.RdpResolution, async v =>
        {
            S.RdpResolution = v;
            await _window.SaveAsync();
        });
        Combo(L.T("Settings_RdpZoom"), "", ConnectionEditor.Zooms.Select(z => (z.ToString(CultureInfo.InvariantCulture), $"{z} %")).ToList(),
            S.RdpZoom.ToString(CultureInfo.InvariantCulture), async v =>
            {
                S.RdpZoom = int.Parse(v, CultureInfo.InvariantCulture);
                await _window.SaveAsync();
            });
        Toggle(L.T("Settings_RdpHighDpi"), L.T("Settings_RdpHighDpiHint"), S.RdpHighDpi, async v =>
        {
            S.RdpHighDpi = v;
            await _window.SaveAsync();
        });
        Combo(L.T("Settings_RdpColorDepth"), "", new[] { "32", "24", "16", "15" }.Select(b => (b, L.F("Settings_Bits", b))).ToList(),
            S.RdpColorDepth.ToString(CultureInfo.InvariantCulture), async v =>
            {
                S.RdpColorDepth = int.Parse(v, CultureInfo.InvariantCulture);
                await _window.SaveAsync();
            });
        Toggle(L.T("Settings_RdpClipboard"), "", S.RdpClipboard, async v =>
        {
            S.RdpClipboard = v;
            await _window.SaveAsync();
        });
        Combo(L.T("Settings_RdpSound"), "", new[] { ("local", L.T("Sound_Local")), ("remote", L.T("Sound_Remote")), ("off", L.T("Sound_Off")) }, S.RdpSound, async v =>
        {
            S.RdpSound = v;
            await _window.SaveAsync();
        });
        Toggle(L.T("Settings_RdpNla"), L.T("Settings_RdpNlaHint"), S.RdpNla, async v =>
        {
            S.RdpNla = v;
            await _window.SaveAsync();
        });
        Toggle(L.T("Settings_RdpCertCheck"), L.T("Settings_RdpCertCheckHint"), S.RdpCertCheck, async v =>
        {
            S.RdpCertCheck = v;
            await _window.SaveAsync();
        });
    }

    private void BuildSsh()
    {
        Title(L.T("Settings_Ssh"));
        Hint(L.T("Settings_SshNewSessions"));
        Combo(L.T("Settings_TerminalTheme"), "", new[] { ("dark", L.T("Terminal_Dark")), ("light", L.T("Terminal_Light")), ("app", L.T("Terminal_App")) }, S.TerminalTheme, async v =>
        {
            S.TerminalTheme = v;
            await _window.SaveAsync();
        });
        Number(L.T("Settings_FontSize"), S.SshFontSize, 9, 28, 1, async v =>
        {
            S.SshFontSize = v;
            await _window.SaveAsync();
        });
        Number(L.T("Settings_Scrollback"), S.SshScrollback, 1000, 100000, 1000, async v =>
        {
            S.SshScrollback = v;
            await _window.SaveAsync();
        });
        Toggle(L.T("Settings_HostKeyCheck"), L.T("Settings_HostKeyCheckHint"), S.SshHostKeyCheck, async v =>
        {
            S.SshHostKeyCheck = v;
            await _window.SaveAsync();
        });
    }

    private void BuildSecurity()
    {
        Title(L.T("Settings_Security"));
        var unlocked = _window.Store.Status == VaultStatus.Unlocked;
        var master = _window.Store.HasMasterPassword;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (master)
        {
            buttons.Children.Add(MakeButton(L.T("Settings_MasterChange"), unlocked, ChangeMasterAsync));
            buttons.Children.Add(MakeButton(L.T("Settings_MasterTurnOff"), unlocked, DisableMasterAsync));
        }
        else
        {
            buttons.Children.Add(MakeButton(L.T("Settings_MasterTurnOn"), unlocked, EnableMasterAsync));
        }
        Row(master ? L.T("Settings_MasterOn") : L.T("Settings_MasterOff"), L.T("Settings_MasterHint"), buttons);

        Group(L.T("Settings_VaultFile"));
        Row(L.T("Settings_VaultFile"), AppPaths.VaultFile, MakeButton(L.T("Settings_OpenFolder"), true, () =>
        {
            MainWindow.OpenFolder(AppPaths.DocumentsFolder);
            return Task.CompletedTask;
        }));
    }

    private void BuildBackups()
    {
        Title(L.T("Backup_Title"));
        Hint(L.T("Backup_Hint"));
        Toggle(L.T("Backup_Enabled"), "", S.BackupEnabled, async v =>
        {
            S.BackupEnabled = v;
            await _window.SaveAsync();
        });
        Combo(L.T("Backup_Frequency"), "", new[] { ("daily", L.T("Backup_Daily")), ("weekly", L.T("Backup_Weekly")), ("launch", L.T("Backup_Launch")) }, S.BackupFrequency, async v =>
        {
            S.BackupFrequency = v;
            await _window.SaveAsync();
        });
        var keepChoices = new[] { 3, 5, 7, 10, 14, 30 }.Union(new[] { S.BackupKeep }).OrderBy(n => n)
            .Select(n => (n.ToString(CultureInfo.InvariantCulture), L.P("Backup_KeepN", n))).ToList();
        Combo(L.T("Backup_Keep"), "", keepChoices, S.BackupKeep.ToString(CultureInfo.InvariantCulture), async v =>
        {
            S.BackupKeep = int.Parse(v, CultureInfo.InvariantCulture);
            await _window.SaveAsync();
        });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(MakeButton(L.T("Backup_Now"), true, BackupNowAsync));
        buttons.Children.Add(MakeButton(L.T("Settings_OpenFolder"), true, () =>
        {
            MainWindow.OpenFolder(AppPaths.BackupFolder);
            return Task.CompletedTask;
        }));
        Row(L.T("Backup_Folder"), AppPaths.BackupFolder, buttons);

        Group(L.T("Backup_List"));
        _panel.Children.Add(_backups);
        _ = FillBackupsAsync();
    }

    private void BuildAbout()
    {
        Title(L.T("Settings_NavAbout"));
        Row(L.F("About_Version", AppPaths.Version), L.T("About_Text"),
            new HyperlinkButton { Content = L.T("About_Releases"), NavigateUri = new Uri(AppPaths.ReleasesUrl) });
        Row(L.T("Settings_Log"), L.T("Settings_LogHint"), MakeButton(L.T("Menu_OpenLog"), true, () =>
        {
            MainWindow.OpenFolder(AppPaths.OwnLocalData);
            return Task.CompletedTask;
        }));
    }

    // ---- master password ----

    private async Task EnableMasterAsync()
    {
        var pw = await Dialogs.NewPasswordAsync(L.T("Settings_MasterTurnOn"), L.T("Settings_MasterHint"), L.T("Settings_MasterTurnOn"), 4, "Settings_TooShort");
        if (pw is null) return;
        await RunAsync(() => _window.Store.EnableMasterPasswordAsync(pw), L.T("Settings_MasterEnabled"));
    }

    private async Task DisableMasterAsync()
    {
        if (!await Dialogs.ConfirmAsync(L.T("Settings_MasterTurnOff"), L.T("Settings_MasterOffConfirm"), L.T("Settings_MasterTurnOff"))) return;
        await RunAsync(() => _window.Store.DisableMasterPasswordAsync(), L.T("Settings_MasterDisabled"));
    }

    private async Task ChangeMasterAsync()
    {
        string? current = null;
        var ok = await Dialogs.PasswordAsync(L.T("Settings_MasterChange"), L.T("Settings_CurrentPassword"), L.T("Common_Next"), async pw =>
        {
            try
            {
                if (_window.Store.File.Kdf is not { } kdf) return null;
                var key = await VaultCrypto.DeriveKeyAsync(pw, kdf);
                if (!VaultCrypto.CheckKey(_window.Store.File.Sentinel, key)) return L.T("Lock_Wrong");
                current = pw;
                return null;
            }
            catch (Exception e)
            {
                return e.Message;
            }
        });
        if (!ok || current is null) return;
        var pw = await Dialogs.NewPasswordAsync(L.T("Settings_MasterChange"), L.T("Settings_NewPassword"), L.T("Common_Save"), 4, "Settings_TooShort");
        if (pw is null) return;
        await RunAsync(() => _window.Store.ChangeMasterPasswordAsync(current, pw), L.T("Settings_MasterChanged"));
    }

    private async Task RunAsync(Func<Task> action, string done)
    {
        if (!_window.EnsureWritable()) return;
        try
        {
            await action();
            await Dialogs.MessageAsync(L.T("Settings_Security"), done);
        }
        catch (VaultChangedOnDiskException)
        {
            await _window.ReloadFromDiskAsync();
            await Dialogs.MessageAsync(L.T("Vault_ChangedTitle"), L.T("Vault_ChangedText"));
        }
        catch (WrongPasswordException)
        {
            await Dialogs.MessageAsync(L.T("Settings_Security"), L.T("Lock_Wrong"));
        }
        catch (Exception e)
        {
            Log.Error("master password", e);
            await Dialogs.MessageAsync(L.T("Settings_Security"), L.F("Settings_MasterFailed", e.Message));
        }
        Build();
    }

    // ---- backups ----

    private async Task BackupNowAsync()
    {
        try
        {
            await _window.Store.BackupAsync("manual", S.BackupKeep);
            _window.ShowStatus(L.T("Backup_Made"), InfoBarSeverity.Success);
        }
        catch (Exception e)
        {
            Log.Error("backup", e);
            await Dialogs.MessageAsync(L.T("Backup_Title"), e.Message);
        }
        await FillBackupsAsync();
    }

    private async Task FillBackupsAsync()
    {
        List<BackupInfo> list;
        try
        {
            list = await _window.Store.ListBackupsAsync();
        }
        catch (Exception e)
        {
            Log.Error("list backups", e);
            list = [];
        }
        _backups.Children.Clear();
        if (list.Count == 0)
        {
            _backups.Children.Add(new TextBlock { Text = L.T("Backup_Empty"), Foreground = Secondary() });
            return;
        }
        foreach (var b in list)
        {
            var kind = b.Kind switch
            {
                BackupKind.Auto => L.T("Backup_KindAuto"),
                BackupKind.Restore => L.T("Backup_KindRestore"),
                BackupKind.Update => L.F("Backup_KindUpdate", b.Version ?? ""),
                _ => L.T("Backup_KindManual"),
            };
            var access = b.Access switch
            {
                BackupAccess.Master => " · " + L.T("Backup_WithMaster"),
                BackupAccess.OtherKey => " · " + L.T("Backup_OtherKeyShort"),
                BackupAccess.Damaged => " · " + L.T("Backup_Damaged"),
                _ => "",
            };
            var when = b.Time.ToLocalTime().ToString("g", Strings.Culture);
            var canRestore = b.Access is BackupAccess.Key or BackupAccess.Master;
            var restore = MakeButton(L.T("Backup_Restore"), canRestore, async () =>
            {
                if (!await Dialogs.ConfirmAsync(L.T("Backup_Restore"), L.F("Backup_RestoreConfirm", when), L.T("Backup_Restore"))) return;
                await _window.RestoreBackupAsync(b.Name);
                Build();
            });
            _backups.Children.Add(Card(when, $"{kind} · {SizeText(b.Size)}{access}", restore));
        }
    }

    private static string SizeText(long bytes) =>
        bytes < 1024 ? L.F("Size_Bytes", bytes) : L.F("Size_Kilobytes", Math.Round(bytes / 1024.0, 1));

    // ---- building blocks ----

    private static Style St(string key) => (Style)Application.Current.Resources[key];

    private static Brush Res(string key) => (Brush)Application.Current.Resources[key];

    private static Brush Secondary() => Res("TextFillColorSecondaryBrush");

    private void Title(string text) =>
        _panel.Children.Add(new TextBlock { Text = text, Style = St("TitleTextBlockStyle"), Margin = new Thickness(0, 0, 0, 8) });

    /// <summary>A heading inside a section.</summary>
    private void Group(string text) =>
        _panel.Children.Add(new TextBlock { Text = text, Style = St("BodyStrongTextBlockStyle"), Margin = new Thickness(0, 18, 0, 4) });

    private void Hint(string text)
    {
        if (text.Length == 0) return;
        _panel.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Secondary(), Margin = new Thickness(0, 0, 0, 8) });
    }

    /// <summary>One setting: name and hint at the left, its control at the right.</summary>
    private static Border Card(string title, string hint, FrameworkElement control)
    {
        var grid = new Grid { ColumnSpacing = 16 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2 };
        text.Children.Add(new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap });
        if (hint.Length > 0)
            text.Children.Add(new TextBlock { Text = hint, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, Style = St("CaptionTextBlockStyle"), Foreground = Secondary() });
        grid.Children.Add(text);
        control.VerticalAlignment = VerticalAlignment.Center;
        SetColumn(control, 1);
        grid.Children.Add(control);
        return new Border
        {
            Child = grid,
            Background = Res("CardBackgroundFillColorDefaultBrush"),
            BorderBrush = Res("CardStrokeColorDefaultBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(16, 12, 16, 12),
            MinHeight = 60,
        };
    }

    private void Row(string title, string hint, FrameworkElement control) => _panel.Children.Add(Card(title, hint, control));

    private void Combo(string title, string hint, IReadOnlyList<(string Value, string Text)> items, string current, Func<string, Task> changed)
    {
        var box = new ComboBox { MinWidth = 220 };
        foreach (var (_, text) in items) box.Items.Add(text);
        box.SelectedIndex = Math.Max(0, items.ToList().FindIndex(i => i.Value == current));
        box.SelectionChanged += async (_, _) =>
        {
            if (_building || box.SelectedIndex < 0) return;
            await changed(items[box.SelectedIndex].Value);
        };
        Row(title, hint, box);
    }

    private void Toggle(string title, string hint, bool value, Func<bool, Task> changed)
    {
        var toggle = new ToggleSwitch { IsOn = value, OnContent = L.T("Common_On"), OffContent = L.T("Common_Off"), MinWidth = 0 };
        toggle.Toggled += async (_, _) =>
        {
            if (_building) return;
            await changed(toggle.IsOn);
        };
        Row(title, hint, toggle);
    }

    private void Number(string title, int value, int min, int max, int step, Func<int, Task> changed)
    {
        var box = new NumberBox
        {
            Value = value,
            Minimum = min,
            Maximum = max,
            SmallChange = step,
            LargeChange = step * 10,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline,
            MinWidth = 160,
        };
        box.ValueChanged += async (_, args) =>
        {
            if (_building || double.IsNaN(args.NewValue)) return;
            await changed((int)Math.Clamp(Math.Round(args.NewValue), min, max));
        };
        Row(title, "", box);
    }

    private static Button MakeButton(string text, bool enabled, Func<Task> click)
    {
        var b = new Button { Content = text, IsEnabled = enabled };
        b.Click += async (_, _) =>
        {
            b.IsEnabled = false;
            try
            {
                await click();
            }
            finally
            {
                b.IsEnabled = enabled;
            }
        };
        return b;
    }

    public void SetSelected(bool selected)
    {
        if (selected && _section == Section.Backups) _ = FillBackupsAsync();
    }

    public void UpdateNative()
    {
    }

    public void Close()
    {
    }
}
