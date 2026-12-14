using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Orkestro.Services;

namespace Orkestro.Views;

/// <summary>
/// Windows' own menus (the ones of older programs, as Alt+Space) for the "Like old Windows" look
/// (owner, 1.11). A menu is made as before, a MenuFlyout, and Windows shows it: its items, submenus,
/// lines, keys at the right ("\t"), unavailable items and ticks. What an item does is kept with it
/// (<see cref="OnClick"/>): a menu with an item that has none is shown as WinUI's menu instead.
/// </summary>
public static class SystemMenu
{
    private static readonly ConditionalWeakTable<MenuFlyoutItem, Action> Actions = new();

    /// <summary>What a menu item does, for WinUI's menu and for Windows' one.</summary>
    public static void OnClick(MenuFlyoutItem item, Action action)
    {
        item.Click += (_, _) => action();
        Actions.AddOrUpdate(item, action);
    }

    /// <summary>The menu shown by Windows at a point of the element (or under it); false when it cannot be.</summary>
    public static bool Show(MenuFlyout menu, FrameworkElement target, Windows.Foundation.Point? at)
    {
        var hwnd = App.Window?.Hwnd ?? IntPtr.Zero;
        if (hwnd == IntPtr.Zero || target.XamlRoot is null) return false;
        var actions = new List<Action>();
        var handle = IntPtr.Zero;
        try
        {
            handle = Build(menu.Items, actions);
        }
        catch (MissingActionException e)
        {
            if (handle != IntPtr.Zero) DestroyMenu(handle);
            Log.Info($"system menu: \"{e.Message}\" has no action of its own, WinUI's menu instead");
            return false;
        }
        catch (Exception e)
        {
            Log.Error("system menu", e);
            return false;
        }
        var scale = target.XamlRoot.RasterizationScale;
        var point = target.TransformToVisual(null).TransformPoint(at ?? new Windows.Foundation.Point(0, target.ActualHeight));
        var screen = new NativePoint { X = (int)Math.Round(point.X * scale), Y = (int)Math.Round(point.Y * scale) };
        ClientToScreen(hwnd, ref screen);
        // After the click that opened it: Windows' menu waits until it is closed.
        target.DispatcherQueue.TryEnqueue(() =>
        {
            var chosen = 0;
            try
            {
                SetForegroundWindow(hwnd);
                chosen = TrackPopupMenuEx(handle, TpmReturnCmd | TpmRightButton, screen.X, screen.Y, hwnd, IntPtr.Zero);
            }
            catch (Exception e)
            {
                Log.Error("system menu", e);
            }
            finally
            {
                DestroyMenu(handle);
            }
            if (chosen <= 0 || chosen > actions.Count) return;
            try
            {
                actions[chosen - 1]();
            }
            catch (Exception e)
            {
                Log.Error("system menu item", e);
            }
        });
        return true;
    }

    private static IntPtr Build(IList<MenuFlyoutItemBase> items, List<Action> actions)
    {
        var menu = CreatePopupMenu();
        try
        {
            var count = 0;
            var lastLine = true; // no line at the top, none twice
            foreach (var item in items)
            {
                if (item.Visibility != Visibility.Visible) continue;
                switch (item)
                {
                    case MenuFlyoutSeparator:
                        if (lastLine) break;
                        AppendMenuW(menu, MfSeparator, 0, null);
                        count++;
                        lastLine = true;
                        break;
                    case MenuFlyoutSubItem sub:
                        var child = Build(sub.Items, actions);
                        AppendMenuW(menu, MfPopup | (sub.IsEnabled ? 0u : MfGrayed), (nuint)child, Text(sub.Text, ""));
                        count++;
                        lastLine = false;
                        break;
                    case MenuFlyoutItem plain:
                        if (!Actions.TryGetValue(plain, out var action)) throw new MissingActionException(plain.Text);
                        actions.Add(action);
                        var flags = MfString;
                        if (!plain.IsEnabled) flags |= MfGrayed;
                        if (plain is ToggleMenuFlyoutItem { IsChecked: true } or RadioMenuFlyoutItem { IsChecked: true }) flags |= MfChecked;
                        AppendMenuW(menu, flags, (nuint)actions.Count, Text(plain.Text, plain.KeyboardAcceleratorTextOverride));
                        count++;
                        lastLine = false;
                        break;
                }
            }
            if (lastLine && count > 0) DeleteMenu(menu, (uint)(count - 1), MfByPosition);
            return menu;
        }
        catch
        {
            DestroyMenu(menu);
            throw;
        }
    }

    /// <summary>The item's words ("&amp;" is Windows' sign for a key letter) and its keys at the right.</summary>
    private static string Text(string? text, string? keys)
    {
        var words = (text ?? "").Replace("&", "&&", StringComparison.Ordinal);
        return string.IsNullOrEmpty(keys) ? words : $"{words}\t{keys}";
    }

    private sealed class MissingActionException(string item) : Exception(item);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    private const uint MfString = 0x0000;
    private const uint MfGrayed = 0x0001;
    private const uint MfChecked = 0x0008;
    private const uint MfPopup = 0x0010;
    private const uint MfSeparator = 0x0800;
    private const uint MfByPosition = 0x0400;
    private const uint TpmRightButton = 0x0002;
    private const uint TpmReturnCmd = 0x0100;

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool AppendMenuW(IntPtr menu, uint flags, nuint id, string? text);

    [DllImport("user32.dll")]
    private static extern bool DeleteMenu(IntPtr menu, uint position, uint flags);

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(IntPtr menu);

    [DllImport("user32.dll")]
    private static extern int TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr hwnd, IntPtr parameters);

    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr hwnd, ref NativePoint point);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);
}
