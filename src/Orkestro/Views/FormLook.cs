using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace Orkestro.Views;

/// <summary>
/// The look of the rows in the settings and the connection window, as in Orkestro Classic's
/// Windows look: text 14 px, rows 40 px (higher with a hint under the name), boxes 28 px high and
/// all of one width, with an even border (no dark line under text boxes), "On/Off" before the switch.
/// </summary>
public static class FormLook
{
    /// <summary>
    /// Settings → Appearance → Interface → "Optimal" (Orkestro Classic's sizes) (owner, 1.12): the sizes of
    /// its connection and settings windows (its code: ui.tsx, ConnectionDialog.tsx, SettingsDialog.tsx,
    /// styles.css). Corners and the boxes' widths stay this app's. Set from the settings (MainWindow).
    /// </summary>
    public static bool Compact { get; set; }

    public static double RowHeight => Compact ? 38 : 40;

    /// <summary>Text in boxes, lists and buttons: WinUI's 14; Orkestro Classic 13.</summary>
    public static double TextSize => Compact ? 13 : 14;

    /// <summary>Words under a row: WinUI's caption 12; Orkestro Classic 11 (lines of 15).</summary>
    public static double HintSize => Compact ? 11 : 12;

    /// <summary>The small buttons in a box (copy, show): 28 px; Orkestro Classic 24.</summary>
    public static double FieldButtonWidth => Compact ? 24 : 28;

    /// <summary>A hint's text in its size ("Optimal": 11 on lines of 15).</summary>
    public static void HintLook(TextBlock text)
    {
        if (!Compact) return;
        text.FontSize = HintSize;
        text.LineHeight = 15;
    }

    /// <summary>A button of a window's bottom (Cancel, Save, Done): "Optimal" 28 high, as wide as its words.</summary>
    public static void BottomButton(Button button, double minWidth)
    {
        if (!Compact)
        {
            button.MinWidth = minWidth;
            return;
        }
        button.MinWidth = 0;
        button.Height = 28;
        button.Padding = new Thickness(14, 0, 14, 0);
        button.FontSize = TextSize;
    }
    public const double BoxHeight = 28;
    public const double CardRadius = 8;

    /// <summary>A style of App.xaml (colours that follow the theme of the element, not of Windows).</summary>
    public static Style Styled(string key) => (Style)Application.Current.Resources[key];

