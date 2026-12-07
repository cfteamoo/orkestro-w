using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Orkestro.Views;

/// <summary>The settings, drawn as a window inside the main window (as in Orkestro Classic): sections at the left, "Done" at the bottom.</summary>
public sealed class SettingsSheet : Sheet
{
    public SettingsSheet(MainWindow owner)
        : base(owner, 860, owner.Settings.CompactView ? 560 : 640)
    {
        View = new SettingsView(owner) { Padding = new Thickness(0, 16, 0, 0) };
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Children.Add(View);

        _done = new Button
        {
            Content = L.T("Settings_Done"),
            Style = (Style)Application.Current.Resources["AccentButtonStyle"],
            MinWidth = 100,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        _done.Click += (_, _) => CloseSheet();
        var footer = new Border
        {
            Child = _done,
            Padding = new Thickness(16, 12, 16, 12),
            BorderThickness = new Thickness(0, 1, 0, 0),
            BorderBrush = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["DividerStrokeColorDefaultBrush"],
        };
        SetRow(footer, 1);
        Children.Add(footer);
    }

    private readonly Button _done;

    public SettingsView View { get; }

    /// <summary>The keyboard comes here (Esc closes, Tab stays inside).</summary>
    public override void OnShown() => _done.Focus(FocusState.Programmatic);
}
