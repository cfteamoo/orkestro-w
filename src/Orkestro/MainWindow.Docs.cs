using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Orkestro.Core.Docs;
using Orkestro.Core.Model;
using Orkestro.Services;
using Orkestro.Views;

namespace Orkestro;

/// <summary>
/// "Open Documentation" (owner, 1.14; as in Orkestro X 1.1): the text file of a connection, found in the
/// folders of Settings → General → Documentation by the connection's password, then by its address.
/// </summary>
public sealed partial class MainWindow
{
    private DocsSettings? _docs;

    /// <summary>Settings → General → Documentation, kept on this computer only.</summary>
    public DocsSettings Docs => _docs ??= DocsSettings.Load(AppPaths.DocsSettingsFile);

    public void SaveDocs()
    {
        try
        {
            Docs.Save(AppPaths.DocsSettingsFile);
        }
        catch (Exception e)
        {
            Log.Error("docs settings", e);
        }
    }

    /// <summary>Find a connection's documentation and open it, or offer the files found.</summary>
    private async Task OpenDocsAsync(string id)
    {
        if (FindNode(id) is not { IsFolder: false } node) return;
        var folders = Docs.Folders;
        if (folders.Count == 0)
        {
            await Dialogs.MessageAsync(L.T("Docs_NotFound"), L.T("Docs_NoFolders"));
            return;
        }
        // Its own password only (a folder's is not inherited), never written anywhere.
        var password = DecryptPassword(node);
        var address = node.Host;
        var types = DocSearch.ParseTypes(Docs.Types);

        // "Looking for the documentation…" only when it takes a while: half a second (owner, 1.14-beta4; 0.25 s
        // showed it on every search, which takes about 0.3 s on Windows with its antivirus).
        var shown = false;
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(500);
        timer.IsRepeating = false;
        timer.Tick += (_, _) =>
        {
            shown = true;
            ShowStatus(L.T("Docs_Searching"));
        };
        timer.Start();
        DocSearchResult result;
        try
        {
            result = await Task.Run(() => DocSearch.Search(folders, types, password, address));
        }
        catch (Exception e)
        {
            timer.Stop();
            Log.Error("docs search", e);
            if (shown) StatusBar.IsOpen = false;
            return;
        }
        finally
        {
            password = null;
        }
        timer.Stop();
        if (shown) StatusBar.IsOpen = false;
        Log.Info(result.LogLine);

        if (result.Files.Count == 0)
        {
            ShowStatus(L.T("Docs_NotFound"), InfoBarSeverity.Warning);
            return;
        }
        if (result.OpenAtOnce)
        {
            OpenDocFile(result.Files[0].Path);
            return;
        }
        if (await ChooseDocAsync(node, result.Files) is { } chosen) OpenDocFile(chosen.Path);
    }

    /// <summary>Several files found: a list to choose from, the first one chosen.</summary>
    private static async Task<DocFile?> ChooseDocAsync(Node node, IReadOnlyList<DocFile> files)
    {
        var list = new ListView
        {
            SelectionMode = ListViewSelectionMode.Single,
            MaxHeight = 7 * 46 + 8, // seven rows, then it scrolls
            MinWidth = 460,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(0, 3, 0, 3),
        };
        if (Application.Current.Resources.TryGetValue("CardStrokeColorDefaultBrush", out var stroke) && stroke is Microsoft.UI.Xaml.Media.Brush b) list.BorderBrush = b;
        // The chosen row as everywhere else: a pale accent fill and an accent border, drawn by the row.
        SelectionLook.ApplyToList(list.Resources);
        foreach (var f in files) list.Items.Add(DocRow(f));
        void Paint()
        {
            foreach (var item in list.Items.OfType<ListViewItem>())
            {
                if (item.Content is not Border row) continue;
                row.Background = item.IsSelected ? SelectionLook.Fill : SelectionLook.None;
                row.BorderBrush = item.IsSelected ? SelectionLook.Border : SelectionLook.None;
            }
        }
        list.SelectionChanged += (_, _) => Paint();
        list.SelectedIndex = 0;
        Paint();

        var header = new StackPanel { Spacing = 2, Margin = new Thickness(0, 0, 0, 12) };
        var subtitle = node.Host.Length > 0 ? $"{node.Name} · {node.Host}" : node.Name;
        header.Children.Add(new TextBlock { Text = subtitle, Opacity = 0.7, TextTrimming = TextTrimming.CharacterEllipsis });
        var panel = new StackPanel();
        panel.Children.Add(header);
        panel.Children.Add(list);
        var d = new ContentDialog
        {
            Title = L.T("Docs_Several"),
            Content = panel,
            PrimaryButtonText = L.T("Docs_OpenButton"),
            CloseButtonText = L.T("Common_Cancel"),
            DefaultButton = ContentDialogButton.Primary,
        };
        var opened = false;
        list.DoubleTapped += (_, _) =>
        {
            if (list.SelectedIndex < 0) return;
            opened = true;
            d.Hide();
        };
        list.KeyDown += (_, e) =>
        {
            if (e.Key != Windows.System.VirtualKey.Enter || list.SelectedIndex < 0) return;
            e.Handled = true;
            opened = true;
            d.Hide();
        };
        d.Opened += (_, _) =>
        {
            if (list.ContainerFromIndex(0) is ListViewItem first) first.Focus(FocusState.Programmatic);
        };
        var answer = await Dialogs.ShowAsync(d);
        if ((answer == ContentDialogResult.Primary || opened) && list.SelectedIndex >= 0) return files[list.SelectedIndex];
        return null;
    }

