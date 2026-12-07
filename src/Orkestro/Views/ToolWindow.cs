using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Orkestro.Services;
using Windows.Graphics;
using Windows.System;
using Windows.UI;
using WinRT.Interop;

namespace Orkestro.Views;

/// <summary>
/// A window of its own over the main window (settings, connection properties): owned by it, so it
/// stays above it and goes with it; Windows puts it above the Remote Desktop windows too, so the
/// sessions need not hide. Opens in the middle of the main window at the size it was left at.
/// </summary>
public class ToolWindow : Window
{
    private readonly string _sizeKey;
    private readonly bool _modal;
    private readonly Border _titleBar = new() { Height = 32, Background = new SolidColorBrush(Colors.Transparent) };
    private bool _closed;
    private bool _ownerDisabled;
    private bool _sizeSaved;

    /// <summary>Open tool windows (the main window keeps them above the Remote Desktop windows).</summary>
    public static List<ToolWindow> Open { get; } = [];

    /// <summary>The tool window the user works in now: dialogs open in it (null: in the main window).</summary>
    public static ToolWindow? Front { get; set; }

    protected ToolWindow(MainWindow owner, string title, double width, double height, string sizeKey, bool modal)
    {
        Owner = owner;
        _sizeKey = sizeKey;
        _modal = modal;
        Hwnd = WindowNative.GetWindowHandle(this);
        Title = title;
        ExtendsContentIntoTitleBar = true;
        Body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Body.Children.Add(_titleBar);
        Content = Body;
        SetTitleBar(_titleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Standard;
        AppWindow.TitleBar.ButtonBackgroundColor = Colors.Transparent;
        AppWindow.TitleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.IsMinimizable = false;
            p.IsMaximizable = false;
        }
        try
        {
            AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Orkestro.ico"));
        }
        catch (Exception e)
        {
            Log.Error("icon", e);
        }
        SetOwner("created");

        // The size it was left at, in the middle of the main window.
        var saved = owner.Store.IsOpen ? owner.Settings.WindowSize(sizeKey) : null;
        var scale = Scale;
        var w = (int)Math.Round((saved?.Width ?? width) * scale);
        var h = (int)Math.Round((saved?.Height ?? height) * scale);
        var o = owner.AppWindow.Position;
        var os = owner.AppWindow.Size;
        AppWindow.MoveAndResize(new RectInt32(o.X + Math.Max(0, (os.Width - w) / 2), o.Y + Math.Max(0, (os.Height - h) / 2), w, h));

        var escape = new KeyboardAccelerator { Key = VirtualKey.Escape };
        escape.Invoked += (_, e) =>
        {
            e.Handled = true;
            OnEscape();
        };
        Body.KeyboardAccelerators.Add(escape);
        Body.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;

        Activated += (_, e) =>
        {
            if (e.WindowActivationState != WindowActivationState.Deactivated) Front = this;
        };
        // Closed by its own close button (the system); CloseWindow does the same for buttons and Esc.
        AppWindow.Closing += (_, _) =>
        {
            SaveSize();
            ReleaseOwner();
        };
        Closed += (_, _) =>
        {
            ReleaseOwner();
            _closed = true;
            Open.Remove(this);
            if (Front == this) Front = null;
            OnClosed();
        };
        ApplyTheme();
    }

    protected MainWindow Owner { get; }

    public IntPtr Hwnd { get; }

    /// <summary>The window's content: row 0 is the title bar strip, row 1 is free.</summary>
    protected Grid Body { get; } = new();

    public bool IsClosed => _closed;

    /// <summary>The main window waits while it is open.</summary>
    public bool IsModal => _modal;

    private double Scale => GetDpiForWindow(Owner.Hwnd) / 96.0;

