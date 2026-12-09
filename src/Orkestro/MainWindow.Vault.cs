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
        LockRemember.Visibility = _store.CanRemember ? Visibility.Visible : Visibility.Collapsed;
        LockRemember.IsChecked = !_store.RememberTurnedOff;
        UpdateNativeViews();
        UpdateEmptyState();
        LockPassword.Focus(FocusState.Programmatic);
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
            bool? remember = _store.CanRemember ? LockRemember.IsChecked == true : null;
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
    /// The first start of this version, or a new installation: without a master password the program asks
    /// for one (owner, 0.40: a key kept only on this computer is lost with its folder, and the file and every
    /// backup with it). "Not now" opens the program without it, and it is not asked again: Settings → Security
    /// turns it on (owner, 0.41). Nor is it asked once the user turned it off there, nor while Orkestro Classic
    /// has the file open (next start). If turning it on fails, the program opens as it is and asks again at
    /// the next start.
    /// </summary>
    private async Task OfferMasterPasswordAsync()
    {
        if (_masterOffered || !_store.IsOpen || _store.Status != VaultStatus.Unlocked || _store.HasMasterPassword || _store.ReadOnly) return;
        if (File.Exists(AppPaths.MasterPasswordTurnedOffFile)) return;
        _masterOffered = true;
        Log.Info("master password: asked at start");
        var answer = await Dialogs.MasterPasswordAsync(atStart: true);
        if (answer.Password is not { } password)
        {
            if (!answer.NotNow) return;
            Log.Info("master password: not now");
            RecordMasterPasswordTurnedOff(true);
            return;
        }
        try
        {
            await _store.EnableMasterPasswordAsync(password, answer.Remember);
            Log.Info($"master password: on, remembered {answer.Remember}");
        }
        catch (Exception e)
        {
            Log.Error("master password at start", e);
            await Dialogs.MessageAsync(L.T("Settings_Security"), L.F("Settings_MasterFailed", e.Message));
        }
    }

    /// <summary>The user said no to the master password (turned it off in Settings, or "Not now" at the start), or turned it on.</summary>
    public static void RecordMasterPasswordTurnedOff(bool off)
    {
        try
        {
            if (off)
            {
                Directory.CreateDirectory(AppPaths.OwnAppData);
                File.WriteAllText(AppPaths.MasterPasswordTurnedOffFile, DateTime.UtcNow.ToString("O"));
            }
            else if (File.Exists(AppPaths.MasterPasswordTurnedOffFile))
            {
                File.Delete(AppPaths.MasterPasswordTurnedOffFile);
            }
        }
        catch (Exception e)
        {
            Log.Error("master password turned off record", e);
        }
    }

    /// <summary>Restore a backup (from the settings): the tree shows the restored file.</summary>
    public async Task<bool> RestoreBackupAsync(string name)
    {
        if (!EnsureWritable()) return false;
        try
        {
            var status = await _store.RestoreBackupAsync(name);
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
        catch (Exception e)
        {
            Log.Error("restore", e);
            await Dialogs.MessageAsync(L.T("Backup_RestoreFailed"), e.Message);
        }
        return false;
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
