using System.ComponentModel;
using System.Runtime.CompilerServices;
using Orkestro.Core.Model;

namespace Orkestro;

/// <summary>A row of the connection tree (or of the search results).</summary>
public sealed partial class TreeItem : INotifyPropertyChanged
{
    private string _name;
    private bool _isExpanded;

    public TreeItem(Node node, string? detail = null)
    {
        Id = node.Id;
        Kind = node.Kind ?? NodeKind.Folder;
        _name = node.Name.Length > 0 ? node.Name : L.T("Common_Unnamed");
        _isExpanded = node.IsFolder && !node.Collapsed;
        Detail = detail ?? (node.IsFolder ? "" : node.Host);
        _isSftp = Views.ConnectionIcons.IsSftp(node);
    }

    /// <summary>The row stays, what it shows follows its node (the tree is brought up to date in place).</summary>
    public void Update(Node node)
    {
        Name = node.Name.Length > 0 ? node.Name : L.T("Common_Unnamed");
        if (node.IsFolder) IsExpanded = !node.Collapsed;
        var sftp = Views.ConnectionIcons.IsSftp(node);
        if (sftp != _isSftp)
        {
            // FTP became SFTP or back: its icon changes.
            _isSftp = sftp;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(OwnGlyph)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TintMargin)));
        }
    }

    private bool _isSftp;

    /// <summary>SSH, FTP, SFTP: a glyph of Orkestro's own icon font (Views.ConnectionIcons); empty for the others.</summary>
    public string OwnGlyph => Views.ConnectionIcons.GlyphFor(Kind, _isSftp) ?? "";

    public Microsoft.UI.Xaml.Media.FontFamily OwnFont => Views.ConnectionIcons.Family;

    /// <summary>Settings → Appearance changed: the row takes the new look (it is not made again).</summary>
    public void RefreshLook()
    {
        foreach (var name in LookProperties) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    private static readonly string[] LookProperties =
        [nameof(FontSize), nameof(FontWeight), nameof(CharacterSpacing), nameof(RowHeight), nameof(IconSize), nameof(TextBrush), nameof(IconBrush), nameof(LiveTint), nameof(TintMargin)];

    private bool _isSelected;

    /// <summary>Selected in the search results (the list draws the selection in the row).</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectionFill)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectionBorder)));
        }
    }

    public Microsoft.UI.Xaml.Media.Brush SelectionFill => _isSelected ? SelectionLook.Fill : SelectionLook.None;

    public Microsoft.UI.Xaml.Media.Brush SelectionBorder => _isSelected ? SelectionLook.Border : SelectionLook.None;

    private bool _isLive;

    /// <summary>
    /// Its session is open or being opened (from the sign-in and VPN steps on): the name in bold,
    /// the icon green with a pale green inside, as in Orkestro Classic.
    /// </summary>
    public bool IsLive
    {
        get => _isLive;
        set
        {
            if (_isLive == value) return;
            _isLive = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsLive)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FontWeight)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IconBrush)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LiveTint)));
        }
    }

    // Orkestro Classic's colours of a connected server: #28b14c and rgba(48, 209, 88, 0.18).
    private static readonly Microsoft.UI.Xaml.Media.SolidColorBrush LiveStroke = new(Windows.UI.Color.FromArgb(0xff, 0x28, 0xb1, 0x4c));
    private static readonly Microsoft.UI.Xaml.Media.SolidColorBrush LiveFill = new(Windows.UI.Color.FromArgb(0x2e, 0x30, 0xd1, 0x58));
    private static readonly Microsoft.UI.Xaml.Media.SolidColorBrush NoTint = new(Microsoft.UI.Colors.Transparent);

    /// <summary>The pale green inside the icon of a connected server.</summary>
    public Microsoft.UI.Xaml.Media.Brush LiveTint => _isLive ? LiveFill : NoTint;

    /// <summary>Where the inside of the icon is: the screen of the monitor, the window of the terminal.</summary>
    public Microsoft.UI.Xaml.Thickness TintMargin
    {
        get
        {
            var s = IconSize;
            return Kind switch
            {
                NodeKind.Rdp => new Microsoft.UI.Xaml.Thickness(0.1 * s, 0.14 * s, 0.1 * s, 0.32 * s),
                // The drawn ones: the terminal's window, the disk's lower box.
                NodeKind.Ssh => new Microsoft.UI.Xaml.Thickness(0.12 * s, 0.12 * s, 0.12 * s, 0.12 * s),
                _ => new Microsoft.UI.Xaml.Thickness(0.12 * s, 0.54 * s, _isSftp ? 0.42 * s : 0.12 * s, 0.16 * s),
            };
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Id { get; }

    public NodeKind Kind { get; }

    public bool IsFolder => Kind == NodeKind.Folder;

    public string Name
    {
        get => _name;
        set => Set(ref _name, value);
    }

    /// <summary>Address (or folder path in search results).</summary>
    public string Detail { get; }

    public bool HasDetail => Detail.Length > 0;

    /// <summary>Segoe Fluent Icons glyph.</summary>
    public string Glyph => Kind switch
    {
        NodeKind.Folder => "", // Orkestro's own font: OwnGlyph
        NodeKind.Rdp => "",
        NodeKind.Ssh => "",
        _ => "", // Orkestro's own font: OwnGlyph
    };

    // How the row looks (Settings → Appearance), as it is now.
    public double FontSize => ListLook.Current.FontSize;
    public Windows.UI.Text.FontWeight FontWeight => _isLive
        ? new Windows.UI.Text.FontWeight { Weight = (ushort)Math.Min(900, Math.Max(600, ListLook.Current.FontWeight.Weight + 200)) }
        : ListLook.Current.FontWeight;
    public int CharacterSpacing => ListLook.Current.CharacterSpacing;
    public double RowHeight => ListLook.Current.RowHeight;
    public double IconSize => ListLook.Current.IconSize;
    public Microsoft.UI.Xaml.Media.Brush TextBrush => ListLook.Current.Text;
    public Microsoft.UI.Xaml.Media.Brush IconBrush => _isLive ? LiveStroke : ListLook.Current.IconFor(Kind);

    public bool IsExpanded
    {
        get => _isExpanded;
        set => Set(ref _isExpanded, value);
    }

    /// <summary>The name is being typed in the row (a box in place of the text).</summary>
    public bool IsRenaming
    {
        get => _isRenaming;
        set
        {
            if (_isRenaming == value) return;
            _isRenaming = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsRenaming)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NameVisibility)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(EditVisibility)));
        }
    }

    private bool _isRenaming;

    public Microsoft.UI.Xaml.Visibility NameVisibility => _isRenaming ? Microsoft.UI.Xaml.Visibility.Collapsed : Microsoft.UI.Xaml.Visibility.Visible;

    public Microsoft.UI.Xaml.Visibility EditVisibility => _isRenaming ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    public ObservableCollection<TreeItem> Children { get; } = [];

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
