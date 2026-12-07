using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Orkestro.Views;

/// <summary>The settings in a window of their own (as in Orkestro Classic): sections at the left, "Done" at the bottom.</summary>
public sealed class SettingsWindow : ToolWindow
{
    public SettingsWindow(MainWindow owner)
        : base(owner, L.T("Settings_Title"), 860, owner.Settings.CompactView ? 560 : 640, "settings", modal: false)
    {
        View = new SettingsView(owner);
        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.Children.Add(View);

        var done = new Button
        {
            Content = L.T("Settings_Done"),
            Style = (Style)Application.Current.Resources["AccentButtonStyle"],
            MinWidth = 100,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        done.Click += (_, _) => CloseWindow();
        var footer = new Border
        {
            Child = done,
            Padding = new Thickness(16, 12, 16, 12),
            BorderThickness = new Thickness(0, 1, 0, 0),
            BorderBrush = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["DividerStrokeColorDefaultBrush"],
        };
        Grid.SetRow(footer, 1);
        layout.Children.Add(footer);
        Grid.SetRow(layout, 1);
        Body.Children.Add(layout);
    }

    public SettingsView View { get; }
}
