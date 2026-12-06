using System.Diagnostics;
using System.Text.Json.Nodes;
using Microsoft.UI.Dispatching;
using Orkestro.Services;
using Windows.ApplicationModel.DataTransfer;
using Windows.UI.ViewManagement;

namespace Orkestro.Host;

/// <summary>The app's own part for the page: links, clipboard, file dialogs, the ☰ menu, the window.</summary>
public sealed class AppApi
{
    private readonly MainWindow _window;
    private readonly Bridge _bridge;

    /// <summary>The window of the page whose message is being handled.</summary>
    private IHostWindow Win => _bridge.Current?.Window ?? _window;

    public AppApi(MainWindow window, Bridge bridge)
    {
        _window = window;
        _bridge = bridge;
        var b = bridge;
        b.Call("app.info", _ => new { version = AppPaths.Version, name = "Orkestro", repoUrl = AppPaths.RepositoryUrl });
        b.Call("app.accent", _ => AccentColor());
        b.Call("app.openExternal", a =>
        {
            var url = Bridge.Str(a, 0);
            // Web links only (GitHub, links clicked in a terminal): never files or other programs.
            if (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                OpenShell(url);
            return null;
        });
        b.Call("app.showVault", _ =>
        {
            ShowInExplorer(AppPaths.VaultFile);
            return null;
        });
        b.Call("app.copyText", a =>
        {
            CopyText(Bridge.Str(a, 0));
            return null;
        });
        b.CallAsync("app.readClipboard", async _ =>
        {
            try
            {
                var content = Clipboard.GetContent();
                return content.Contains(StandardDataFormats.Text) ? await content.GetTextAsync() : "";
            }
            catch (Exception)
            {
                return "";
            }
        });
        b.Call("app.pickApp", _ => OpenFileDialog(Win.Hwnd, "", "Programs", new[] { "exe" }));
        b.Call("app.pickFolder", _ =>
        {
            using var d = new System.Windows.Forms.FolderBrowserDialog { UseDescriptionForTitle = true };
            return d.ShowDialog(new Owner(Win.Hwnd)) == System.Windows.Forms.DialogResult.OK ? d.SelectedPath : null;
        });
        b.Call("app.popupMenu", a =>
        {
            var o = Bridge.Obj(a, 0);
            var items = o["items"] as JsonArray ?? new JsonArray();
            // A Windows menu is a window of its own: it shows over the Remote Desktop pictures too.
            return Win32.PopupMenu(Win.Hwnd, (int)((double?)o["x"] ?? 0), (int)((double?)o["y"] ?? 0), items, o["alignRight"]?.GetValue<bool>() == true);
        });
        b.Call("app.caption", _ => new { width = Win.CaptionWidth });
        b.Call("app.window", _ => new { mica = Win.Mica, main = Win.IsMain });
        b.Send("app.ready", _ => Win.PageReady());
        b.Send("app.setTitle", a => Win.SetTitleText(Bridge.Str(a, 0)));
        b.Send("app.openSettings", a => _window.OpenSettings(Bridge.StrOrNull(a, 0)));
        b.Send("app.closeWindow", _ => Win.RequestClose());
        b.Send("app.dialog", a => Win.SetDialogOpen(Bridge.Bool(a, 0)));
        b.Send("app.tabBarColor", a => Win.SetTabBarColor(Bridge.StrOrNull(a, 0)));
        b.Send("app.regions", a => Win.SetRegions(Bridge.Obj(a, 0)));
        b.Send("app.dragWindow", _ => Win32.BeginDrag(Win.Hwnd));
        b.Send("app.toggleMaximize", _ => Win.ToggleMaximize());
        b.Send("app.fullScreen", _ => Win.ToggleFullScreen());
        b.Send("app.github", _ => OpenShell(AppPaths.RepositoryUrl));
        b.Send("app.showLog", _ => OpenFolder(Path.GetDirectoryName(Log.FilePath) ?? AppPaths.OwnLocalData));
        b.Send("app.quit", _ => _window.RequestClose());
        b.Send("app.confirmClose", a => _window.ConfirmClose(Bridge.Obj(a, 0)));

        // Files for import and export (texts of the dialogs come from the page).
        b.CallAsync("file.open", async a =>
        {
            var o = Bridge.Obj(a, 0);
            var exts = (o["extensions"] as JsonArray)?.Select(x => (string?)x ?? "").Where(x => x.Length > 0).ToArray() ?? [];
            var path = OpenFileDialog(Win.Hwnd, (string?)o["title"] ?? "", (string?)o["filterName"] ?? "", exts);
            if (path is null) return new { canceled = true };
            try
            {
                return new { name = Path.GetFileName(path), text = await File.ReadAllTextAsync(path) };
            }
            catch (Exception e)
            {
                return new { canceled = false, error = e.Message };
            }
        });
        b.CallAsync("file.save", async a =>
        {
            var o = Bridge.Obj(a, 0);
            var path = SaveFileDialog(Win.Hwnd, (string?)o["title"] ?? "", (string?)o["defaultName"] ?? "", (string?)o["filterName"] ?? "", (string?)o["extension"] ?? "");
            if (path is null) return new { canceled = true };
            try
            {
                await File.WriteAllTextAsync(path, (string?)o["text"] ?? "");
                return new { path };
            }
            catch (Exception e)
            {
                return new { error = e.Message };
            }
        });
    }

    // ---- colours ----

    private static readonly UISettings Ui = new();

    public static string AccentColor()
    {
        try
        {
            var c = Ui.GetColorValue(UIColorType.Accent);
            return $"#{c.R:x2}{c.G:x2}{c.B:x2}";
        }
        catch (Exception)
        {
            return "#0067c0";
        }
    }

    /// <summary>Windows is set to dark apps.</summary>
    public static bool SystemDark()
    {
        try
        {
            var bg = Ui.GetColorValue(UIColorType.Background);
            return bg.R + bg.G + bg.B < 384;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static UISettings Settings => Ui;

    // ---- clipboard ----

    public static void CopyText(string text)
    {
        var data = new DataPackage();
        data.SetText(text);
        Clipboard.SetContent(data);
        try
        {
            Clipboard.Flush(); // stays after the app quits
        }
        catch (Exception)
        {
            // another program holds the clipboard for a moment: the text is there anyway
        }
    }

    /// <summary>
    /// A password on the clipboard: kept out of Windows' clipboard history and other devices, and
    /// cleared after a minute if it is still there (the page is answered at once).
    /// </summary>
    public static void CopySecret(string secret, DispatcherQueue queue)
    {
        var data = new DataPackage();
        data.SetText(secret);
        Clipboard.SetContentWithOptions(data, new ClipboardContentOptions { IsAllowedInHistory = false, IsRoamable = false });
        _ = ClearLaterAsync(secret, queue);
    }

    private static async Task ClearLaterAsync(string secret, DispatcherQueue queue)
    {
        await Task.Delay(TimeSpan.FromMinutes(1));
        queue.TryEnqueue(async () =>
        {
            try
            {
                var content = Clipboard.GetContent();
                if (content.Contains(StandardDataFormats.Text) && await content.GetTextAsync() == secret) Clipboard.Clear();
            }
            catch (Exception)
            {
                // another program has the clipboard: leave it
            }
        });
    }

    // ---- Explorer, links ----

    public static void OpenShell(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception e)
        {
            Log.Error("open", e);
        }
    }

    public static void OpenFolder(string folder) => OpenShell(folder);

    public static void ShowInExplorer(string file)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file}\"") { UseShellExecute = true });
        }
        catch (Exception e)
        {
            Log.Error("explorer", e);
        }
    }

    // ---- file dialogs (Windows' own, owned by the window) ----

    private sealed class Owner(IntPtr handle) : System.Windows.Forms.IWin32Window
    {
        public IntPtr Handle { get; } = handle;
    }

    private static string Filter(string name, IReadOnlyList<string> extensions)
    {
        var pattern = string.Join(";", extensions.Select(e => "*." + e));
        return extensions.Count == 0 ? "*.*|*.*" : $"{(name.Length > 0 ? name : pattern)} ({pattern})|{pattern}";
    }

    public static string? OpenFileDialog(IntPtr owner, string title, string filterName, IReadOnlyList<string> extensions)
    {
        using var d = new System.Windows.Forms.OpenFileDialog { Title = title, Filter = Filter(filterName, extensions), CheckFileExists = true };
        return d.ShowDialog(new Owner(owner)) == System.Windows.Forms.DialogResult.OK ? d.FileName : null;
    }

    public static string? SaveFileDialog(IntPtr owner, string title, string defaultName, string filterName, string extension)
    {
        using var d = new System.Windows.Forms.SaveFileDialog
        {
            Title = title,
            FileName = defaultName,
            Filter = Filter(filterName, new[] { extension }),
            DefaultExt = extension,
            AddExtension = true,
            OverwritePrompt = true,
        };
        return d.ShowDialog(new Owner(owner)) == System.Windows.Forms.DialogResult.OK ? d.FileName : null;
    }
}