    /// <summary>A row of the list: the file's name, what it has at the right; its folder and date under them.</summary>
    private static ListViewItem DocRow(DocFile f)
    {
        var grid = new Grid { ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.Children.Add(new TextBlock { Text = Path.GetFileName(f.Path), TextTrimming = TextTrimming.CharacterEllipsis, FontSize = FormLook.TextSize });
        var mark = new TextBlock
        {
            Text = L.T(f.Match switch
            {
                DocMatch.PasswordAndAddress => "Docs_Both",
                DocMatch.Address => "Docs_Address",
                _ => "Docs_PasswordOnly",
            }),
            FontSize = FormLook.HintSize,
            Opacity = 0.7,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(mark, 1);
        grid.Children.Add(mark);
        var when = f.ModifiedUtc.ToLocalTime().ToString("g", Orkestro.Core.Localization.Strings.Culture);
        var under = new TextBlock { Text = $"{StartCut(f.Folder, 64)} · {when}", FontSize = FormLook.HintSize, Opacity = 0.7 };
        Grid.SetRow(under, 1);
        Grid.SetColumnSpan(under, 2);
        grid.Children.Add(under);
        var row = new Border
        {
            Child = grid,
            Margin = new Thickness(4, 1, 4, 1),
            Padding = new Thickness(9, 5, 9, 6),
            CornerRadius = new CornerRadius(4),
            BorderThickness = new Thickness(1),
            Background = SelectionLook.None,
            BorderBrush = SelectionLook.None,
        };
        ToolTipService.SetToolTip(row, f.Path);
        return new ListViewItem
        {
            Content = row,
            Padding = new Thickness(0),
            MinHeight = 0,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
    }

    /// <summary>A long folder cut at its start: the end, where the file is, stays visible.</summary>
    private static string StartCut(string text, int max) => text.Length <= max ? text : "…" + text[^(max - 1)..];

    /// <summary>
    /// The file in the program Windows has for its type; a text file of a type nothing opens (no
    /// extension, .conf) in Notepad.
    /// </summary>
    private void OpenDocFile(string path)
    {
        try
        {
            if (HasProgramFor(Path.GetExtension(path)))
            {
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            else
            {
                Process.Start(new ProcessStartInfo("notepad.exe") { UseShellExecute = false, ArgumentList = { path } });
            }
        }
        catch (Exception e)
        {
            Log.Error("docs open", e);
            ShowStatus(L.T("Docs_NotFound"), InfoBarSeverity.Warning);
        }
    }

    private static bool HasProgramFor(string extension)
    {
        if (extension.Length < 2) return false;
        uint length = 0;
        // ASSOCF_INIT_IGNOREUNKNOWN: "no program" rather than the "Open with" handler.
        var hr = AssocQueryString(0x400, 2 /* ASSOCSTR_EXECUTABLE */, extension, null, null, ref length);
        return hr is 0 or 1 && length > 1; // S_OK or S_FALSE (size only)
    }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int AssocQueryString(uint flags, int str, string assoc, string? extra, [Out] char[]? result, ref uint length);
}
