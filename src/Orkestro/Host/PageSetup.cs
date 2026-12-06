using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
using Orkestro.Services;

namespace Orkestro.Host;

/// <summary>The same WebView2 setup for every window's page.</summary>
public static class PageSetup
{
    /// <summary>The page's own address (the Web folder next to the program, served by WebView2).</summary>
    public const string PageHost = "orkestro.example";

    /// <summary>Make the page and attach it to the bridge; false if WebView2 can't start.</summary>
    public static async Task<bool> StartAsync(WebView2 web, IHostWindow window, Bridge bridge, DispatcherQueue queue, string hash = "")
    {
        try
        {
            await web.EnsureCoreWebView2Async();
        }
        catch (Exception e)
        {
            Log.Error("webview2", e);
            Win32.Error(window.Hwnd, L.T("Web_MissingTitle"), L.F("Web_MissingText", e.Message));
            return false;
        }
        var core = web.CoreWebView2;
        var s = core.Settings;
        s.AreDefaultContextMenusEnabled = false;
        s.AreBrowserAcceleratorKeysEnabled = false;
        s.IsZoomControlEnabled = false;
        s.IsPinchZoomEnabled = false;
        s.IsSwipeNavigationEnabled = false;
        s.IsStatusBarEnabled = false;
        s.IsGeneralAutofillEnabled = false;
        s.IsPasswordAutosaveEnabled = false;
        s.AreDefaultScriptDialogsEnabled = false;
        s.AreDevToolsEnabled = Environment.GetEnvironmentVariable("ORKESTRO_DEVTOOLS") == "1";
        core.SetVirtualHostNameToFolderMapping(PageHost, Path.Combine(AppContext.BaseDirectory, "Web"), CoreWebView2HostResourceAccessKind.Allow);
        bridge.Attach(core, window);

        // Links never open inside the window: web links go to the browser.
        core.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            OpenLink(e.Uri);
        };
        core.NavigationStarting += (_, e) =>
        {
            if (e.Uri.StartsWith($"https://{PageHost}/", StringComparison.OrdinalIgnoreCase)) return;
            e.Cancel = true;
            OpenLink(e.Uri);
        };
        // The page's confirm() and alert(): Windows' own boxes.
        core.ScriptDialogOpening += (_, e) =>
        {
            var deferral = e.GetDeferral();
            queue.TryEnqueue(() =>
            {
                window.SystemDialog(true);
                try
                {
                    if (e.Kind == CoreWebView2ScriptDialogKind.Confirm)
                    {
                        if (MessageBoxW(window.Hwnd, e.Message, "Orkestro", 0x21 /* MB_OKCANCEL | MB_ICONQUESTION */) == 1) e.Accept();
                    }
                    else if (e.Kind == CoreWebView2ScriptDialogKind.Alert)
                    {
                        MessageBoxW(window.Hwnd, e.Message, "Orkestro", 0x40 /* MB_ICONINFORMATION */);
                    }
                }
                finally
                {
                    window.SystemDialog(false);
                    deferral.Complete();
                }
            });
        };
        // The terminal's paste (Ctrl+Shift+V) reads the clipboard: allowed for the app's own page.
        core.PermissionRequested += (_, e) =>
        {
            if (e.PermissionKind == CoreWebView2PermissionKind.ClipboardRead && e.Uri.StartsWith($"https://{PageHost}/", StringComparison.OrdinalIgnoreCase))
                e.State = CoreWebView2PermissionState.Allow;
        };
        core.ProcessFailed += (_, e) => Log.Error($"page process failed: {e.ProcessFailedKind} {e.Reason}");
        core.Navigate($"https://{PageHost}/index.html{hash}");
        return true;
    }

    private static void OpenLink(string uri)
    {
        if (uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            AppApi.OpenShell(uri);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hwnd, string text, string caption, uint type);
}
