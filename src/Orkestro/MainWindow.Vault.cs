using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Orkestro.Core.Model;
using Orkestro.Core.Vault;
using Orkestro.Services;
using Orkestro.Views;

namespace Orkestro;

/// <summary>The connections file: saving, reading it again after another program wrote it, the master password.</summary>
public sealed partial class MainWindow
{
    /// <summary>Write the file. On any failure the file is read again, so the tree shows what is really saved.</summary>
    public async Task<bool> SaveAsync()
    {
        try
        {
            await _store.SaveAsync();
            return true;
        }
        catch (VaultReadOnlyException)
        {
            await ReloadFromDiskAsync();
            ShowStatus(L.T("ReadOnly_CantSave"), InfoBarSeverity.Warning);
            return false;
        }
        catch (VaultChangedOnDiskException)
        {
            await ReloadFromDiskAsync();
            await Dialogs.MessageAsync(L.T("Vault_ChangedTitle"), L.T("Vault_ChangedText"));
            return false;
        }
        catch (VaultException e)
        {
            // Refused before anything was written (a password that would not open): the file on the disk is as it was.
            Log.Error("save refused", e);
            await ReloadFromDiskAsync();
            await Dialogs.MessageAsync(L.T("App_SaveFailedTitle"), L.T(e.Key));
            return false;
        }
        catch (Exception e)
        {
            Log.Error("save", e);
            await ReloadFromDiskAsync();
            await Dialogs.MessageAsync(L.T("App_SaveFailedTitle"), L.F("App_SaveFailedText", e.Message));
            return false;
        }
    }

    /// <summary>False (with a note) when the file may not be written.</summary>
    public bool EnsureWritable()
    {
        if (!_store.ReadOnly) return true;
        ShowStatus(L.T("ReadOnly_CantEdit"), InfoBarSeverity.Warning);
        return false;
    }

    public bool IsReadOnly => _store.ReadOnly;

    public Node? FindNode(string? id) => id is null || !_store.IsOpen || _store.Status == VaultStatus.Locked ? null : _store.File.Find(id);

    public IReadOnlyList<Node> Nodes => _store.Status == VaultStatus.Unlocked ? _store.File.Nodes : [];

    public string? DecryptPassword(Node node)
    {
        if (node.Password is not { } s) return null;
        try
        {
            return _store.Decrypt(s);
        }
        catch (Exception e)
        {
            Log.Error("decrypt", e);
            return null;
        }
    }

    public async Task ReloadFromDiskAsync()
    {
        try
        {
            var status = await _store.ReloadAsync();
            ApplySettingsToUi();
            if (status == VaultStatus.Locked && !_locked)
            {
                LockNow();
                return;
            }
            RebuildTree();
            RefreshSettingsTab();
        }
        catch (Exception e)
        {
            Log.Error("reload", e);
        }
    }

    private async Task ReloadIfChangedAsync()
    {
        if (!_store.IsOpen) return;
        if (await _store.ChangedOnDiskAsync()) await ReloadFromDiskAsync();
    }

