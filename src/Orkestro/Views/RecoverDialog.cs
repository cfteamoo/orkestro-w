using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Orkestro.Core.Localization;
using Orkestro.Core.Vault;

namespace Orkestro.Views;

/// <summary>
/// "Restore from a backup…" on the screen of a connections file that can't be opened (1.16): the backups that can be
/// opened here, newest first, the newest one chosen; or a file from elsewhere.
/// </summary>
public static class RecoverDialog
{
    /// <summary>The backup's name in the backup folder, or that a file is to be picked. Null: cancelled.</summary>
    public static async Task<(string Name, bool FromFile)?> ChooseAsync(IReadOnlyList<BackupInfo> backups)
    {
        var panel = new StackPanel { Spacing = 12, MinWidth = 380 };
        panel.Children.Add(Dialogs.Text(L.T("Recover_Text")));
        var list = new ListView { SelectionMode = ListViewSelectionMode.Single, MaxHeight = 264 };
        SelectionLook.ApplyToList(list.Resources);
        foreach (var b in backups)
        {
            var when = new TextBlock { Text = b.Time.ToLocalTime().ToString("g", Strings.Culture) };
            var what = new TextBlock { Text = $"{SettingsView.KindText(b)} · {SettingsView.SizeText(b.Size)}", Style = FormLook.Styled("OrkSecondaryText") };
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(when);
            words.Children.Add(what);
            // The row draws its selection as every other list does: a pale accent fill and an accent border.
            var row = new Border
            {
                Child = words,
                Padding = new Thickness(12, 4, 12, 4),
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1),
                Background = SelectionLook.None,
                BorderBrush = SelectionLook.None,
            };
            list.Items.Add(new ListViewItem
            {
                Content = row,
                Tag = b.Name,
                Padding = new Thickness(0),
                MinHeight = 48,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
            });
        }
        // By the list's own selection: a row's IsSelected is not set yet for the one chosen before the dialog is drawn.
        list.SelectionChanged += (_, _) =>
        {
            foreach (var item in list.Items.OfType<ListViewItem>())
            {
                if (item.Content is not Border row) continue;
                var chosen = ReferenceEquals(item, list.SelectedItem);
                row.Background = chosen ? SelectionLook.Fill : SelectionLook.None;
                row.BorderBrush = chosen ? SelectionLook.Border : SelectionLook.None;
            }
        };
        if (backups.Count > 0)
        {
            list.SelectedIndex = 0;
            panel.Children.Add(list);
        }
        else
        {
            panel.Children.Add(new TextBlock { Text = L.T("Backup_Empty"), Style = FormLook.Styled("OrkSecondaryText") });
        }
        var answer = await Dialogs.ShowAsync(new ContentDialog
        {
            Title = L.T("Backup_RestoreTitle"),
            Content = panel,
            PrimaryButtonText = L.T("Backup_Restore"),
            IsPrimaryButtonEnabled = backups.Count > 0,
            SecondaryButtonText = L.T("Backup_RestoreFromFile"),
            CloseButtonText = L.T("Common_Cancel"),
            DefaultButton = backups.Count > 0 ? ContentDialogButton.Primary : ContentDialogButton.Secondary,
        });
        return answer switch
        {
            ContentDialogResult.Primary when list.SelectedItem is ListViewItem { Tag: string name } => (name, false),
            ContentDialogResult.Secondary => ("", true),
            _ => null,
        };
    }
}
