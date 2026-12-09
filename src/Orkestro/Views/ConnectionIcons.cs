using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Orkestro.Core.Model;

namespace Orkestro.Views;

/// <summary>
/// Orkestro's own icons, where Windows' icon font has none that fits (owner's choice, 0.27): SSH
/// (a terminal window with "&gt;_", not Windows' console with "C:\"), FTP (a disk), SFTP (the disk with a
/// lock), "Collapse all folders" (a folder with a minus), VPN (a shield) and folders. A font of their own
/// (Assets/OrkestroIcons.ttf, made by tools/icons/make_icons.py), as Windows' icons are: FontIcon and
/// FontIconSource show a glyph anywhere, as often as needed (a tab makes its icon more than once:
/// a drawing given to it as a path could stand in one place only, and opening such a tab crashed
/// in 0.27), at the size and in the colour of Windows' own.
/// </summary>
public static class ConnectionIcons
{
    public const string FontUri = "ms-appx:///Assets/OrkestroIcons.ttf#Orkestro Icons";

    public const string Ssh = "\uE001";

    public const string Ftp = "\uE002";

    public const string Sftp = "\uE003";

    public const string CollapseFolders = "\uE004";

    /// <summary>A shield, as Windows 11's VPN icon (Windows 10 has another drawing under that code).</summary>
    public const string Vpn = "\uE005";

    /// <summary>A folder, drawn after Windows 11's: the same on Windows 10, whose own folder icon is taller and was cut at low rows.</summary>
    public const string Folder = "\uE006";

    private static FontFamily? _family;

    public static FontFamily Family => _family ??= new FontFamily(FontUri);

    /// <summary>The glyph of a connection in this font, or null for one shown with Windows' own (folders, RDP).</summary>
    public static string? GlyphFor(NodeKind? kind, bool sftp) => kind switch
    {
        NodeKind.Folder => Folder,
        NodeKind.Ssh => Ssh,
        NodeKind.Ftp => sftp ? Sftp : Ftp,
        _ => null,
    };

    /// <summary>A file connection that goes over SSH.</summary>
    public static bool IsSftp(Node node) => node.Kind == NodeKind.Ftp && node.Get("encryption") == "sftp";

    /// <summary>An icon of <paramref name="size"/> px in the colour of the text around it (buttons, menus, lists).</summary>
    public static FontIcon Icon(string glyph, double size) => new() { Glyph = glyph, FontFamily = Family, FontSize = size };

    /// <summary>For a tab.</summary>
    public static FontIconSource TabIcon(string glyph) => new() { Glyph = glyph, FontFamily = Family };
}
