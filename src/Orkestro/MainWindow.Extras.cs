using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Net.Http;
using System.Text.Json.Nodes;
using Orkestro.Core.Rdm;
using Orkestro.Core.Share;
using Orkestro.Core.Updates;
using Orkestro.Core.Vault;
using Orkestro.Core.Vpn;
using Orkestro.Services;
using Orkestro.Views;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace Orkestro;

/// <summary>Import and export (Orkestro, Remote Desktop Manager and RDCMan files) and the update check (☰ menu).</summary>
public sealed partial class MainWindow
{
    // ---- import and export: Orkestro (.orkestro-share), Remote Desktop Manager (.rdm), RDCMan (.rdg) ----

    /// <summary>
    /// A file of another Orkestro, of Remote Desktop Manager or of RDCMan (Import…: one picker for
    /// every kind, as in Orkestro Classic), then the import window: where to put it
    /// (by default the folder of the menu it came from; from the ☰ menu the top of the list, owner 1.2) and which
    /// of its folders.
    /// </summary>
    private async Task ImportAnyAsync(string? folderId)
    {
        if (_store.Status != VaultStatus.Unlocked || !EnsureWritable()) return;
        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeFilter.Add(ShareFile.Extension);
        picker.FileTypeFilter.Add(RdmFile.Extension);
        picker.FileTypeFilter.Add(".xml");
        picker.FileTypeFilter.Add(RdcManFile.Extension);
        InitializeWithWindow.Initialize(picker, Hwnd);
        var file = await picker.PickSingleFileAsync();
        if (file is null) return;
        var path = file.Path;
        var fileName = Path.GetFileName(path);
        try
        {
            var text = await File.ReadAllTextAsync(path);
            List<ShareEntry>? entries = null;
            var passwordsFailed = 0;
            var skipped = 0;
            string title;
            if (ShareFile.IsShareFile(text))
            {
                title = L.T("Transfer_ImportShareTitle");
                var ok = await Dialogs.PasswordAsync(L.T("Share_UnlockTitle"), L.F("Share_UnlockNote", fileName), L.T("Share_Unlock"), async pw =>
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
            }
            else if (RdcManFile.IsRdcMan(text))
            {
                title = L.T("Transfer_ImportRdcManTitle");
                var parsed = RdcManFile.Parse(text, RdcManSettings(), RdcManFile.Unprotect);
                entries = parsed.Entries;
                passwordsFailed = parsed.PasswordsFailed;
            }
            else
            {
                title = L.T("Transfer_ImportRdmTitle");
                if (RdmFile.IsProtected(text))
                {
                    await Dialogs.MessageAsync(L.T("Share_ImportFailed"), L.T("Rdm_Protected"));
                    return;
                }
                var parsed = RdmFile.Parse(text);
                entries = parsed.Entries;
                passwordsFailed = parsed.PasswordsFailed;
                skipped = parsed.Skipped.Count;
            }

            var info = L.F("Transfer_FileInfo", fileName, entries.Count(e => e.Kind == "rdp"), entries.Count(e => e.Kind == "ssh"), entries.Count(e => e.Kind == "ftp"));
            List<ShareEntry> all = entries;
            // The VPNs of this computer: a new folder or connection gets the file's VPN only if it is one of them (0.64).
            var vpns = await Task.Run(WindowsVpn.List);
            string? LocalVpn(string name) => vpns.FirstOrDefault(v => string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase))?.Name;
            var choice = await TransferDialogs.ImportAsync(title, info, _store.File.Nodes, Settings.Sort, entries, folderId,
                (target, folders) => ShareImport.Preview(_store.File, folders is null ? all : ShareSelect.Folders(all, folders), LocalVpn, target));
            if (choice is null) return;
            var picked = choice.Folders is null ? entries : ShareSelect.Folders(entries, choice.Folders);
            Log.Info($"import: {entries.Count} entries, {picked.Count} chosen, {(choice.TargetId is null ? "at the top" : "into a folder")}");
            var missing = new List<string>();
            var result = ShareImport.Merge(_store.File, picked, _store.Encrypt, LocalVpn, choice.TargetId, missingVpns: missing);
            if (missing.Count > 0) Log.Info($"import: {missing.Count} VPN(s) of the file not on this computer, not set");
            if (!await SaveAsync()) return;
            RebuildTree();
            var lines = new List<string> { L.F("Share_Counts", result.Folders, result.Rdp, result.Ssh, result.Ftp) };
            if (result.Updated > 0) lines.Add(L.P("Share_Updated", result.Updated));
            if (result.PasswordsImported > 0) lines.Add(L.P("Share_PasswordsImported", result.PasswordsImported));
            if (passwordsFailed > 0) lines.Add(L.P("Rdm_PasswordsFailed", passwordsFailed));
            if (skipped > 0) lines.Add(L.P("Rdm_Skipped", skipped));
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

    /// <summary>RDCMan's own settings (its sign-in profiles), if it is installed for this user.</summary>
    private static string? RdcManSettings()
    {
        try
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Remote Desktop Connection Manager", "RDCMan.settings");
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (Exception e)
        {
            Log.Error("rdcman settings", e);
            return null;
        }
    }

    private Task ExportShareAsync(string? folderId) => ExportFileAsync(true, folderId);

    private Task ExportRdmAsync(string? folderId = null) => ExportFileAsync(false, folderId);

    /// <summary>
    /// The export window (the whole tree or the checked folders; from a folder's menu that folder,
    /// said in words), then the file: another Orkestro's (encrypted with its own password) or
    /// Remote Desktop Manager's.
    /// </summary>
    private async Task ExportFileAsync(bool share, string? folderId)
    {
        if (_store.Status != VaultStatus.Unlocked) return;
        // The passwords leave the program: the master password is asked when this computer doesn't remember it (as in Orkestro X).
        if (_store.HasMasterPassword && !_store.IsRemembered
            && !await Dialogs.PasswordAsync(L.T("Lock_Title"), L.T("Share_MasterNote"), L.T("Common_Next"),
                async pw => await _store.CheckPasswordAsync(pw) ? null : L.T("Lock_Wrong")))
        {
            return;
        }
        var nodes = _store.File.Nodes;
        var choice = await TransferDialogs.ExportAsync(share, nodes, Settings.Sort, folderId);
        if (choice is null) return;
        var suggested = folderId is not null && FindNode(folderId) is { } folder && choice.Folders?.Contains(folderId) == true ? folder.Name : "Orkestro";
        var picker = new FileSavePicker { SuggestedFileName = suggested, SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        if (share) picker.FileTypeChoices.Add(L.T("Share_FileType"), [ShareFile.Extension]);
        else picker.FileTypeChoices.Add(L.T("Rdm_FileType"), [RdmFile.Extension]);
        InitializeWithWindow.Initialize(picker, Hwnd);
        var file = await picker.PickSaveFileAsync();
        if (file is null) return;
        try
        {
            var entries = ShareTree.ToEntries(nodes, choice.Folders, _store.Decrypt);
            Log.Info($"export {(share ? "share" : "rdm")}: {entries.Count} entries, {(choice.Folders is null ? "the whole tree" : $"{choice.Folders.Count} folders")}");
            if (share)
            {
                var text = await ShareFile.EncodeAsync(entries, choice.Password!);
                await File.WriteAllTextAsync(file.Path, text, new System.Text.UTF8Encoding(false));
                await Dialogs.MessageAsync(L.T("Share_ExportDone"), L.P("Share_Saved", entries.Count(e => e.Password is not null)));
            }
            else
            {
                await File.WriteAllTextAsync(file.Path, RdmFile.Export(entries), new System.Text.UTF8Encoding(false));
                var written = entries.Count(e => e.Password is not null && e.Kind is "rdp" or "ssh");
                await Dialogs.MessageAsync(L.T("Share_ExportDone"), L.P("Rdm_Saved", written));
            }
        }
        catch (Exception e)
        {
            Log.Error("export", e);
            await Dialogs.MessageAsync(L.T("Share_ExportFailed"), e.Message);
        }
    }

    // ---- updates ----

    private static readonly HttpClient Http = CreateHttp();

    /// <summary>The version already spoken of since the start.</summary>
    private string? _updateOffered;

    /// <summary>The last answer about new versions.</summary>
    private DateTime _updatesLooked;

    private static HttpClient CreateHttp()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd($"Orkestro/{AppPaths.Version}");
        h.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return h;
    }

    /// <summary>
    /// A newer version in this repository's releases? At start it speaks only when there is one
    /// (once); from the menu it always answers.
    /// </summary>
    public async Task CheckUpdatesAsync(bool manual)
    {
        var (newest, error) = await FindNewerAsync();
        if (error is not null)
        {
            if (manual) await Dialogs.MessageAsync(L.T("Updates_Title"), L.F("Updates_Failed", error));
            return;
        }
        if (newest is null)
        {
            if (manual) await Dialogs.MessageAsync(L.T("Updates_Title"), L.F("Updates_Latest", AppPaths.DisplayVersion));
            return;
        }
        if (!manual && newest.Version == _updateOffered) return;
        await OfferUpdateAsync(newest);
    }

    /// <summary>The newest version of those offered here when it is newer than this one, or why it isn't known.</summary>
    private async Task<(ReleaseInfo? Newer, string? Error)> FindNewerAsync()
    {
        ReleaseInfo? newest;
        try
        {
            var json = await Http.GetStringAsync($"https://api.github.com/repos/{AppPaths.Repository}/releases?per_page=20");
            newest = Releases.Newest(JsonNode.Parse(json) as JsonArray ?? new JsonArray(), GetsBetas);
        }
        catch (Exception e)
        {
            Log.Info($"update check: {e.Message}");
            return (null, e.Message);
        }
        _updatesLooked = DateTime.UtcNow;
        var current = AppPaths.Version;
        if (newest is null || Releases.Compare(newest.Version, current) <= 0) return (null, null);
        Log.Info($"update check: {newest.Version}{(newest.Beta ? " (beta)" : "")} is newer than {current}, SHA-256 {(newest.Sha256 is null ? "not given" : "given")}");
        return (newest, null);
    }

    /// <summary>
    /// The look of a program that stays open (1.17), once a day (without a network an hour later again). Never a
    /// question by itself: it could come up while something is typed into a session, and Enter would answer it. A
    /// notice under the connections waits instead; its button asks the usual question.
    /// </summary>
    private async Task LookForUpdateAsync()
    {
        if ((DateTime.UtcNow - _updatesLooked).Duration() < TimeSpan.FromDays(1)) return;
        var (newest, _) = await FindNewerAsync();
        if (newest is null || newest.Version == _updateOffered || _closed) return;
        _updateOffered = newest.Version;
        var button = new Button { Content = L.T("Updates_Install") };
        button.Click += async (_, _) =>
        {
            UpdateBar.IsOpen = false;
            await OfferUpdateAsync(newest);
        };
        UpdateBar.Message = L.F("Updates_Newer", Releases.Display(newest.Version), AppPaths.DisplayVersion);
        UpdateBar.ActionButton = button;
        UpdateBar.Visibility = Visibility.Visible;
        UpdateBar.IsOpen = true;
    }

    /// <summary>Closed, it takes no place (its margin would stay under the connections).</summary>
    private void UpdateBar_Closed(InfoBar sender, InfoBarClosedEventArgs args) => sender.Visibility = Visibility.Collapsed;

    private async Task OfferUpdateAsync(ReleaseInfo newest)
    {
        _updateOffered = newest.Version;
        UpdateBar.IsOpen = false;
        var offer = L.F("Updates_Newer", Releases.Display(newest.Version), AppPaths.DisplayVersion)
            + (newest.Beta ? "\n\n" + L.T("Updates_IsBeta") : "");
        if (newest.Download is null)
        {
            // No installer in the release: its page.
            if (await Dialogs.ConfirmAsync(L.T("Updates_Title"), offer, L.T("Updates_OpenPage")))
                OpenLink(newest.Url);
            return;
        }
        if (await Dialogs.ConfirmAsync(L.T("Updates_Title"), offer + "\n\n" + L.T("Updates_WillClose"),
                L.T("Updates_Install"), yesIsDefault: true))
            await InstallUpdateAsync(newest);
    }

    /// <summary>
    /// Settings → Updates → Get beta versions; never touched: on when this build is a beta itself (owner, 0.58).
    /// </summary>
    internal bool GetsBetas => Settings.GetBetas ?? Releases.IsBeta(AppPaths.Version);

    /// <summary>For the installer: no time limit of its own (a slow line), only the user's Cancel.</summary>
    private static readonly HttpClient DownloadHttp = CreateDownloadHttp();

    private static HttpClient CreateDownloadHttp()
    {
        var h = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        h.DefaultRequestHeaders.UserAgent.ParseAdd($"Orkestro/{AppPaths.Version}");
        return h;
    }

    /// <summary>
    /// "Update" (owner, 0.54): the installer is downloaded by the app (with its progress and Cancel), checked to be
    /// complete, started, and the app closes. Run from the browser's download bar it sometimes did not start at the
    /// first click. Anything that goes wrong offers the release's page instead.
    /// </summary>
    private async Task InstallUpdateAsync(ReleaseInfo release)
    {
        var cancel = new CancellationTokenSource();
        var done = false;
        var bar = new ProgressBar { Minimum = 0, Maximum = 100, IsIndeterminate = true, Margin = new Thickness(0, 12, 0, 4) };
        var amount = new TextBlock { Style = FormLook.Styled("OrkSecondaryText") };
        var panel = new StackPanel { MinWidth = 340 };
        panel.Children.Add(new TextBlock { Text = L.F("Updates_Downloading", Releases.Display(release.Version)), TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(bar);
        panel.Children.Add(amount);
        var dialog = new ContentDialog { Title = L.T("Updates_Title"), Content = panel, CloseButtonText = L.T("Common_Cancel") };
        dialog.Closing += (_, _) =>
        {
            if (!done) cancel.Cancel();
        };
        var shown = Dialogs.ShowAsync(dialog);
        long logged = 0;
        var progress = new Progress<(long Done, long Total)>(p =>
        {
            const double mb = 1024 * 1024;
            if (Environment.TickCount64 - logged >= 5000)
            {
                logged = Environment.TickCount64;
                Log.Info($"update: {p.Done / mb:0.0} of {p.Total / mb:0.0} MB");
            }
            if (p.Total > 0)
            {
                bar.IsIndeterminate = false;
                bar.Value = 100.0 * p.Done / p.Total;
                amount.Text = L.F("Updates_Progress", p.Done / mb, p.Total / mb);
            }
            else amount.Text = L.F("Updates_ProgressNoTotal", p.Done / mb);
        });
        string? path = null;
        Exception? error = null;
        Log.Info($"update: downloading {release.Version}");
        try
        {
            // On a thread of its own (1.2): only the progress comes to the window.
            path = await Task.Run(() => UpdateDownload.DownloadAsync(DownloadHttp, AppPaths.Repository, release,
                AppPaths.TempUpdate, progress, cancel.Token));
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            Log.Info("update: download cancelled");
        }
        catch (Exception e)
        {
            error = e;
        }
        done = true;
        dialog.Hide();
        await shown;
        if (path is not null)
        {
            // Open connections are asked about first, as when the window is closed.
            if (!await ConfirmCloseAsync()) return;
            try
            {
                // Without the installer's pages (0.63, as Orkestro X): only its progress, in the app's language,
                // into the folder Orkestro is in; the installer starts Orkestro again when it is done.
                var log = Path.Combine(Path.GetDirectoryName(path)!, "install.log");
                var start = new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = false };
                foreach (var arg in new[] { "/SILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/CLOSEAPPLICATIONS", "/restart=1",
                             string.Concat("/LANG=", Orkestro.Core.Localization.Strings.Language == "ru" ? "ru" : "en"), string.Concat("/LOG=", log) })
                    start.ArgumentList.Add(arg);
                Log.Info($"update: downloaded, installing without its pages (log {log}), closing");
                System.Diagnostics.Process.Start(start);
                _closeAgreed = true;
                Close();
                return;
            }
            catch (Exception e)
            {
                error = e;
            }
        }
        if (error is null) return;
        Log.Error("update", error);
        if (await Dialogs.ConfirmAsync(L.T("Updates_Title"), L.F("Updates_DownloadFailed", error.Message), L.T("Updates_OpenPage")))
            OpenLink(release.Url);
    }

    private static void OpenLink(string url)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception e)
        {
            Log.Error("open link", e);
        }
    }
}
