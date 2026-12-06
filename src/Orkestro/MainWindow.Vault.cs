using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Orkestro.Core.Model;
using Orkestro.Core.Vault;
using Orkestro.Services;
using Orkestro.Views;

namespace Orkestro;

/// <summary>The connections file: saving, reading it again after Orkestro Classic wrote it, the master password.</summary>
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

    /// <summary>False (with a note) while Orkestro Classic has the file open.</summary>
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

    /// <summary>Notice when Orkestro Classic writes the file.</summary>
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

    /// <summary>While Orkestro Classic is open, this app only reads the file.</summary>
    private async Task CheckClassicAsync()
    {
        bool open;
        try
        {
            open = await Task.Run(ClassicWatch.IsClassicRunning);
        }
        catch (Exception)
        {
            return;
        }
        if (open == _classicOpen) return;
        _classicOpen = open;
        _store.ReadOnly = open;
        UpdateReadOnlyBar();
        Log.Info(open ? "Orkestro Classic opened: read only" : "Orkestro Classic closed: writable");
        if (!open)
        {
            if (!_store.IsOpen)
            {
                ErrorOverlay.Visibility = Visibility.Collapsed;
                SetSidebarEnabled(true);
                _started = false;
                await StartAsync();
                return;
            }
            await ReloadIfChangedAsync();
        }
        RefreshSettingsTab();
    }

    private void UpdateReadOnlyBar()
    {
        ReadOnlyBar.IsOpen = _classicOpen;
        ConnectionTree.CanDragItems = !_classicOpen;
        ConnectionTree.CanReorderItems = !_classicOpen;
    }

    // ---- master password ----

    private void ShowLock()
    {
        _locked = true;
        _rootItems.Clear();
        _results.Clear();
        LockOverlay.Visibility = Visibility.Visible;
        LockError.Visibility = Visibility.Collapsed;
        UpdateNativeViews();
        UpdateEmptyState();
        LockPassword.Focus(FocusState.Programmatic);
    }

    /// <summary>Lock: every session closes, the tree empties until the master password is entered again.</summary>
    public void LockNow()
    {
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
            await _store.UnlockAsync(password);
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
