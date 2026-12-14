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
    public static double RowHeight => ClassicLook.On ? 26 : 40;

    /// <summary>Lists and boxes: 28 px; "Like old Windows" 23, as older windows' boxes.</summary>
    public static double BoxHeight => ClassicLook.On ? 23 : 28;

    /// <summary>"Like old Windows": the text of older windows, 9 points.</summary>
    public const double ClassicFontSize = 12;

    /// <summary>Marks the holder of a "Like old Windows" check box (<see cref="Switch"/>): its row puts the name next to it.</summary>
    private const string CheckTag = "check";
    public const double CardRadius = 8;

    /// <summary>A style of App.xaml (colours that follow the theme of the element, not of Windows).</summary>
    public static Style Styled(string key) => (Style)Application.Current.Resources[key];

    /// <summary>Resources for the element holding the rows (theme resources of Windows' own templates).</summary>
    public static void Apply(ResourceDictionary resources)
    {
        // "Like old Windows": the program's own thin frames (ClassicLook), not these.
        if (ClassicLook.On) return;
        // Windows' switch keeps 10 px free above and below it (room for a finger): 28 px in all, as a box.
        resources["ToggleSwitchPreContentMargin"] = 4.0;
        resources["ToggleSwitchPostContentMargin"] = 4.0;
        // Text boxes (number boxes too) with the even border of the lists: Windows draws them with a
        // dark line at the bottom. Per theme: the light theme's border is dark, the dark theme's light.
        resources.ThemeDictionaries["Light"] = EvenBorder(Windows.UI.Color.FromArgb(0x0f, 0, 0, 0), Windows.UI.Color.FromArgb(0x29, 0, 0, 0));
        resources.ThemeDictionaries["Default"] = EvenBorder(Windows.UI.Color.FromArgb(0x12, 0xff, 0xff, 0xff), Windows.UI.Color.FromArgb(0x18, 0xff, 0xff, 0xff));
        resources.ThemeDictionaries["Dark"] = EvenBorder(Windows.UI.Color.FromArgb(0x12, 0xff, 0xff, 0xff), Windows.UI.Color.FromArgb(0x18, 0xff, 0xff, 0xff));
    }

    /// <summary>The lists' border (ControlElevationBorderBrush): even, a little stronger at the very bottom.</summary>
    private static ResourceDictionary EvenBorder(Windows.UI.Color stroke, Windows.UI.Color bottom)
    {
        Brush Make()
        {
            var b = new LinearGradientBrush { StartPoint = new Windows.Foundation.Point(0, 0), EndPoint = new Windows.Foundation.Point(0, 1) };
            b.GradientStops.Add(new GradientStop { Color = stroke, Offset = 0 });
            b.GradientStops.Add(new GradientStop { Color = stroke, Offset = 0.94 });
            b.GradientStops.Add(new GradientStop { Color = bottom, Offset = 0.95 });
            b.GradientStops.Add(new GradientStop { Color = bottom, Offset = 1 });
            return b;
        }
        return new ResourceDictionary
        {
            ["TextControlBorderBrush"] = Make(),
            ["TextControlBorderBrushPointerOver"] = Make(),
        };
    }

    /// <summary>
    /// A row: the name at the left and the box at the right on one line, the hint (and a status
    /// line) under them across the whole row, as in Orkestro Classic. <paramref name="column"/>:
    /// a fixed width for the box column (null: as wide as the box).
    /// </summary>
    public static Border Row(string label, string hint, FrameworkElement control, FrameworkElement? status, double? column)
    {
        var classic = ClassicLook.On;
        var grid = new Grid { ColumnSpacing = classic ? 8 : 16, RowSpacing = 2 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = column is { } w ? new GridLength(w) : GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        if (classic && control is Panel { Tag: CheckTag } holder && holder.Children.OfType<CheckBox>().FirstOrDefault() is { } check)
        {
            // An older window's check box: the box, then the setting's name.
            check.Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, FontSize = ClassicFontSize };
            holder.HorizontalAlignment = HorizontalAlignment.Left;
            Grid.SetColumnSpan(holder, 2);
        }
        else
        {
            // Older windows: "Name:" in 9 points.
            var name = new TextBlock { Text = classic ? WithColon(label) : label, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            if (classic) name.FontSize = ClassicFontSize;
            grid.Children.Add(name);
            Grid.SetColumn(control, 1);
        }
        control.VerticalAlignment = VerticalAlignment.Center;
        grid.Children.Add(control);
        if (hint.Length > 0 || status is not null)
        {
            var under = new StackPanel { Spacing = 2 };
            if (hint.Length > 0)
            {
                var words = new TextBlock { Text = hint, Style = Styled("OrkHint"), IsTextSelectionEnabled = true };
                if (classic) words.FontSize = ClassicFontSize - 0.5;
                under.Children.Add(words);
            }
            if (status is not null) under.Children.Add(status);
            Grid.SetRow(under, 1);
            Grid.SetColumnSpan(under, 2);
            grid.Children.Add(under);
        }
        return new Border
        {
            Child = grid,
            Padding = classic ? new Thickness(0, 2, 0, 3) : new Thickness(16, 6, 16, 7),
            MinHeight = RowHeight,
        };
    }

    /// <summary>"Name:" — a field's name in older windows ends with a colon.</summary>
    public static string WithColon(string label)
    {
        var text = label.TrimEnd();
        return text.Length == 0 || text.EndsWith(':') || text.EndsWith('?') || text.EndsWith('…') ? label : text + ":";
    }

    /// <summary>"Like old Windows": a frame with its caption on its top line (a group box of older windows).</summary>
    public static FrameworkElement GroupBox(string caption, UIElement content)
    {
        var holder = new Grid { Margin = new Thickness(0, 4, 0, 8) };
        holder.Children.Add(new Border
        {
            BorderBrush = ClassicLook.Solid(0xDCDCDC),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 8, 0, 0),
            Padding = new Thickness(10, 12, 10, 4),
            Child = content,
        });
        holder.Children.Add(new Border
        {
            Background = ClassicLook.Solid(0xFFFFFF),
            Padding = new Thickness(3, 0, 3, 0),
            Margin = new Thickness(8, 0, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Child = new TextBlock { Text = caption, FontSize = ClassicFontSize },
        });
        return holder;
    }

    /// <summary>A row of a card, with a thin line above it unless it is the first.</summary>
    public static void AddRow(Panel rows, Border row)
    {
        // Older windows have no lines between their rows.
        if (!ClassicLook.On && rows.Children.OfType<Border>().Any())
        {
            row.Style = Styled("OrkRowLine");
            row.BorderThickness = new Thickness(0, 1, 0, 0);
        }
        rows.Children.Add(row);
    }

    /// <summary>A card holding rows.</summary>
    public static Border Card(Panel rows) => new()
    {
        Child = rows,
        Style = Styled("OrkCard"),
        Margin = new Thickness(0, 0, 0, 10),
    };

    /// <summary>A box of a row: its height, text size and width (NaN: as wide as its column).</summary>
    public static void Prepare(FrameworkElement control, double width)
    {
        switch (control)
        {
            case ComboBox c:
                c.MinHeight = BoxHeight;
                c.Padding = ClassicLook.On ? new Thickness(6, 1, 0, 1) : new Thickness(11, 3, 0, 3);
                c.Width = width;
                break;
            case NumberBox n:
                n.MinHeight = BoxHeight;
                if (double.IsNaN(n.Width)) n.Width = width;
                break;
            case TextBox t:
                t.MinHeight = BoxHeight;
                t.Padding = ClassicLook.On ? new Thickness(5, 2, t.Padding.Right > 10 ? t.Padding.Right : 5, 2) : new Thickness(10, 3, t.Padding.Right > 10 ? t.Padding.Right : 10, 3);
                t.Width = width;
                break;
            case PasswordBox p:
                p.MinHeight = BoxHeight;
                p.Padding = ClassicLook.On ? new Thickness(5, 2, p.Padding.Right > 10 ? p.Padding.Right : 5, 2) : new Thickness(10, 3, p.Padding.Right > 10 ? p.Padding.Right : 10, 3);
                p.Width = width;
                break;
            case Grid { Tag: "field" } g:
                g.Width = width;
                foreach (var child in g.Children.OfType<FrameworkElement>()) Prepare(child, double.NaN);
                break;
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
                t.Padding = ClassicLook.On ? new Thickness(5, 2, room, 2) : new Thickness(10, 3, room, 3);
                break;
            case PasswordBox p:
                p.Padding = ClassicLook.On ? new Thickness(5, 2, room, 2) : new Thickness(10, 3, room, 3);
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
        if (ClassicLook.On)
        {
            // "Like old Windows": a check box; its row puts the setting's name after it (Row).
            var check = new CheckBox { IsChecked = on, MinWidth = 0, VerticalAlignment = VerticalAlignment.Center };
            check.Checked += (_, _) => changed(true);
            check.Unchecked += (_, _) => changed(false);
            var holder = new StackPanel { Orientation = Orientation.Horizontal, Tag = CheckTag, HorizontalAlignment = HorizontalAlignment.Right };
            holder.Children.Add(check);
            return holder;
        }
        var word = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Style = Styled("OrkSecondaryText") };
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
