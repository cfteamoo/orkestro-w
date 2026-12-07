using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Orkestro.Views;

/// <summary>
/// The look of the rows in the settings and the connection window, as in Orkestro Classic's
/// Windows look: text 14 px, rows 40 px (higher with a hint under the name), boxes 28 px high and
/// all of one width, with an even border (no dark line under text boxes), "On/Off" before the switch.
/// </summary>
public static class FormLook
{
    public const double RowHeight = 40;
    public const double BoxHeight = 28;
    public const double CardRadius = 8;

    /// <summary>Resources for the element holding the rows (theme resources of Windows' own templates).</summary>
    public static void Apply(ResourceDictionary resources)
    {
        // Windows' switch keeps 10 px free above and below it (room for a finger): 28 px in all, as a box.
        resources["ToggleSwitchPreContentMargin"] = 4.0;
        resources["ToggleSwitchPostContentMargin"] = 4.0;
        // Text boxes under the mouse keep the even border of the lists.
        if (Application.Current.Resources.TryGetValue("ControlElevationBorderBrush", out var even))
        {
            resources["TextControlBorderBrushPointerOver"] = even;
        }
    }

    /// <summary>A box of a row: its height, text size and width (NaN: as wide as its column).</summary>
    public static void Prepare(FrameworkElement control, double width)
    {
        switch (control)
        {
            case ComboBox c:
                c.MinHeight = BoxHeight;
                c.Padding = new Thickness(11, 3, 0, 3);
                c.Width = width;
                break;
            case NumberBox n:
                n.MinHeight = BoxHeight;
                if (double.IsNaN(n.Width)) n.Width = width;
                Even(n);
                break;
            case TextBox t:
                t.MinHeight = BoxHeight;
                t.Padding = new Thickness(10, 3, t.Padding.Right > 10 ? t.Padding.Right : 10, 3);
                t.Width = width;
                Even(t);
                break;
            case PasswordBox p:
                p.MinHeight = BoxHeight;
                p.Padding = new Thickness(10, 3, p.Padding.Right > 10 ? p.Padding.Right : 10, 3);
                p.Width = width;
                Even(p);
                break;
            case Grid { Tag: "field" } g:
                g.Width = width;
                foreach (var child in g.Children.OfType<FrameworkElement>()) Prepare(child, double.NaN);
                break;
        }
    }

    /// <summary>
    /// The even border of the lists for a text box (Windows draws text boxes with a dark line at
    /// the bottom); a number box's text box too, once it is made.
    /// </summary>
    private static void Even(Control control)
    {
        if (!Application.Current.Resources.TryGetValue("ControlElevationBorderBrush", out var b) || b is not Brush even) return;
        if (control is TextBox or PasswordBox) control.BorderBrush = even;
        control.Loaded += (_, _) =>
        {
            foreach (var inner in Descendants(control).OfType<TextBox>()) inner.BorderBrush = even;
        };
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        var n = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < n; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var d in Descendants(child)) yield return d;
        }
    }

    /// <summary>A text box with small buttons inside it at the right (copy, show), as in Orkestro Classic.</summary>
    public static Grid FieldWithButtons(Control box, params Button[] buttons)
    {
        var grid = new Grid { Tag = "field" };
        var room = 8 + buttons.Length * 28;
        switch (box)
        {
            case TextBox t:
                t.Padding = new Thickness(10, 3, room, 3);
                break;
            case PasswordBox p:
                p.Padding = new Thickness(10, 3, room, 3);
                break;
        }
        grid.Children.Add(box);
        var strip = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0),
        };
        foreach (var b in buttons)
        {
            b.Width = 28;
            b.Height = 22;
            b.Padding = new Thickness(0);
            strip.Children.Add(b);
        }
        grid.Children.Add(strip);
        return grid;
    }

    /// <summary>An on/off switch with "On" / "Off" before it (Windows puts the word after it).</summary>
    public static StackPanel Switch(bool on, Action<bool> changed)
    {
        var word = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"] };
        var toggle = new ToggleSwitch { IsOn = on, OnContent = "", OffContent = "", MinWidth = 0, Width = 40, VerticalAlignment = VerticalAlignment.Center }; // the knob only (no word after it)
        void Word() => word.Text = toggle.IsOn ? L.T("Common_On") : L.T("Common_Off");
        Word();
        toggle.Toggled += (_, _) =>
        {
            Word();
            changed(toggle.IsOn);
        };
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        panel.Children.Add(word);
        panel.Children.Add(toggle);
        return panel;
    }
}
