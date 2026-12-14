using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Orkestro.Views;

/// <summary>The settings, drawn as a window inside the main window, in Orkestro Classic's size (780×650): sections at the left, "Done" at the bottom.</summary>
public sealed class SettingsSheet : Sheet
{
    public SettingsSheet(MainWindow owner)
        : base(owner, 780, 650)
    {
        // "As in Orkestro Classic" (Settings → Appearance → Sizes in windows): the sections from 14 below the top.
        View = new SettingsView(owner) { Padding = new Thickness(0, FormLook.Compact ? 14 : 16, 0, 0) };
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Children.Add(View);

        _done = new Button
        {
            Content = L.T("Settings_Done"),
            Style = (Style)Application.Current.Resources["AccentButtonStyle"],
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        FormLook.BottomButton(_done, 100);
        _done.Click += (_, _) => CloseSheet();
        var footer = new Border
        {
            Child = _done,
            Padding = FormLook.Compact ? new Thickness(20, 12, 20, 12) : new Thickness(16, 12, 16, 12),
            Style = FormLook.Styled("OrkDivider"),
        };
        SetRow(footer, 1);
        Children.Add(footer);
    }

    private readonly Button _done;

    public SettingsView View { get; }

    /// <summary>Enter: Done (owner, 0.56).</summary>
    protected override void OnEnter() => CloseSheet();

    /// <summary>The keyboard comes here (Esc closes, Tab stays inside).</summary>
    public override void OnShown() => _done.Focus(FocusState.Programmatic);
}
