using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml.Media;
using Orkestro.Core.Model;
using Windows.UI;
using Windows.UI.Text;

namespace Orkestro;

/// <summary>
/// How the connection list looks (Settings → Appearance): text, rows and icons. Worked out once
/// when settings or the theme change; the tree's rows read it when they are made.
/// </summary>
public sealed class ListLook
{
    public static ListLook Current { get; private set; } = new();

    public double FontSize { get; private init; } = 13;
    public FontWeight FontWeight { get; private init; } = FontWeights.Normal;

    /// <summary>In 1/1000 of the font size.</summary>
    public int CharacterSpacing { get; private init; }

    public double RowHeight { get; private init; } = 22;
    public double IconSize { get; private init; } = 16;
    public Brush Text { get; private init; } = new SolidColorBrush(Color.FromArgb(0xe4, 0, 0, 0));
    private Brush SingleIcon { get; init; } = new SolidColorBrush(Color.FromArgb(0x9e, 0, 0, 0));
    private Dictionary<NodeKind, Brush>? ByKind { get; init; }

    public Brush IconFor(NodeKind kind) => ByKind?.GetValueOrDefault(kind) ?? SingleIcon;

    public static void Update(AppSettings s, bool dark, Color accent)
    {
        SolidColorBrush B(Color c) => new(c);
        Color Hex(string hex)
        {
            var (r, g, b) = Look.Rgb(hex);
            return Color.FromArgb(0xff, r, g, b);
        }
        // A palette index, -1 the accent, -2 the custom colour (as in Orkestro Classic's fields).
        Brush Palette(int index, string custom) => B(index switch
        {
            >= 0 when index < Look.Palette.Length => Hex(Look.Palette[index]),
            -2 when Look.IsHex(custom) => Hex(custom),
            _ => accent,
        });
        var grey = B(dark ? Color.FromArgb(0xc5, 0xff, 0xff, 0xff) : Color.FromArgb(0x9e, 0, 0, 0));
        Current = new ListLook
        {
            FontSize = s.ListFontSize,
            FontWeight = s.ListFontWeight switch
            {
                "medium" => FontWeights.Medium,
                "semibold" => FontWeights.SemiBold,
                _ => FontWeights.Normal,
            },
            CharacterSpacing = s.ListLetterSpacing switch
            {
                "tight" => -10,
                "tighter" => -20,
                _ => 0,
            },
            RowHeight = s.ListRowHeight,
            IconSize = s.ListIconSize,
            Text = s.Contrast == "normal"
                ? B(dark ? Color.FromArgb(0xff, 0xd1, 0xd1, 0xd6) : Color.FromArgb(0xff, 0x3a, 0x3a, 0x3c))
                : B(dark ? Colors.White : Color.FromArgb(0xe4, 0, 0, 0)),
            SingleIcon = s.IconColor == -3 ? grey : Palette(s.IconColor, s.IconCustomColor),
            ByKind = s.IconColorMode == "type"
                ? new Dictionary<NodeKind, Brush>
                {
                    [NodeKind.Folder] = Palette(s.TypeColor("folder"), s.TypeCustomColor("folder")),
                    [NodeKind.Rdp] = Palette(s.TypeColor("rdp"), s.TypeCustomColor("rdp")),
                    [NodeKind.Ssh] = Palette(s.TypeColor("ssh"), s.TypeCustomColor("ssh")),
                    [NodeKind.Ftp] = Palette(s.TypeColor("ftp"), s.TypeCustomColor("ftp")),
                }
                : null,
        };
    }
}
