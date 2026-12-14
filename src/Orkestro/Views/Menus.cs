using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace Orkestro.Views;

/// <summary>Menus are always compact (the owner's choice: no setting for it).</summary>
public static class Menus
{
    /// <summary>
    /// A menu at a point of the element, or under it. "Like old Windows": Windows' own menu
    /// (<see cref="SystemMenu"/>). Menus are separate windows, so they show over a Remote Desktop picture too.
    /// </summary>
    public static void Show(MenuFlyout menu, FrameworkElement target, Windows.Foundation.Point? at = null)
    {
        if (ClassicLook.On && SystemMenu.Show(menu, target, at)) return;
        menu.ShouldConstrainToRootBounds = false;
        Prepare(menu);
        if (at is { } p) menu.ShowAt(target, new FlyoutShowOptions { Position = p });
        else menu.ShowAt(target);
    }

    /// <summary>Give the menu's items (and those of its submenus) the compact look (App.xaml).</summary>
    public static T Prepare<T>(T menu) where T : MenuFlyout
    {
        Style(menu.Items);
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
