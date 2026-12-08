using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Orkestro;

/// <summary>
/// The selected row of the lists (connections, search results, a server's files): a pale fill of
/// the accent colour with an accent border, no bar at the left (owner's choice, 0.25). The brushes
/// are shared: a new accent or theme changes their colour, every row follows.
/// </summary>
public static class SelectionLook
{
    public static SolidColorBrush Fill { get; } = new(Color.FromArgb(0x1f, 0x00, 0x78, 0xd4));

    public static SolidColorBrush Border { get; } = new(Color.FromArgb(0x80, 0x00, 0x78, 0xd4));

    public static SolidColorBrush None { get; } = new(Color.FromArgb(0, 0, 0, 0));

    public static void Update(Color accent, bool dark)
    {
        Fill.Color = Color.FromArgb(dark ? (byte)0x38 : (byte)0x1f, accent.R, accent.G, accent.B);
        Border.Color = Color.FromArgb(dark ? (byte)0x99 : (byte)0x80, accent.R, accent.G, accent.B);
    }

    /// <summary>A tree's own selection look replaced by these brushes, a 1 px border, and no bar.</summary>
    public static void ApplyToTree(ResourceDictionary r)
    {
        foreach (var state in new[] { "", "PointerOver", "Pressed" })
        {
            r["TreeViewItemBackgroundSelected" + state] = Fill;
            r["TreeViewItemBorderBrushSelected" + state] = Border;
            r["TreeViewItemSelectionIndicatorForeground" + state] = None;
        }
        r["TreeViewItemBorderThemeThickness"] = new Thickness(1);
    }

    /// <summary>
    /// A list draws the selection in its rows (they know whether they are selected): its own
    /// selected background and bar are taken away. Hover stays as it is.
    /// </summary>
    public static void ApplyToList(ResourceDictionary r)
    {
        foreach (var state in new[] { "", "PointerOver", "Pressed" }) r["ListViewItemBackgroundSelected" + state] = None;
        r["ListViewItemSelectionIndicatorVisualEnabled"] = false;
    }
}
