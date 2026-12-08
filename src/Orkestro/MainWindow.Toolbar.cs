using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Orkestro.Core.Model;
using Orkestro.Views;

namespace Orkestro;

/// <summary>The sidebar's toolbar: the buttons, size and labels of Settings → Appearance → Toolbar.</summary>
public sealed partial class MainWindow
{
    private bool _toolbarEnabled = true;

    /// <summary>A toolbar button: its settings key, icon and string name (Toolbar_Name_…).</summary>
    public static readonly (string Key, string Glyph, string Name)[] ToolbarCatalog =
    [
        ("add", "", "Add"),
        ("new-folder", "", "NewFolder"),
        ("search", "", "Search"),
        ("new-rdp", "", "NewRdp"),
        ("new-ssh", "", "NewSsh"),
        ("properties", "", "Properties"),
        ("copy-user", "", "CopyUser"),
        ("copy-pass", "", "CopyPass"),
        ("delete", "", "Delete"),
        ("collapse", "", "Collapse"),
        ("sort", "", "Sort"),
        ("settings", "", "Settings"),
    ];

    /// <summary>A toolbar button's icon: "Collapse all folders" and "New SSH connection" from Orkestro's own font (ConnectionIcons), the others Windows' glyphs.</summary>
    public static IconElement ToolbarIcon(string key, string glyph, double size) => key switch
    {
        "collapse" => ConnectionIcons.Icon(ConnectionIcons.CollapseFolders, size),
        "new-ssh" => ConnectionIcons.Icon(ConnectionIcons.Ssh, size),
        _ => new FontIcon { Glyph = glyph, FontSize = size },
    };

    private void BuildToolbar()
    {
        ToolTipService.SetToolTip(MenuButton, L.T("Menu_Title"));
        ToolbarPanel.Children.Clear();
        var keys = _store.IsOpen ? Settings.ToolbarButtons : AppSettings.DefaultToolbarButtons.ToList();
        var large = _store.IsOpen && Settings.ToolbarSize == "large";
        var style = (Style)Root.Resources["ToolButton"];
        foreach (var key in keys)
        {
            var (_, glyph, name) = ToolbarCatalog.FirstOrDefault(c => c.Key == key);
            if (name is null) continue;
            var button = new Button { Style = style, IsEnabled = _toolbarEnabled, Tag = key };
            button.Content = ToolbarIcon(key, glyph, large ? 18 : 15);
            if (large)
            {
                button.Width = 40;
                button.Height = 36;
            }
            ToolTipService.SetToolTip(button, L.T(string.Concat("Toolbar_Name_", name)));
            button.Click += Toolbar_Click;
            ToolbarPanel.Children.Add(button);
        }
        if (MenuButton.Content is FontIcon menuIcon) menuIcon.FontSize = large ? 18 : 16;
        if (large)
        {
            MenuButton.Width = 40;
            MenuButton.Height = 36;
        }
        else
        {
            MenuButton.ClearValue(FrameworkElement.WidthProperty);
            MenuButton.ClearValue(FrameworkElement.HeightProperty);
        }
        // The tab strip is 32 (Windows' window buttons); larger toolbar buttons make the row taller, the tabs stay at its foot.
        TopRow.Height = new GridLength(large ? 40 : StripHeight);
        Tabs.VerticalAlignment = large ? VerticalAlignment.Bottom : VerticalAlignment.Stretch;
    }

    private void Toolbar_Click(object sender, RoutedEventArgs e)
    {
        if (_store.Status != Core.Vault.VaultStatus.Unlocked || sender is not Button { Tag: string key } button) return;
        var writable = !_store.ReadOnly;
        string? Selected()
        {
            if (ConnectionTree.SelectedItem is TreeItem item) return item.Id;
            ShowStatus(L.T("Toolbar_SelectFirst"));
            return null;
        }
        switch (key)
        {
            case "add":
                AddButton_Click(button, e);
                break;
            case "new-folder":
                NewFolderButton_Click(button, e);
                break;
            case "search":
                SearchButton_Click(button, e);
                break;
            case "new-rdp":
                if (writable) _ = NewConnectionAsync(NodeKind.Rdp, TargetFolderId());
                break;
            case "new-ssh":
                if (writable) _ = NewConnectionAsync(NodeKind.Ssh, TargetFolderId());
                break;
            case "properties":
                if (Selected() is { } edit) _ = EditAsync(edit);
                break;
            case "copy-user":
                if (Selected() is { } user && FindNode(user) is { IsConnection: true }) CopyUsername(user);
                break;
            case "copy-pass":
                if (Selected() is { } pass && FindNode(pass) is { IsConnection: true, Password: not null }) CopyPassword(pass);
                break;
            case "delete":
                if (Selected() is { } del) _ = DeleteAsync(del);
                break;
            case "collapse":
                CollapseAll();
                break;
            case "sort":
                var menu = new MenuFlyout();
                var az = new RadioMenuFlyoutItem { Text = L.T("Tree_SortAz"), GroupName = "sort", IsChecked = Settings.Sort != "manual", IsEnabled = writable };
                az.Click += async (_, _) => await SetSortAsync("az");
                var manual = new RadioMenuFlyoutItem { Text = L.T("Tree_SortManual"), GroupName = "sort", IsChecked = Settings.Sort == "manual", IsEnabled = writable };
                manual.Click += async (_, _) => await SetSortAsync("manual");
                menu.Items.Add(az);
                menu.Items.Add(manual);
                ShowMenu(menu, button);
                break;
            case "settings":
                OpenSettings();
                break;
        }
    }

    /// <summary>Close every folder (remembered in the file, like closing them one by one).</summary>
    private void CollapseAll()
    {
        var changed = false;
        foreach (var node in _store.File.Nodes.Where(n => n.IsFolder && !n.Collapsed))
        {
            node.Collapsed = true;
            changed = true;
        }
        if (!changed) return;
        RebuildTree();
        if (!_store.ReadOnly) _ = SaveAsync();
    }
}