    /// <summary>Resources for the element holding the rows (theme resources of Windows' own templates).</summary>
    public static void Apply(ResourceDictionary resources)
    {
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
        var grid = new Grid { ColumnSpacing = 16, RowSpacing = Compact ? 3 : 2 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = column is { } w ? new GridLength(w) : GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
        control.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(control, 1);
        grid.Children.Add(control);
        if (hint.Length > 0 || status is not null)
        {
            var under = new StackPanel { Spacing = 2 };
            if (hint.Length > 0)
            {
                var words = new TextBlock { Text = hint, Style = Styled("OrkHint"), IsTextSelectionEnabled = true };
                HintLook(words);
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
            Padding = Compact ? new Thickness(12, 6, 12, 6) : new Thickness(16, 6, 16, 7),
            MinHeight = RowHeight,
        };
    }

    /// <summary>A row of a card, with a thin line above it unless it is the first.</summary>
    public static void AddRow(Panel rows, Border row)
    {
        if (rows.Children.OfType<Border>().Any())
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
        Margin = new Thickness(0, 0, 0, Compact ? 20 : 10),
    };

    /// <summary>A box of a row: its height, text size and width (NaN: as wide as its column).</summary>
    public static void Prepare(FrameworkElement control, double width)
    {
        switch (control)
        {
            case ComboBox c:
                c.MinHeight = BoxHeight;
                c.Padding = new Thickness(Compact ? 9 : 11, 3, 0, 3);
                c.FontSize = TextSize;
                c.Width = width;
                break;
            case NumberBox n:
                n.MinHeight = BoxHeight;
                n.FontSize = TextSize;
                if (double.IsNaN(n.Width)) n.Width = width;
                break;
            case TextBox t:
                t.MinHeight = BoxHeight;
                t.FontSize = TextSize;
                t.Padding = new Thickness(Compact ? 9 : 10, 3, t.Padding.Right > 10 ? t.Padding.Right : 10, 3);
                t.Width = width;
                break;
            case PasswordBox p:
                p.MinHeight = BoxHeight;
                p.FontSize = TextSize;
                p.Padding = new Thickness(Compact ? 9 : 10, 3, p.Padding.Right > 10 ? p.Padding.Right : 10, 3);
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
        var room = 8 + buttons.Length * FieldButtonWidth;
        var left = Compact ? 9 : 10;
        switch (box)
        {
            case TextBox t:
                t.Padding = new Thickness(left, 3, room, 3);
                // Windows' own "clear" cross, shown while one types, came right over our buttons: none in these fields.
                // Its template is there once the field has been laid out: on a page not shown yet, not when it is loaded.
                void NoClearButton()
                {
                    if (Named(t, "DeleteButton") is not Button clear) return;
                    clear.Opacity = 0;
                    clear.IsHitTestVisible = false;
                    clear.MinWidth = 0;
                    clear.Width = 0;
                }
                t.Loaded += (_, _) => NoClearButton();
                t.SizeChanged += (_, _) => NoClearButton();
                t.GotFocus += (_, _) => NoClearButton();
                break;
            case PasswordBox p:
                p.Padding = new Thickness(left, 3, room, 3);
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
            b.Width = FieldButtonWidth;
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
        var word = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Style = Styled("OrkSecondaryText") };
        var toggle = Settled(new ToggleSwitch { IsOn = on, OnContent = "", OffContent = "", MinWidth = 0, Width = 40, VerticalAlignment = VerticalAlignment.Center }); // the knob only (no word after it)
        void Word() => word.Text = toggle.IsOn ? L.T("Common_On") : L.T("Common_Off");
        Word();
        toggle.Toggled += (_, _) =>
        {
            Word();
            changed(toggle.IsOn);
        };
        if (Compact)
        {
            // Orkestro Classic: "On" in 13, right-aligned in 38 px, 10 px before the switch.
            word.FontSize = TextSize;
            word.MinWidth = 38;
            word.TextAlignment = TextAlignment.Right;
        }
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Compact ? 10 : 8, HorizontalAlignment = HorizontalAlignment.Right };
        panel.Children.Add(word);
        panel.Children.Add(toggle);
        return panel;
    }

    /// <summary>
    /// A switch that shows up as it is, without "turning on" before the eyes (owner, 1.12-beta2). Windows' template
    /// fades its On look in (the "On" state's own storyboard: the fill's opacity over ControlFasterAnimationDuration)
    /// and grows the knob (the "Normal" state), every time a switch appears; the settings page and the connection
    /// window are built anew on each opening, so each opening showed it. Here the states it starts in are taken to
    /// their end at once; switching it later still animates.
    /// </summary>
    public static ToggleSwitch Settled(ToggleSwitch toggle)
    {
        void Finish()
        {
            if (VisualTreeHelper.GetChildrenCount(toggle) == 0 || VisualTreeHelper.GetChild(toggle, 0) is not FrameworkElement root) return;
            foreach (var group in VisualStateManager.GetVisualStateGroups(root))
            {
                try
                {
                    group.CurrentState?.Storyboard?.SkipToFill();
                }
                catch (Exception)
                {
                    // A storyboard that never ran has nothing to finish.
                }
            }
        }
        toggle.Loaded += (_, _) =>
        {
            Finish();
            // Once more after this pass, in case the switch set its states after its Loaded.
            toggle.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, Finish);
        };
        return toggle;
    }

    /// <summary>Check boxes 16 px square (Windows draws 20): filled with the accent and a white tick when ticked (owner, 1.12-beta2: variant A).</summary>
    public const double CheckSize = 16;

    /// <summary>
    /// A check box of <see cref="CheckSize"/>: Windows' template sets its square at 20 (CheckBoxSize, a static resource
    /// of its own); its square and the box around it are made smaller once it is shown. The tick (an animated icon)
    /// fills the box, so it gets smaller with it. Colours stay Windows' (the accent, a white tick).
    /// </summary>
    public static T SmallCheck<T>(T box) where T : CheckBox
    {
        box.Loaded += (_, _) =>
        {
            if (Named(box, "NormalRectangle") is not Rectangle square) return;
            square.Width = CheckSize;
            square.Height = CheckSize;
            if (VisualTreeHelper.GetParent(square) is FrameworkElement holder)
            {
                holder.Width = CheckSize;
                holder.Height = CheckSize;
            }
        };
        return box;
    }

    /// <summary>An element of a control's template, by its name.</summary>
    private static FrameworkElement? Named(DependencyObject root, string name)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is FrameworkElement { Name: var n } found && n == name) return found;
            if (Named(child, name) is { } deeper) return deeper;
        }
        return null;
    }
}