    /// <summary>
    /// Show it; a modal one keeps the main window closed for clicks meanwhile. A moment later: a
    /// menu it was chosen in has to close first (closing, it gives the main window the focus back,
    /// and that brought the main window over this one).
    /// </summary>
    public void ShowWindow()
    {
        Open.Add(this);
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(120);
        timer.IsRepeating = false;
        timer.Tick += (_, _) =>
        {
            if (_closed) return;
            SetOwner("shown");
            if (_modal && !_ownerDisabled)
            {
                _ownerDisabled = true;
                EnableWindow(Owner.Hwnd, false);
            }
            Activate();
        };
        timer.Start();
    }

    /// <summary>Close it from a button or Esc: the main window comes back first, the size is kept.</summary>
    public void CloseWindow()
    {
        if (_closed) return;
        SaveSize();
        ReleaseOwner();
        Close();
    }

    /// <summary>The main window can be clicked again (before this window goes: otherwise Windows activates another program).</summary>
    private void ReleaseOwner()
    {
        if (!_ownerDisabled) return;
        _ownerDisabled = false;
        EnableWindow(Owner.Hwnd, true);
    }

    /// <summary>Owned by the main window: always above it. The log says whether Windows took it.</summary>
    private void SetOwner(string when)
    {
        SetWindowLongPtr(Hwnd, GwlpHwndParent, Owner.Hwnd);
        var owner = GetWindow(Hwnd, GwOwner);
        if (owner == Owner.Hwnd) Log.Info($"tool window {_sizeKey} owned ({when})");
        else Log.Info($"tool window {_sizeKey} NOT owned ({when})");
    }

    /// <summary>Follow the main window's theme (Settings → Appearance → Theme).</summary>
    public void ApplyTheme()
    {
        Body.RequestedTheme = Owner.RequestedTheme;
        var dark = Owner.ActualTheme == ElementTheme.Dark;
        Body.Background = new SolidColorBrush(dark ? Color.FromArgb(0xff, 0x20, 0x20, 0x20) : Color.FromArgb(0xff, 0xf3, 0xf3, 0xf3));
        var tb = AppWindow.TitleBar;
        tb.ButtonForegroundColor = dark ? Colors.White : Colors.Black;
        tb.ButtonInactiveForegroundColor = dark ? Color.FromArgb(0xff, 0x9a, 0x9a, 0x9a) : Color.FromArgb(0xff, 0x70, 0x70, 0x70);
        tb.ButtonHoverBackgroundColor = dark ? Color.FromArgb(0x20, 0xff, 0xff, 0xff) : Color.FromArgb(0x18, 0, 0, 0);
        tb.ButtonHoverForegroundColor = dark ? Colors.White : Colors.Black;
        tb.ButtonPressedBackgroundColor = dark ? Color.FromArgb(0x30, 0xff, 0xff, 0xff) : Color.FromArgb(0x28, 0, 0, 0);
        tb.ButtonPressedForegroundColor = dark ? Colors.White : Colors.Black;
        OnThemeChanged();
    }

    /// <summary>Back above the Remote Desktop windows (they go to the top when a tab is chosen).</summary>
    public void RaiseAboveSessions()
    {
        if (!_closed) SetWindowPos(Hwnd, IntPtr.Zero, 0, 0, 0, 0, SwpNoActivate | SwpNoMove | SwpNoSize);
    }

    protected virtual void OnEscape() => CloseWindow();

    protected virtual void OnClosed()
    {
    }

    protected virtual void OnThemeChanged()
    {
    }

    private void SaveSize()
    {
        if (_sizeSaved || !Owner.Store.IsOpen) return;
        _sizeSaved = true;
        var scale = Scale;
        var w = (int)Math.Round(AppWindow.Size.Width / scale);
        var h = (int)Math.Round(AppWindow.Size.Height / scale);
        if (Owner.Settings.WindowSize(_sizeKey) == (w, h)) return;
        Owner.Settings.SetWindowSize(_sizeKey, w, h);
        if (!Owner.Store.ReadOnly) _ = Owner.SaveAsync();
    }

    private const int GwlpHwndParent = -8;
    private const uint GwOwner = 4;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int index, IntPtr value);

    [DllImport("user32.dll")]
    private static extern bool EnableWindow(IntPtr hWnd, bool enable);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
