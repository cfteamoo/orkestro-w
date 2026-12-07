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
        Brush Palette(int index) => B(index >= 0 && index < Look.Palette.Length ? Hex(Look.Palette[index]) : accent);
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
            SingleIcon = B(dark ? Color.FromArgb(0xc5, 0xff, 0xff, 0xff) : Color.FromArgb(0x9e, 0, 0, 0)),
            ByKind = s.IconColorMode == "type"
                ? new Dictionary<NodeKind, Brush>
                {
                    [NodeKind.Folder] = Palette(s.TypeColor("folder")),
                    [NodeKind.Rdp] = Palette(s.TypeColor("rdp")),
                    [NodeKind.Ssh] = Palette(s.TypeColor("ssh")),
                    [NodeKind.Ftp] = Palette(s.TypeColor("ftp")),
                }
                : null,
        };
    }
}
