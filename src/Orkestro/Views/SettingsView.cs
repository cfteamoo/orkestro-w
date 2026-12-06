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
/// The content of the settings window: section icons along the top, then compact rows — the name
/// at the left (right-aligned), the switch or list at the right, a short hint after it. The
/// settings are stored in the connections file.
/// </summary>
public sealed partial class SettingsView : Grid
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

    private const double LabelWidth = 170;

    private readonly MainWindow _window;
    private readonly StackPanel _sections = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Spacing = 2, Padding = new Thickness(8) };
    private readonly StackPanel _panel = new() { Spacing = 2, Padding = new Thickness(24, 14, 24, 18) };
    private readonly StackPanel _backups = new() { Spacing = 2 };
    private readonly Dictionary<Section, Button> _sectionButtons = [];
    private Section _section = Section.General;
    private bool _building;

    public SettingsView(MainWindow window)
    {
        _window = window;
        Background = Res("SolidBackgroundFillColorBaseBrush");
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var top = new Border { Child = _sections, BorderBrush = Res("DividerStrokeColorDefaultBrush"), BorderThickness = new Thickness(0, 0, 0, 1) };
        Children.Add(top);
        var scroll = new ScrollViewer { Content = _panel };
        SetRow(scroll, 1);
        Children.Add(scroll);

        AddSection(Section.General, "", L.T("Settings_General"));
        AddSection(Section.Rdp, "", L.T("Settings_NavRdp"));
        AddSection(Section.Ssh, "", L.T("Settings_Ssh"));
        AddSection(Section.Security, "", L.T("Settings_NavSecurity"));
        AddSection(Section.Backups, "", L.T("Backup_Title"));
        AddSection(Section.About, "", L.T("Settings_NavAbout"));
        Build();
    }

    private AppSettings S => _window.Settings;

    public void Refresh() => Build();

    private void AddSection(Section section, string glyph, string text)
    {
        var content = new StackPanel { Spacing = 2, MinWidth = 64 };
        content.Children.Add(new FontIcon { Glyph = glyph, FontSize = 18 });
        content.Children.Add(new TextBlock { Text = text, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center });
        var button = new Button
        {
            Content = content,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(8, 5, 8, 5),
        };
        button.Click += (_, _) =>
        {
            _section = section;
            Build();
        };
        _sectionButtons[section] = button;
        _sections.Children.Add(button);
    }

    private void Build()
    {
        _building = true;
        foreach (var (section, button) in _sectionButtons)
        {
            button.Background = section == _section ? Res("SubtleFillColorSecondaryBrush") : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        }
        _panel.Children.Clear();
        if (_window.Store.IsOpen)
        {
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
        }
        _building = false;
    }

    // ---- sections ----

    private void BuildGeneral()
    {
        Combo(L.T("Settings_Language"), new[] { ("en", "English"), ("ru", "Русский") }, S.Language, async v =>
        {
            S.Language = v;
            if (!await _window.SaveAsync()) return;
            if (await Dialogs.ConfirmAsync(L.T("Settings_Language"), L.T("Settings_LanguageRestart"), L.T("Settings_RestartNow"), XamlRoot)) App.Restart();
        });
        Combo(L.T("Settings_Theme"), new[] { ("system", L.T("Theme_System")), ("light", L.T("Theme_Light")), ("dark", L.T("Theme_Dark")) }, S.Theme, async v =>
        {
            S.Theme = v;
            if (!await _window.SaveAsync()) return;
            _window.ApplySettingsToUi();
            RequestedTheme = _window.ActualTheme;
        });
        Combo(L.T("Settings_Sort"), new[] { ("az", L.T("Tree_SortAz")), ("manual", L.T("Tree_SortManual")) }, S.Sort, async v =>
        {
            S.Sort = v;
            if (await _window.SaveAsync()) _window.RebuildTree();
        });
        Combo(L.T("Settings_TabWidth"), new[] { ("dynamic", L.T("TabWidth_Dynamic")), ("fixed", L.T("TabWidth_Fixed")) }, S.TabWidthMode, async v =>
        {
            S.TabWidthMode = v;
            if (await _window.SaveAsync()) _window.ApplySettingsToUi();
        });
    }

    private void BuildRdp()
    {
        Combo(L.T("Editor_Resolution"), ConnectionEditor.Resolutions.Select(r => (r, ConnectionEditor.ResolutionText(r))).ToList(), S.RdpResolution, async v =>
        {
            S.RdpResolution = v;
            await _window.SaveAsync();
        });
        Combo(L.T("Editor_Zoom"), ConnectionEditor.Zooms.Select(z => (z.ToString(CultureInfo.InvariantCulture), $"{z} %")).ToList(),
            S.RdpZoom.ToString(CultureInfo.InvariantCulture), async v =>
            {
                S.RdpZoom = int.Parse(v, CultureInfo.InvariantCulture);
                await _window.SaveAsync();
            });
        Combo(L.T("Settings_RdpColorDepth"), new[] { "32", "24", "16", "15" }.Select(b => (b, L.F("Settings_Bits", b))).ToList(),
            S.RdpColorDepth.ToString(CultureInfo.InvariantCulture), async v =>
            {
                S.RdpColorDepth = int.Parse(v, CultureInfo.InvariantCulture);
                await _window.SaveAsync();
            });
        Combo(L.T("Editor_Sound"), new[] { ("local", L.T("Sound_Local")), ("remote", L.T("Sound_Remote")), ("off", L.T("Sound_Off")) }, S.RdpSound, async v =>
        {
            S.RdpSound = v;
            await _window.SaveAsync();
        });
        Toggle(L.T("Editor_HighDpi"), L.T("Settings_RdpHighDpiShort"), S.RdpHighDpi, async v =>
        {
            S.RdpHighDpi = v;
            await _window.SaveAsync();
        });
        Toggle(L.T("Editor_Clipboard"), "", S.RdpClipboard, async v =>
        {
            S.RdpClipboard = v;
            await _window.SaveAsync();
        });
        Toggle(L.T("Editor_Nla"), L.T("Settings_RdpNlaHint"), S.RdpNla, async v =>
        {
            S.RdpNla = v;
            await _window.SaveAsync();
        });
        Toggle(L.T("Editor_CertCheck"), L.T("Settings_RdpCertCheckShort"), S.RdpCertCheck, async v =>
        {
            S.RdpCertCheck = v;
            await _window.SaveAsync();
        });
        Note(L.T("Settings_RdpHint"));
    }

    private void BuildSsh()
    {
        Combo(L.T("Editor_Colors"), new[] { ("dark", L.T("Terminal_Dark")), ("light", L.T("Terminal_Light")), ("app", L.T("Terminal_App")) }, S.TerminalTheme, async v =>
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
        Toggle(L.T("Editor_HostKey"), L.T("Settings_HostKeyShort"), S.SshHostKeyCheck, async v =>
        {
            S.SshHostKeyCheck = v;
            await _window.SaveAsync();
        });
        Note(L.T("Settings_SshNewSessions"));
    }

    private void BuildSecurity()
    {
        var unlocked = _window.Store.Status == VaultStatus.Unlocked;
        var master = _window.Store.HasMasterPassword;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        buttons.Children.Add(new TextBlock { Text = master ? L.T("Common_On") : L.T("Common_Off"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        if (master)
        {
            buttons.Children.Add(MakeButton(L.T("Settings_MasterChange"), unlocked, ChangeMasterAsync));
            buttons.Children.Add(MakeButton(L.T("Settings_MasterTurnOff"), unlocked, DisableMasterAsync));
        }
        else
        {
            buttons.Children.Add(MakeButton(L.T("Settings_MasterTurnOn"), unlocked, EnableMasterAsync));
        }
        Row(L.T("Lock_Title"), buttons);
        Note(L.T("Settings_MasterHint"));
        Row(L.T("Settings_VaultFile"), MakeButton(L.T("Settings_OpenFolder"), true, () =>
        {
            MainWindow.OpenFolder(AppPaths.DocumentsFolder);
            return Task.CompletedTask;
        }));
        Note(AppPaths.VaultFile);
    }

    private void BuildBackups()
    {
        Toggle(L.T("Backup_Enabled"), "", S.BackupEnabled, async v =>
        {
            S.BackupEnabled = v;
            await _window.SaveAsync();
        });
        Combo(L.T("Backup_Frequency"), new[] { ("daily", L.T("Backup_Daily")), ("weekly", L.T("Backup_Weekly")), ("launch", L.T("Backup_Launch")) }, S.BackupFrequency, async v =>
        {
            S.BackupFrequency = v;
            await _window.SaveAsync();
        });
        var keepChoices = new[] { 3, 5, 7, 10, 14, 30 }.Union(new[] { S.BackupKeep }).OrderBy(n => n)
            .Select(n => (n.ToString(CultureInfo.InvariantCulture), L.P("Backup_KeepN", n))).ToList();
        Combo(L.T("Backup_Keep"), keepChoices, S.BackupKeep.ToString(CultureInfo.InvariantCulture), async v =>
        {
            S.BackupKeep = int.Parse(v, CultureInfo.InvariantCulture);
            await _window.SaveAsync();
        });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        buttons.Children.Add(MakeButton(L.T("Backup_Now"), true, BackupNowAsync));
        buttons.Children.Add(MakeButton(L.T("Settings_OpenFolder"), true, () =>
        {
            MainWindow.OpenFolder(AppPaths.BackupFolder);
            return Task.CompletedTask;
        }));
        Row("", buttons);
        _panel.Children.Add(new TextBlock { Text = L.T("Backup_List"), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 4) });
        _panel.Children.Add(_backups);
        _ = FillBackupsAsync();
    }

    private void BuildAbout()
    {
        Row(L.T("Settings_Version"), new TextBlock { Text = AppPaths.Version, VerticalAlignment = VerticalAlignment.Center });
        Row("", new HyperlinkButton { Content = L.T("About_Releases"), NavigateUri = new Uri(AppPaths.ReleasesUrl), Padding = new Thickness(0) });
        Row(L.T("Settings_Log"), MakeButton(L.T("Menu_OpenLog"), true, () =>
        {
            MainWindow.OpenFolder(AppPaths.OwnLocalData);
            return Task.CompletedTask;
        }));
        Note(L.T("Settings_LogHint"));
        Note(L.T("About_Text"));
    }

    // ---- master password ----

    private async Task EnableMasterAsync()
    {
        var pw = await Dialogs.NewPasswordAsync(L.T("Settings_MasterTurnOn"), L.T("Settings_MasterHint"), L.T("Settings_MasterTurnOn"), 4, "Settings_TooShort", XamlRoot);
        if (pw is null) return;
        await RunAsync(() => _window.Store.EnableMasterPasswordAsync(pw), L.T("Settings_MasterEnabled"));
    }

    private async Task DisableMasterAsync()
    {
        if (!await Dialogs.ConfirmAsync(L.T("Settings_MasterTurnOff"), L.T("Settings_MasterOffConfirm"), L.T("Settings_MasterTurnOff"), XamlRoot)) return;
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
        }, XamlRoot);
        if (!ok || current is null) return;
        var pw = await Dialogs.NewPasswordAsync(L.T("Settings_MasterChange"), L.T("Settings_NewPassword"), L.T("Common_Save"), 4, "Settings_TooShort", XamlRoot);
        if (pw is null) return;
        await RunAsync(() => _window.Store.ChangeMasterPasswordAsync(current, pw), L.T("Settings_MasterChanged"));
    }

    private async Task RunAsync(Func<Task> action, string done)
    {
        if (!_window.EnsureWritable()) return;
        try
        {
            await action();
            await Dialogs.MessageAsync(L.T("Settings_Security"), done, XamlRoot);
        }
        catch (VaultChangedOnDiskException)
        {
            await _window.ReloadFromDiskAsync();
            await Dialogs.MessageAsync(L.T("Vault_ChangedTitle"), L.T("Vault_ChangedText"), XamlRoot);
        }
        catch (WrongPasswordException)
        {
            await Dialogs.MessageAsync(L.T("Settings_Security"), L.T("Lock_Wrong"), XamlRoot);
        }
        catch (Exception e)
        {
            Log.Error("master password", e);
            await Dialogs.MessageAsync(L.T("Settings_Security"), L.F("Settings_MasterFailed", e.Message), XamlRoot);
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
            await Dialogs.MessageAsync(L.T("Backup_Title"), e.Message, XamlRoot);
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
            var row = new Grid { ColumnSpacing = 10, Padding = new Thickness(0, 3, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(new TextBlock { Text = when, VerticalAlignment = VerticalAlignment.Center });
            var info = new TextBlock { Text = $"{kind} · {SizeText(b.Size)}{access}", Foreground = Secondary(), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            SetColumn(info, 1);
            row.Children.Add(info);
            var restore = MakeButton(L.T("Backup_Restore"), b.Access is BackupAccess.Key or BackupAccess.Master, async () =>
            {
                if (!await Dialogs.ConfirmAsync(L.T("Backup_Restore"), L.F("Backup_RestoreConfirm", when), L.T("Backup_Restore"), XamlRoot)) return;
                await _window.RestoreBackupAsync(b.Name);
                Build();
            });
            SetColumn(restore, 2);
            row.Children.Add(restore);
            _backups.Children.Add(row);
        }
    }

    private static string SizeText(long bytes) =>
        bytes < 1024 ? L.F("Size_Bytes", bytes) : L.F("Size_Kilobytes", Math.Round(bytes / 1024.0, 1));

    // ---- building blocks ----

    private static Brush Res(string key) => (Brush)Application.Current.Resources[key];

    private static Brush Secondary() => Res("TextFillColorSecondaryBrush");

    /// <summary>One setting: its name at the left (right-aligned), the control at the right.</summary>
    private void Row(string label, FrameworkElement control, string hint = "")
    {
        var grid = new Grid { ColumnSpacing = 12, MinHeight = 34 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(new TextBlock
        {
            Text = label,
            Foreground = Secondary(),
            TextAlignment = TextAlignment.Right,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        });
        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        control.VerticalAlignment = VerticalAlignment.Center;
        right.Children.Add(control);
        if (hint.Length > 0)
            right.Children.Add(new TextBlock { Text = hint, Foreground = Secondary(), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 300 });
        SetColumn(right, 1);
        grid.Children.Add(right);
        _panel.Children.Add(grid);
    }

    /// <summary>A small grey line under the rows, in the controls' column.</summary>
    private void Note(string text) =>
        _panel.Children.Add(new TextBlock
        {
            Text = text,
            Foreground = Secondary(),
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true,
            Margin = new Thickness(LabelWidth + 12, 2, 0, 8),
        });

    private void Combo(string label, IReadOnlyList<(string Value, string Text)> items, string current, Func<string, Task> changed)
    {
        var box = new ComboBox { MinWidth = 190 };
        foreach (var (_, text) in items) box.Items.Add(text);
        box.SelectedIndex = Math.Max(0, items.ToList().FindIndex(i => i.Value == current));
        box.SelectionChanged += async (_, _) =>
        {
            if (_building || box.SelectedIndex < 0) return;
            await changed(items[box.SelectedIndex].Value);
        };
        Row(label, box);
    }

    private void Toggle(string label, string hint, bool value, Func<bool, Task> changed)
    {
        var toggle = new ToggleSwitch { IsOn = value, OnContent = null, OffContent = null, MinWidth = 0 };
        toggle.Toggled += async (_, _) =>
        {
            if (_building) return;
            await changed(toggle.IsOn);
        };
        Row(label, toggle, hint);
    }

    private void Number(string label, int value, int min, int max, int step, Func<int, Task> changed)
    {
        var box = new NumberBox
        {
            Value = value,
            Minimum = min,
            Maximum = max,
            SmallChange = step,
            LargeChange = step * 10,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline,
            MinWidth = 130,
        };
        box.ValueChanged += async (_, args) =>
        {
            if (_building || double.IsNaN(args.NewValue)) return;
            await changed((int)Math.Clamp(Math.Round(args.NewValue), min, max));
        };
        Row(label, box);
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
}
