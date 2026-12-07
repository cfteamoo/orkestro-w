using Microsoft.UI.Xaml;

namespace Orkestro.Views;

/// <summary>
/// On/off switches as high as the lists beside them. Windows' switch keeps 10 px free above and
/// below it (room for a finger on a touch screen), 40 px in all, while a list is 32 px (28 in the
/// compact view): rows with a switch came out higher. The free space is a theme resource of the
/// switch's template, so it can be given here for the switches inside an element.
/// </summary>
public static class Switches
{
    public static void Fit(ResourceDictionary resources, bool compact)
    {
        // The switch itself is 20 px.
        var free = compact ? 4.0 : 6.0;
        resources["ToggleSwitchPreContentMargin"] = free;
        resources["ToggleSwitchPostContentMargin"] = free;
    }
}
