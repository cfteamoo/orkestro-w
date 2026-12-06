using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Orkestro.Core.Localization;
using Orkestro.Core.Model;
using Orkestro.Core.Vault;
using Orkestro.Services;

namespace Orkestro.Views;

/// <summary>
/// The settings, in a tab. They are stored in the connections file, so Orkestro Classic sees the
/// same ones; while Classic is open they can only be looked at.
/// </summary>
public sealed partial class SettingsView : Grid, ITabContent
{
    private readonly MainWindow _window;
    private readonly StackPanel _panel = new() { Spacing = 6, MaxWidth = 720, Padding = new Thickness(32, 24, 32, 40), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly StackPanel _backups = new() { Spacing = 4 };
    private bool _building;

    public SettingsView(MainWindow window)
    {
        _window = window;
        Children.Add(new ScrollViewer { Content = _panel });
        Build();
    }

    public string? NodeId => null;

    private AppSettings S => _window.Settings;

    public void Refresh() => Build();

    private void Build()
    {
        _building = true;
        _panel.Children.Clear();
        _panel.Children.Add(new TextBlock { Text = L.T("Settings_Title"), Style = St("TitleTextBlockStyle"), Margin = new Thickness(0, 0, 0, 8) });
        if (_window.IsReadOnly)
        {
            _panel.Children.Add(new InfoBar { IsOpen = true, IsClosable = false, Severity = InfoBarSeverity.Warning, Title = L.T("ReadOnly_Title"), Message = L.T("ReadOnly_SettingsText") });
        }
        if (!_window.Store.IsOpen)
        {
            _building = false;
            return;
        }
        var enabled = !_window.IsReadOnly;

        // ---- general ----
        Section(L.T("Settings_General"));
        Combo(L.T("Settings_Language"), new[] { ("en", "English"), ("ru", "Русский") }, S.Language, enabled, async v =>
        {
            S.Language = v;
            if (!await _window.SaveAsync()) return;
            if (await Dialogs.ConfirmAsync(L.T("Settings_Language"), L.T("Settings_LanguageRestart"), L.T("Settings_RestartNow"))) App.Restart();
        });
        Combo(L.T("Settings_Theme"), new[] { ("system", L.T("Theme_System")), ("light", L.T("Theme_Light")), ("dark", L.T("Theme_Dark")) }, S.Theme, enabled, async v =>
        {
            S.Theme = v;
            if (await _window.SaveAsync()) _window.ApplySettingsToUi();
        });
        Combo(L.T("Settings_Sort"), new[] { ("az", L.T("Tree_SortAz")), ("manual", L.T("Tree_SortManual")) }, S.Sort, enabled, async v =>
        {
            S.Sort = v;
            if (await _window.SaveAsync()) _window.RebuildTree();
        });
        Combo(L.T("Settings_TabWidth"), new[] { ("dynamic", L.T("TabWidth_Dynamic")), ("fixed", L.T("TabWidth_Fixed")) }, S.TabWidthMode, enabled, async v =>
        {
            S.TabWidthMode = v;
            if (await _window.SaveAsync()) _window.ApplySettingsToUi();
        });

        // ---- Remote Desktop ----
        Section(L.T("Settings_Rdp"));
        Hint(L.T("Settings_RdpHint"));
        Combo(L.T("Settings_RdpResolution"), ConnectionEditor.Resolutions.Select(r => (r, ConnectionEditor.ResolutionText(r))).ToList(), S.RdpResolution, enabled, async v =>
        {
            S.RdpResolution = v;
            await _window.SaveAsync();
        });
        Combo(L.T("Settings_RdpZoom"), ConnectionEditor.Zooms.Select(z => (z.ToString(CultureInfo.InvariantCulture), $"{z} %")).ToList(),
            S.RdpZoom.ToString(CultureInfo.InvariantCulture), enabled, async v =>
            {
                S.RdpZoom = int.Parse(v, CultureInfo.InvariantCulture);
                await _window.SaveAsync();
            });
        Toggle(L.T("Settings_RdpHighDpi"), L.T("Settings_RdpHighDpiHint"), S.RdpHighDpi, enabled, async v =>
        {
            S.RdpHighDpi = v;
            await _window.SaveAsync();
        });
        Combo(L.T("Settings_RdpColorDepth"), new[] { "32", "24", "16", "15" }.Select(b => (b, L.F("Settings_Bits", b))).ToList(),
            S.RdpColorDepth.ToString(CultureInfo.InvariantCulture), enabled, async v =>
            {
                S.RdpColorDepth = int.Parse(v, CultureInfo.InvariantCulture);
                await _window.SaveAsync();
            });
        Toggle(L.T("Settings_RdpClipboard"), "", S.RdpClipboard, enabled, async v =>
        {
            S.RdpClipboard = v;
            await _window.SaveAsync();
        });
        Combo(L.T("Settings_RdpSound"), new[] { ("local", L.T("Sound_Local")), ("remote", L.T("Sound_Remote")), ("off", L.T("Sound_Off")) }, S.RdpSound, enabled, async v =>
        {
            S.RdpSound = v;
            await _window.SaveAsync();
        });
        Toggle(L.T("Settings_RdpNla"), L.T("Settings_RdpNlaHint"), S.RdpNla, enabled, async v =>
        {
            S.RdpNla = v;
            await _window.SaveAsync();
        });
        Toggle(L.T("Settings_RdpCertCheck"), L.T("Settings_RdpCertCheckHint"), S.RdpCertCheck, enabled, async v =>
        {
            S.RdpCertCheck = v;
            await _window.SaveAsync();
        });

        // ---- SSH ----
        Section(L.T("Settings_Ssh"));
        Combo(L.T("Settings_TerminalTheme"), new[] { ("dark", L.T("Terminal_Dark")), ("light", L.T("Terminal_Light")), ("app", L.T("Terminal_App")) }, S.TerminalTheme, enabled, async v =>
        {
            S.TerminalTheme = v;
            await _window.SaveAsync();
        });
        Number(L.T("Settings_FontSize"), S.SshFontSize, 9, 28, 1, enabled, async v =>
        {
            S.SshFontSize = v;
            await _window.SaveAsync();
        });
        Number(L.T("Settings_Scrollback"), S.SshScrollback, 1000, 100000, 1000, enabled, async v =>
        {
            S.SshScrollback = v;
            await _window.SaveAsync();
        });
        Toggle(L.T("Settings_HostKeyCheck"), L.T("Settings_HostKeyCheckHint"), S.SshHostKeyCheck, enabled, async v =>
        {
            S.SshHostKeyCheck = v;
            await _window.SaveAsync();
        });
        Hint(L.T("Settings_SshNewSessions"));

        // ---- security ----
        Section(L.T("Settings_Security"));
        Hint(L.T("Settings_MasterHint"));
        var unlocked = _window.Store.Status == VaultStatus.Unlocked;
        var master = _window.Store.HasMasterPassword;
        var masterRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 4, 0, 4) };
        masterRow.Children.Add(new TextBlock
        {
            Text = master ? L.T("Settings_MasterOn") : L.T("Settings_MasterOff"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
        });
        if (master)
        {
            masterRow.Children.Add(MakeButton(L.T("Settings_MasterChange"), enabled && unlocked, ChangeMasterAsync));
            masterRow.Children.Add(MakeButton(L.T("Settings_MasterTurnOff"), enabled && unlocked, DisableMasterAsync));
        }
        else
        {
            masterRow.Children.Add(MakeButton(L.T("Settings_MasterTurnOn"), enabled && unlocked, EnableMasterAsync));
        }
        _panel.Children.Add(masterRow);

        // ---- backups ----
        Section(L.T("Backup_Title"));
        Hint(L.T("Backup_Hint"));
        Toggle(L.T("Backup_Enabled"), "", S.BackupEnabled, enabled, async v =>
        {
            S.BackupEnabled = v;
            await _window.SaveAsync();
        });
        Combo(L.T("Backup_Frequency"), new[] { ("daily", L.T("Backup_Daily")), ("weekly", L.T("Backup_Weekly")), ("launch", L.T("Backup_Launch")) }, S.BackupFrequency, enabled, async v =>
        {
            S.BackupFrequency = v;
            await _window.SaveAsync();
        });
        var keepChoices = new[] { 3, 5, 7, 10, 14, 30 }.Union(new[] { S.BackupKeep }).OrderBy(n => n)
            .Select(n => (n.ToString(CultureInfo.InvariantCulture), L.P("Backup_KeepN", n))).ToList();
        Combo(L.T("Backup_Keep"), keepChoices, S.BackupKeep.ToString(CultureInfo.InvariantCulture), enabled, async v =>
        {
            S.BackupKeep = int.Parse(v, CultureInfo.InvariantCulture);
            await _window.SaveAsync();
        });
        var backupButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 6, 0, 6) };
        backupButtons.Children.Add(MakeButton(L.T("Backup_Now"), _window.Store.IsOpen, BackupNowAsync));
        backupButtons.Children.Add(MakeButton(L.T("Settings_OpenFolder"), true, () =>
        {
            MainWindow.OpenFolder(AppPaths.BackupFolder);
            return Task.CompletedTask;
        }));
        _panel.Children.Add(backupButtons);
        _panel.Children.Add(new TextBlock { Text = L.T("Backup_List"), Style = St("BodyStrongTextBlockStyle"), Margin = new Thickness(0, 6, 0, 2) });
        _panel.Children.Add(_backups);
        _ = FillBackupsAsync();

        // ---- the file ----
        Section(L.T("Settings_VaultFile"));
        _panel.Children.Add(new TextBlock { Text = AppPaths.VaultFile, IsTextSelectionEnabled = true, TextWrapping = TextWrapping.Wrap });
        _panel.Children.Add(MakeButton(L.T("Settings_OpenFolder"), true, () =>
        {
            MainWindow.OpenFolder(AppPaths.DocumentsFolder);
            return Task.CompletedTask;
        }));
        Hint(L.T("Settings_SharedWithClassic"));

        // ---- about ----
        Section(L.T("Menu_About"));
        _panel.Children.Add(new TextBlock { Text = L.F("About_Version", AppPaths.Version) });
        _panel.Children.Add(new HyperlinkButton { Content = L.T("About_Releases"), NavigateUri = new Uri(AppPaths.ReleasesUrl), Padding = new Thickness(0) });
        _building = false;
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
            var row = new Grid { ColumnSpacing = 12, Padding = new Thickness(0, 2, 0, 2) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var info = new StackPanel();
            info.Children.Add(new TextBlock { Text = b.Time.ToLocalTime().ToString("g", Strings.Culture) });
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
            info.Children.Add(new TextBlock { Text = $"{kind} · {SizeText(b.Size)}{access}", Foreground = Secondary(), Style = St("CaptionTextBlockStyle") });
            row.Children.Add(info);
            var canRestore = !_window.IsReadOnly && b.Access is BackupAccess.Key or BackupAccess.Master;
            var restore = MakeButton(L.T("Backup_Restore"), canRestore, async () =>
            {
                if (!await Dialogs.ConfirmAsync(L.T("Backup_Restore"), L.F("Backup_RestoreConfirm", b.Time.ToLocalTime().ToString("g", Strings.Culture)), L.T("Backup_Restore"))) return;
                await _window.RestoreBackupAsync(b.Name);
                Build();
            });
            restore.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(restore, 1);
            row.Children.Add(restore);
            _backups.Children.Add(row);
        }
    }

    private static string SizeText(long bytes) =>
        bytes < 1024 ? L.F("Size_Bytes", bytes) : L.F("Size_Kilobytes", Math.Round(bytes / 1024.0, 1));

    // ---- building blocks ----

    private static Style St(string key) => (Style)Application.Current.Resources[key];

    private static Microsoft.UI.Xaml.Media.Brush Secondary() => (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"];

    private void Section(string title) =>
        _panel.Children.Add(new TextBlock { Text = title, Style = St("SubtitleTextBlockStyle"), Margin = new Thickness(0, 20, 0, 4) });

    private void Hint(string text)
    {
        if (text.Length == 0) return;
        _panel.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Secondary(), Style = St("CaptionTextBlockStyle"), Margin = new Thickness(0, 0, 0, 4) });
    }

    private void Combo(string header, IReadOnlyList<(string Value, string Text)> items, string current, bool enabled, Func<string, Task> changed)
    {
        var box = new ComboBox { Header = header, MinWidth = 280, IsEnabled = enabled, Margin = new Thickness(0, 4, 0, 4) };
        foreach (var (_, text) in items) box.Items.Add(text);
        box.SelectedIndex = Math.Max(0, items.ToList().FindIndex(i => i.Value == current));
        box.SelectionChanged += async (_, _) =>
        {
            if (_building || box.SelectedIndex < 0) return;
            await changed(items[box.SelectedIndex].Value);
        };
        _panel.Children.Add(box);
    }

    private void Toggle(string header, string hint, bool value, bool enabled, Func<bool, Task> changed)
    {
        var toggle = new ToggleSwitch { Header = header, IsOn = value, IsEnabled = enabled, OnContent = L.T("Common_On"), OffContent = L.T("Common_Off") };
        toggle.Toggled += async (_, _) =>
        {
            if (_building) return;
            await changed(toggle.IsOn);
        };
        _panel.Children.Add(toggle);
        Hint(hint);
    }

    private void Number(string header, int value, int min, int max, int step, bool enabled, Func<int, Task> changed)
    {
        var box = new NumberBox
        {
            Header = header,
            Value = value,
            Minimum = min,
            Maximum = max,
            SmallChange = step,
            LargeChange = step * 10,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline,
            IsEnabled = enabled,
            MinWidth = 200,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 4, 0, 4),
        };
        box.ValueChanged += async (_, args) =>
        {
            if (_building || double.IsNaN(args.NewValue)) return;
            await changed((int)Math.Clamp(Math.Round(args.NewValue), min, max));
        };
        _panel.Children.Add(box);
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
        if (selected) _ = FillBackupsAsync();
    }

    public void UpdateNative()
    {
    }

    public void Close()
    {
    }
}
