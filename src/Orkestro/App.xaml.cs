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
        // Before the styles load (App.xaml): an error there is in the log. 0.35 closed at its start
        // with nothing in it, the handlers being set only after the styles.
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
        // A style or template that names a resource there is not: said in the log, with its name.
        DebugSettings.XamlResourceReferenceFailed += (_, e) => Log.Info($"xaml resource not found: {e.Message}");
        try
        {
            InitializeComponent();
        }
        catch (Exception e)
        {
            Log.Error("app styles (App.xaml)", e);
            throw;
        }
    }

    public static MainWindow? Window => (Current as App)?._window;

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

        Log.Info($"start {AppPaths.Version}, Windows {Environment.OSVersion.Version}");
        // Orkestro's own icons (SSH, FTP, SFTP, collapse all folders) come from this font: without it they are empty.
        if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "Assets", "OrkestroIcons.ttf"))) Log.Info("icon font Assets\\OrkestroIcons.ttf missing");
        Orkestro.Rdp.RdpClient.Trace = message => Log.Info($"rdp {message}");
        Orkestro.Core.Vpn.WindowsVpn.Trace = message => Log.Info($"vpn {message}");
        // The terminal's WebView2 keeps its data with this app's own files, not next to the program.
        Environment.SetEnvironmentVariable("WEBVIEW2_USER_DATA_FOLDER", Path.Combine(AppPaths.OwnLocalData, "WebView2"));
        // The language is in the connections file's settings, which can be read before it is unlocked.
        var settings = VaultFile.TryReadSettings(AppPaths.VaultFile);
        // A file that can't be read doesn't tell it: then Windows' language, so its error is in words the user reads.
        var unknown = File.Exists(AppPaths.VaultFile) && System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru" ? "ru" : "en";
        Strings.Language = settings?.Language ?? unknown;
        // The selection look's brushes for the menus and drop-down lists. Here, not in the constructor:
        // there the application's resources are not to be had yet ("Catastrophic failure", 0.35).
        try
        {
            SelectionLook.Register(Resources);
        }
        catch (Exception e)
        {
            Log.Error("selection look", e);
        }

        try
        {
            _window = new MainWindow();
            _window.Activate();
            // Checked by the build (build.yml, "Starts"): the program got as far as its window.
            Log.Info("window shown");
        }
        catch (Exception e)
        {
            Log.Error("main window", e);
            throw;
        }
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
