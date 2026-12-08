using System.Net.Http;
using System.Text.Json.Nodes;
using Orkestro.Core.Rdm;
using Orkestro.Core.Share;
using Orkestro.Core.Updates;
using Orkestro.Core.Vault;
using Orkestro.Services;
using Orkestro.Views;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace Orkestro;

/// <summary>Remote Desktop Manager files and the update check (☰ menu).</summary>
public sealed partial class MainWindow
{
    // ---- Remote Desktop Manager (.rdm) ----

    /// <summary>
    /// Classic menus → Import…: one file picker for both kinds, as in Orkestro Classic — a file of
    /// another Orkestro (.orkestro-share) or of Remote Desktop Manager (.rdm, .xml).
    /// </summary>
    private async Task ImportAnyAsync(string? folderId)
    {
        if (_store.Status != VaultStatus.Unlocked || !EnsureWritable()) return;
        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeFilter.Add(ShareFile.Extension);
        picker.FileTypeFilter.Add(RdmFile.Extension);
        picker.FileTypeFilter.Add(".xml");
        InitializeWithWindow.Initialize(picker, Hwnd);
        var file = await picker.PickSingleFileAsync();
        if (file is null) return;
        string text;
        try
        {
            text = await File.ReadAllTextAsync(file.Path);
        }
        catch (Exception e)
        {
            await Dialogs.MessageAsync(L.T("Share_ImportFailed"), e.Message);
            return;
        }
        if (ShareFile.IsShareFile(text)) await ImportShareAsync(folderId, file.Path);
        else await ImportRdmAsync(folderId, file.Path);
    }

    private async Task ImportRdmAsync(string? folderId = null, string? path = null)
    {
        if (_store.Status != VaultStatus.Unlocked || !EnsureWritable()) return;
        if (path is null)
        {
            var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
            picker.FileTypeFilter.Add(RdmFile.Extension);
            picker.FileTypeFilter.Add(".xml");
            InitializeWithWindow.Initialize(picker, Hwnd);
            var file = await picker.PickSingleFileAsync();
            if (file is null) return;
            path = file.Path;
        }
        try
        {
            var text = await File.ReadAllTextAsync(path);
            if (RdmFile.IsProtected(text))
            {
                await Dialogs.MessageAsync(L.T("Share_ImportFailed"), L.T("Rdm_Protected"));
                return;
            }
            var parsed = RdmFile.Parse(text);
            var result = ShareImport.Merge(_store.File, parsed.Entries, _store.Encrypt, folderId ?? TargetFolderId());
            if (!await SaveAsync()) return;
            RebuildTree();
            var lines = new List<string> { L.F("Share_Counts", result.Folders, result.Rdp, result.Ssh, result.Ftp) };
            if (result.Updated > 0) lines.Add(L.P("Share_Updated", result.Updated));
            if (result.PasswordsImported > 0) lines.Add(L.P("Share_PasswordsImported", result.PasswordsImported));
            if (parsed.PasswordsFailed > 0) lines.Add(L.P("Rdm_PasswordsFailed", parsed.PasswordsFailed));
            if (parsed.Skipped.Count > 0) lines.Add(L.P("Rdm_Skipped", parsed.Skipped.Count));
            await Dialogs.MessageAsync(L.T("Share_ImportDone"), string.Join("\n", lines));
        }
        catch (Exception e)
        {
            Log.Error("import rdm", e);
            await Dialogs.MessageAsync(L.T("Share_ImportFailed"), e.Message);
        }
    }

    private async Task ExportRdmAsync(string? folderId = null)
    {
        if (_store.Status != VaultStatus.Unlocked) return;
        var nodes = _store.File.Nodes;
        HashSet<string>? folders = null;
        var suggested = "Orkestro";
        if (folderId is not null && FindNode(folderId) is { } folder)
        {
            folders = Orkestro.Core.Model.Tree.DescendantIds(nodes, folderId).Where(id => nodes.First(n => n.Id == id).IsFolder).ToHashSet();
            folders.Add(folderId);
            suggested = folder.Name;
        }
        var picker = new FileSavePicker { SuggestedFileName = suggested, SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeChoices.Add(L.T("Rdm_FileType"), new[] { RdmFile.Extension });
        InitializeWithWindow.Initialize(picker, Hwnd);
        var file = await picker.PickSaveFileAsync();
        if (file is null) return;
        try
        {
            var entries = ShareTree.ToEntries(nodes, folders, _store.Decrypt);
            await File.WriteAllTextAsync(file.Path, RdmFile.Export(entries), new System.Text.UTF8Encoding(false));
            var written = entries.Count(e => e.Password is not null && e.Kind is "rdp" or "ssh");
            await Dialogs.MessageAsync(L.T("Share_ExportDone"), L.P("Rdm_Saved", written));
        }
        catch (Exception e)
        {
            Log.Error("export rdm", e);
            await Dialogs.MessageAsync(L.T("Share_ExportFailed"), e.Message);
        }
    }

    // ---- updates ----

    private static readonly HttpClient Http = CreateHttp();
    private bool _updateOffered;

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
        ReleaseInfo? newest;
        try
        {
            var json = await Http.GetStringAsync($"https://api.github.com/repos/{AppPaths.Repository}/releases?per_page=20");
            newest = Releases.Newest(JsonNode.Parse(json) as JsonArray ?? new JsonArray());
        }
        catch (Exception e)
        {
            Log.Info($"update check: {e.Message}");
            if (manual) await Dialogs.MessageAsync(L.T("Updates_Title"), L.F("Updates_Failed", e.Message));
            return;
        }
        var current = AppPaths.Version;
        if (newest is null || Releases.Compare(newest.Version, current) <= 0)
        {
            if (manual) await Dialogs.MessageAsync(L.T("Updates_Title"), L.F("Updates_Latest", current));
            return;
        }
        if (!manual && _updateOffered) return;
        _updateOffered = true;
        if (await Dialogs.ConfirmAsync(L.T("Updates_Title"), L.F("Updates_Newer", newest.Version, current), L.T("Updates_Download")))
            OpenLink(newest.Download ?? newest.Url);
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
