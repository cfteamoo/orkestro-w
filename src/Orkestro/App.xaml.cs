using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Orkestro.Core.Localization;
using Orkestro.Core.Vault;
using Orkestro.Services;

namespace Orkestro;

public partial class App : Application
{
    private static Mutex? _single;
    private MainWindow? _window;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) =>
        {
            Log.Error("unhandled", e.Exception);
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error("unhandled (domain)", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Error("unobserved task", e.Exception);
            e.SetObserved();
        };
    }

    public static MainWindow? Window => (Current as App)?._window;

    /// <summary>
    /// Smaller controls and text than Windows 11's defaults (the owner's choice: compact windows,
    /// easy to read): WinUI's own compact density, 13 px text. Called at launch, before the first
    /// window: in the constructor the app's resources can't be reached yet (E_UNEXPECTED). If any
    /// of it fails, the app starts with the standard look and logs why.
    /// </summary>
    private void UseCompactLook()
    {
        try
        {
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("ms-appx:///Microsoft.UI.Xaml/DensityStyles/Compact.xaml") });
        }
        catch (Exception e)
        {
            Log.Error("compact density", e);
        }
        try
        {
            Resources["ControlContentThemeFontSize"] = 13.0;
            Resources["ContentControlFontSize"] = 13.0;
        }
        catch (Exception e)
        {
            Log.Error("compact text", e);
        }
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // One copy at a time: a second launch brings the first one forward.
        _single = new Mutex(true, @"Local\Orkestro.WinUI.SingleInstance", out var first);
        if (!first)
        {
            using var other = OtherInstance.Find();
            if (other is not null && other.MainWindowHandle != IntPtr.Zero)
            {
                ShowWindow(other.MainWindowHandle, 9); // SW_RESTORE
                SetForegroundWindow(other.MainWindowHandle);
            }
            Exit();
            return;
        }

        Log.Info($"start {AppPaths.Version}");
        Orkestro.Rdp.RdpClient.Trace = message => Log.Info($"rdp {message}");
        // The terminal's WebView2 keeps its data with this app's own files, not next to the program.
        Environment.SetEnvironmentVariable("WEBVIEW2_USER_DATA_FOLDER", Path.Combine(AppPaths.OwnLocalData, "WebView2"));
        // The language is in the connections file's settings, which can be read before it is unlocked.
        Strings.Language = VaultFile.TryReadLanguage(AppPaths.VaultFile) ?? "en";

        UseCompactLook();
        _window = new MainWindow();
        _window.Activate();
    }

    /// <summary>Start a new copy (after the language changes) and close this one.</summary>
    public static void Restart()
    {
        try
        {
            _single?.ReleaseMutex();
            _single?.Dispose();
            _single = null;
            if (Environment.ProcessPath is { } exe) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = true });
        }
        catch (Exception e)
        {
            Log.Error("restart", e);
        }
        Current.Exit();
    }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int cmd);
}
