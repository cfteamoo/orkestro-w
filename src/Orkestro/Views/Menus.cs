using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Orkestro.Views;

/// <summary>Menus in the size of Settings → Appearance → Compact view.</summary>
public static class Menus
{
    public static bool Compact { get; set; } = true;

    /// <summary>Give the menu's items (and those of its submenus) the compact look (App.xaml) when it is on.</summary>
    public static T Prepare<T>(T menu) where T : MenuFlyout
    {
        if (Compact) Style(menu.Items);
        return menu;
    }

    private static void Style(IList<MenuFlyoutItemBase> items)
    {
        var resources = Application.Current.Resources;
        foreach (var item in items)
        {
            var key = item switch
            {
                RadioMenuFlyoutItem => "CompactRadioMenuFlyoutItem",
                MenuFlyoutSeparator => "CompactMenuFlyoutSeparator",
                MenuFlyoutSubItem => "CompactMenuFlyoutSubItem",
                MenuFlyoutItem => "CompactMenuFlyoutItem",
                _ => null,
            };
            if (key is not null && item.Style is null && resources.TryGetValue(key, out var style)) item.Style = (Style)style;
            if (item is MenuFlyoutSubItem sub) Style(sub.Items);
        }
    }
}
