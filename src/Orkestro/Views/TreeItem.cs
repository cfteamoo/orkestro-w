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
    }

    /// <summary>The row stays, what it shows follows its node (the tree is brought up to date in place).</summary>
    public void Update(Node node)
    {
        Name = node.Name.Length > 0 ? node.Name : L.T("Common_Unnamed");
        if (node.IsFolder) IsExpanded = !node.Collapsed;
    }

    /// <summary>Settings → Appearance changed: the row takes the new look (it is not made again).</summary>
    public void RefreshLook()
    {
        foreach (var name in LookProperties) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    private static readonly string[] LookProperties =
        [nameof(FontSize), nameof(FontWeight), nameof(CharacterSpacing), nameof(RowHeight), nameof(IconSize), nameof(TextBrush), nameof(IconBrush)];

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
        NodeKind.Folder => "",
        NodeKind.Rdp => "",
        NodeKind.Ssh => "",
        _ => "",
    };

    // How the row looks (Settings → Appearance), as it is now.
    public double FontSize => ListLook.Current.FontSize;
    public Windows.UI.Text.FontWeight FontWeight => ListLook.Current.FontWeight;
    public int CharacterSpacing => ListLook.Current.CharacterSpacing;
    public double RowHeight => ListLook.Current.RowHeight;
    public double IconSize => ListLook.Current.IconSize;
    public Microsoft.UI.Xaml.Media.Brush TextBrush => ListLook.Current.Text;
    public Microsoft.UI.Xaml.Media.Brush IconBrush => ListLook.Current.IconFor(Kind);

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
