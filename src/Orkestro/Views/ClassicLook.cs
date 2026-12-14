using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Orkestro.Services;
using Windows.UI;

namespace Orkestro.Views;

/// <summary>
/// Settings → Appearance → Look → "Like old Windows" (owner, 1.11): the plain look of older programs
/// of today's Windows (as the Remote Desktop Connection window), not the raised grey one of 2000/XP.
/// Square corners (the window's too), no Mica, WinUI's compact sizes, buttons, boxes and lists in the
/// colours of Windows 10's own controls, Windows' own menus (<see cref="SystemMenu"/>), light only.
/// WinUI has no such theme: its controls are given these colours and corners through their own
/// resources, so the look is close to old programs, not the same in every detail. Taken when the
/// program starts: a change of the setting asks for a restart.
/// </summary>
public static class ClassicLook
{
    public static bool On { get; private set; }

    /// <summary>The colours of the old controls (light only), by WinUI's resource names.</summary>
    private static readonly (string Key, uint Rgb)[] Colours =
    [
        ("ButtonBackground", 0xE1E1E1), ("ButtonBackgroundPointerOver", 0xE5F1FB), ("ButtonBackgroundPressed", 0xCCE4F7), ("ButtonBackgroundDisabled", 0xCCCCCC),
        ("ButtonBorderBrush", 0xADADAD), ("ButtonBorderBrushPointerOver", 0x0078D7), ("ButtonBorderBrushPressed", 0x005499), ("ButtonBorderBrushDisabled", 0xBFBFBF),
        ("ButtonForeground", 0x000000), ("ButtonForegroundPointerOver", 0x000000), ("ButtonForegroundPressed", 0x000000), ("ButtonForegroundDisabled", 0x838383),
        // The main button of a window (Save, Unlock): an old default button, grey with a blue frame.
        ("AccentButtonBackground", 0xE1E1E1), ("AccentButtonBackgroundPointerOver", 0xE5F1FB), ("AccentButtonBackgroundPressed", 0xCCE4F7), ("AccentButtonBackgroundDisabled", 0xCCCCCC),
        ("AccentButtonBorderBrush", 0x0078D7), ("AccentButtonBorderBrushPointerOver", 0x0078D7), ("AccentButtonBorderBrushPressed", 0x005499), ("AccentButtonBorderBrushDisabled", 0xBFBFBF),
        ("AccentButtonForeground", 0x000000), ("AccentButtonForegroundPointerOver", 0x000000), ("AccentButtonForegroundPressed", 0x000000), ("AccentButtonForegroundDisabled", 0x838383),
        // Text and password boxes: white, a thin grey frame, blue while typing (no thick line under it).
        ("TextControlBorderBrush", 0x7A7A7A), ("TextControlBorderBrushPointerOver", 0x171717), ("TextControlBorderBrushFocused", 0x0078D7), ("TextControlBorderBrushDisabled", 0xCCCCCC),
        ("TextControlElevationBorderBrush", 0x7A7A7A), ("TextControlElevationBorderFocusedBrush", 0x0078D7),
        ("TextControlBackground", 0xFFFFFF), ("TextControlBackgroundPointerOver", 0xFFFFFF), ("TextControlBackgroundFocused", 0xFFFFFF), ("TextControlBackgroundDisabled", 0xF0F0F0),
        // Drop-down lists: as the text boxes.
        ("ComboBoxBackground", 0xFFFFFF), ("ComboBoxBackgroundPointerOver", 0xFFFFFF), ("ComboBoxBackgroundPressed", 0xFFFFFF), ("ComboBoxBackgroundFocused", 0xFFFFFF), ("ComboBoxBackgroundDisabled", 0xF4F4F4),
        ("ComboBoxBorderBrush", 0x7A7A7A), ("ComboBoxBorderBrushPointerOver", 0x0078D7), ("ComboBoxBorderBrushPressed", 0x005499), ("ComboBoxBorderBrushDisabled", 0xC8C8C8),
    ];

    /// <summary>At the program's start, before the first window: the look of the setting.</summary>
    public static void Start(ResourceDictionary app, bool on)
    {
        On = on;
        if (!on) return;
        Log.Info("look: like old Windows");
        try
        {
            app["ControlCornerRadius"] = new CornerRadius(0);
            app["OverlayCornerRadius"] = new CornerRadius(0);
            foreach (var (key, rgb) in Colours) app[key] = Solid(rgb);
            app["TextControlBorderThemeThicknessFocused"] = new Thickness(1);
            // The text of older windows: 9 points (buttons, boxes, lists; this app's rows take FormLook.ClassicFontSize).
            app["ControlContentThemeFontSize"] = FormLook.ClassicFontSize;
        }
        catch (Exception e)
        {
            Log.Error("look: colours", e);
        }
        // WinUI's own compact sizes: lower boxes, lists and buttons.
        try
        {
            app.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("ms-appx:///Microsoft.UI.Xaml/DensityStyles/Compact.xaml") });
        }
        catch (Exception e)
        {
            Log.Error("look: compact sizes", e);
        }
        // This app's cards (App.xaml) are no boxes of their own: the page is white and framed, a
        // headed group is a group box (FormLook.GroupBox). The tabs of a connection's window: square, framed.
        Set(app, "OrkCard", Border.CornerRadiusProperty, new CornerRadius(0));
        Set(app, "OrkCard", Border.BackgroundProperty, new SolidColorBrush(Colors.Transparent));
        Set(app, "OrkCard", Border.BorderThicknessProperty, new Thickness(0));
        Set(app, "OrkTabStrip", Border.CornerRadiusProperty, new CornerRadius(0));
        Set(app, "OrkTabStrip", Border.BackgroundProperty, new SolidColorBrush(Colors.Transparent));
        Set(app, "OrkTabStrip", Border.PaddingProperty, new Thickness(0));
        Set(app, "OrkTabOn", Control.BackgroundProperty, Solid(0xFFFFFF));
        Set(app, "OrkTabOn", Control.BorderBrushProperty, Solid(0xC4C4C4));
        Set(app, "OrkTabOff", Control.BackgroundProperty, Solid(0xF0F0F0));
        Set(app, "OrkTabOff", Control.BorderBrushProperty, Solid(0xD9D9D9));
        Set(app, "OrkSwatch", Border.CornerRadiusProperty, new CornerRadius(0));
    }

    /// <summary>The window's corners square (Windows 11 rounds them; Windows 10 has square ones and says no).</summary>
    public static void SquareCorners(IntPtr hwnd)
    {
        if (!On) return;
        var doNotRound = 1;
        var result = DwmSetWindowAttribute(hwnd, 33, ref doNotRound, sizeof(int)); // DWMWA_WINDOW_CORNER_PREFERENCE, DWMWCP_DONOTROUND
        if (result != 0) Log.Info($"look: square corners not set (0x{result:x8})");
    }

    public static Color Rgb(uint rgb) => Color.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    public static SolidColorBrush Solid(uint rgb) => new(Rgb(rgb));

    /// <summary>A style of App.xaml with another value (before anything uses it: then it is sealed).</summary>
    private static void Set(ResourceDictionary app, string key, DependencyProperty property, object value)
    {
        try
        {
            if (!app.TryGetValue(key, out var found) || found is not Style style) return;
            foreach (var old in style.Setters.OfType<Setter>().Where(s => s.Property == property).ToList()) style.Setters.Remove(old);
            style.Setters.Add(new Setter(property, value));
        }
        catch (Exception e)
        {
            Log.Error($"look: {key}", e);
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