    /// <summary>Notice when another program (an older Orkestro, a sync tool) writes the file.</summary>
    private void StartWatching()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DocumentsFolder);
            _watcher = new FileSystemWatcher(AppPaths.DocumentsFolder, Path.GetFileName(AppPaths.VaultFile))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                EnableRaisingEvents = true,
            };
            FileSystemEventHandler changed = (_, _) => DispatcherQueue.TryEnqueue(() =>
            {
                _reloadTimer.Stop();
                _reloadTimer.Start();
            });
            _watcher.Changed += changed;
            _watcher.Created += changed;
            _watcher.Renamed += (_, _) => DispatcherQueue.TryEnqueue(() =>
            {
                _reloadTimer.Stop();
                _reloadTimer.Start();
            });
        }
        catch (Exception e)
        {
            Log.Error("watch", e);
        }
    }

    // ---- master password ----

    private void ShowLock()
    {
        _locked = true;
        _rootItems.Clear();
        _results.Clear();
        LockOverlay.Visibility = Visibility.Visible;
        LockError.Visibility = Visibility.Collapsed;
        // Why the password is asked although this computer remembers it: its copy is gone or doesn't fit.
        LockNote.Visibility = _store.Remembered is RememberedKeyState.Missing or RememberedKeyState.DidNotFit
            ? Visibility.Visible : Visibility.Collapsed;
        LockRemember.IsChecked = !_store.RememberTurnedOff;
        UpdateNativeViews();
        UpdateEmptyState();
        LockPassword.Focus(FocusState.Programmatic);
    }

    /// <summary>☰ → Lock: file transfers and edits that would be lost are asked about first (1.16).</summary>
    private async Task UserLocksAsync()
    {
        if (UnfinishedFiles() is { } unfinished && !await Dialogs.ConfirmAsync(L.T("Menu_Lock"), unfinished, L.T("Menu_Lock"))) return;
        LockNow();
    }

    /// <summary>Lock: every session closes, the tree empties until the master password is entered again.</summary>
    public void LockNow()
    {
        CloseSheets();
        CloseAllTabs();
        _store.Lock();
        ShowLock();
    }

    private async void UnlockButton_Click(object sender, RoutedEventArgs e) => await UnlockAsync();

    private async void LockPassword_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter)
        {
            e.Handled = true;
            await UnlockAsync();
        }
    }

    private async Task UnlockAsync()
    {
        var password = LockPassword.Password;
        if (password.Length == 0) return;
        UnlockButton.IsEnabled = false;
        LockError.Visibility = Visibility.Collapsed;
        try
        {
            var remember = LockRemember.IsChecked == true;
            await _store.UnlockAsync(password, remember);
            Log.Info($"master password: unlocked, remembered {remember}");
            await AfterUnlockAsync();
        }
        catch (WrongPasswordException)
        {
            LockError.Text = L.T("Lock_Wrong");
            LockError.Visibility = Visibility.Visible;
            LockPassword.SelectAll();
        }
        catch (Exception ex)
        {
            Log.Error("unlock", ex);
            LockError.Text = ex.Message;
            LockError.Visibility = Visibility.Visible;
        }
        finally
        {
            UnlockButton.IsEnabled = true;
        }
    }

    /// <summary>
    /// A file without a password (a new installation, or one from before 0.42) or with the old shared one (0.42-0.46)
    /// gets a default password of its own, without a question (owner, 0.47); then, at every start, its password file
    /// next to the backups is checked (automatic backups may be off). Not while Orkestro Classic has the file open:
    /// then at the next start.
    /// </summary>
    private async Task EnsurePasswordAsync()
    {
        if (!_store.IsOpen || _store.Status != VaultStatus.Unlocked || _store.ReadOnly) return;
        try
        {
            if (await _store.EnsurePasswordAsync()) Log.Info("password: a default password of its own locks the file and the backups now");
            await _store.EnsurePasswordFileAsync();
        }
        catch (Exception e)
        {
            Log.Error("default password", e);
        }
    }

    /// <summary>
    /// The backup folder again, and the backups made in the default folder while the chosen one couldn't be reached
    /// come back to it with their password files (owner, 0.47, as in Orkestro X).
    /// </summary>
    public async Task GatherBackupsAsync()
    {
        await RefreshBackupFolderAsync();
        if (AppPaths.SamePath(_store.Paths.BackupDir, AppPaths.DefaultBackupFolder)) return;
        try
        {
            await _store.ScrubBackupsAsync(); // the chosen folder's too: it was not known yet when the file was opened
            var moved = await _store.GatherBackupsAsync(AppPaths.DefaultBackupFolder);
            if (moved > 0) Log.Info($"backups: {moved} came back from the default folder");
        }
        catch (Exception e)
        {
            Log.Error("gather backups", e);
        }
    }

    /// <summary>
    /// After a password change: the connections whose password didn't open (and still doesn't) are named, so that it is
    /// typed again. Such a password is left as it is, and stops no change (as in Orkestro X 0.62).
    /// </summary>
    public async Task TellUnreadablePasswordsAsync()
    {
        var ids = _store.UnreadablePasswordIds;
        if (ids.Count == 0) return;
        Log.Info($"password: {ids.Count} password(s) don't open");
        var names = ids.Select(id => FindNode(id)?.Name).OfType<string>().Take(15).ToList();
        if (ids.Count > names.Count) names.Add("…");
        await Dialogs.MessageAsync(L.T("Settings_Security"), L.F("Vault_UnreadablePasswords", string.Join("\n", names)));
    }

    /// <summary>
    /// The backup folder again: the chosen one may be reachable again, or not any more (then the default one). Before
    /// backups are made or listed. True when another folder is used now.
    /// </summary>
    public async Task<bool> RefreshBackupFolderAsync()
    {
        var before = _store.Paths.BackupDir;
        var dir = await AppPaths.BackupFolderAsync();
        // Changed in the settings meanwhile: that choice is the newer one.
        if (_store.Paths.BackupDir != before || AppPaths.SamePath(dir, before)) return false;
        Log.Info($"backups: folder {(AppPaths.SamePath(dir, AppPaths.DefaultBackupFolder) ? "the default one" : "the chosen one")}");
        _store.UseBackupDir(dir);
        return true;
    }

    /// <summary>
    /// Restore a backup (from the settings): the tree shows the restored file. A backup with a password the program
    /// doesn't know asks for it (owner, 0.47).
    /// </summary>
    public Task<bool> RestoreBackupAsync(string name) => RestoreAsync(pw => _store.RestoreBackupAsync(name, pw));

    /// <summary>A backup from anywhere (Settings → Backups → Restore from file…, owner 1.3).</summary>
    public Task<bool> RestoreBackupFileAsync(string path) => RestoreAsync(pw => _store.RestoreBackupFileAsync(path, pw));

    private async Task<bool> RestoreAsync(Func<string?, Task<VaultStatus>> restore)
    {
        if (!EnsureWritable()) return false;
        try
        {
            VaultStatus status;
            try
            {
                status = await restore(null);
            }
            catch (VaultException e) when (e.Key == "Backup_NeedsPassword")
            {
                VaultStatus? restored = null;
                var ok = await Dialogs.PasswordAsync(L.T("Backup_RestoreTitle"), L.T("Backup_NeedsPasswordNote"), L.T("Backup_Restore"), async pw =>
                {
                    try
                    {
                        restored = await restore(pw);
                        return null;
                    }
                    catch (VaultException w)
                    {
                        return w.Key == "Backup_WrongPassword" ? L.T("Lock_Wrong") : L.T(w.Key);
                    }
                    catch (Exception w)
                    {
                        Log.Error("restore", w);
                        return w.Message;
                    }
                });
                if (!ok || restored is not { } r) return false;
                status = r;
            }
            ApplySettingsToUi();
            if (status == VaultStatus.Locked)
            {
                LockNow();
            }
            else
            {
                RebuildTree();
            }
            ShowStatus(L.T("Backup_Restored"), InfoBarSeverity.Success);
            return true;
        }
        catch (VaultException e)
        {
            await Dialogs.MessageAsync(L.T("Backup_RestoreFailed"), L.T(e.Key));
        }
        catch (VaultFormatException e)
        {
            // A file that is not a connections file (or a damaged one), chosen by hand.
            await Dialogs.MessageAsync(L.T("Backup_RestoreFailed"), e.Args.Length > 0 ? L.F(e.Key, e.Args) : L.T(e.Key));
        }
        catch (Exception e)
        {
            Log.Error("restore", e);
            await Dialogs.MessageAsync(L.T("Backup_RestoreFailed"), e.Message);
        }
        return false;
    }

    // ---- the connections file can't be opened: a backup in its place (1.16) ----

    private async void ErrorRestoreButton_Click(object sender, RoutedEventArgs e)
    {
        ErrorRestoreButton.IsEnabled = false;
        try
        {
            await RecoverAsync();
        }
        catch (VaultException ex)
        {
            await Dialogs.MessageAsync(L.T("Backup_RestoreFailed"), L.T(ex.Key));
        }
        catch (VaultFormatException ex)
        {
            await Dialogs.MessageAsync(L.T("Backup_RestoreFailed"), L.F(ex.Key, ex.Args));
        }
        catch (Exception ex)
        {
            Log.Error("recover", ex);
            await Dialogs.MessageAsync(L.T("Backup_RestoreFailed"), ex.Message);
        }
        finally
        {
            ErrorRestoreButton.IsEnabled = true;
        }
    }

    /// <summary>
    /// A backup is chosen (the newest one is chosen already), or a file from elsewhere; it takes the file's place, the
    /// file that doesn't open is kept next to it, and the program starts with the backup as it would have with the file.
    /// </summary>
    private async Task RecoverAsync()
    {
        await RefreshBackupFolderAsync();
        var backups = (await _store.ListBackupsAsync()).Where(b => b.Access is BackupAccess.Key or BackupAccess.Master).ToList();
        if (await RecoverDialog.ChooseAsync(backups) is not { } choice) return;
        var path = choice.FromFile ? await PickBackupFileAsync() : Path.Combine(_store.Paths.BackupDir, choice.Name);
        if (path is null) return;
        var kept = await _store.PutBackupInPlaceAsync(path);
        Log.Info($"recover: a backup in place of the file that does not open ({(choice.FromFile ? "from elsewhere" : "from the list")})");
        await Dialogs.MessageAsync(L.T("Backup_Restored"), kept is null ? "" : L.F("Recover_Kept", kept));
        // The texts on the screen are made already: another language needs a new start.
        if (VaultFile.TryReadLanguage(AppPaths.VaultFile) is { } language && language != Orkestro.Core.Localization.Strings.Language)
        {
            App.Restart();
            return;
        }
        ErrorOverlay.Visibility = Visibility.Collapsed;
        SetSidebarEnabled(true);
        await OpenVaultAsync();
    }

    /// <summary>A connections file or backup from anywhere (null: cancelled).</summary>
    public async Task<string?> PickBackupFileAsync()
    {
        var picker = new Windows.Storage.Pickers.FileOpenPicker { SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.ComputerFolder };
        picker.FileTypeFilter.Add(".orkestro");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, Hwnd);
        return (await picker.PickSingleFileAsync())?.Path;
    }

    // ---- remembered server keys ----

    public List<System.Text.Json.Nodes.JsonObject> GetTrust() => _store.GetTrust();

    public async Task SaveTrustAsync(IReadOnlyList<System.Text.Json.Nodes.JsonObject> entries)
    {
        if (_store.ReadOnly) return;
        try
        {
            await _store.SaveTrustAsync(entries);
        }
        catch (VaultChangedOnDiskException)
        {
            await ReloadFromDiskAsync();
        }
        catch (Exception e)
        {
            Log.Error("save trust", e);
        }
    }
}
