using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Orkestro.Core.Model;
using Orkestro.Core.Rdm;
using Orkestro.Core.Share;
using Orkestro.Services;
using TreeOps = Orkestro.Core.Model.Tree;

namespace Orkestro.Views;

/// <summary>Where to import and which of the file's folders (null: everything in the file).</summary>
public sealed record ImportChoice(string? TargetId, IReadOnlySet<string>? Folders);

/// <summary>Which folders to export (null: the whole tree) and the share file's password (null for .rdm).</summary>
public sealed record ExportChoice(IReadOnlySet<string>? Folders, string? Password);

/// <summary>
/// The import and export windows of Orkestro Classic (RdmDialogs.tsx): where to import (the top or
/// any folder), everything in the file or the checked folders; the whole tree or the checked
/// folders to export, and for an Orkestro file its password. Checking a folder checks everything
/// inside it; a folder inside can then be unchecked on its own.
/// </summary>
public static class TransferDialogs
{
    private sealed record Row(string Key, string Name, string? Parent, int Depth);

    /// <param name="preview">What the import would do for a place and the checked folders: the connections it changes (0.63),
    /// the file's VPNs this computer has not (0.64).</param>
    public static async Task<ImportChoice?> ImportAsync(string title, string fileInfo, IReadOnlyList<Node> nodes, string sort, IReadOnlyList<ShareEntry> entries, string? target,
        Func<string?, IReadOnlySet<string>?, ImportPreview> preview)
    {
        var panel = new StackPanel { Spacing = 12, MinWidth = 420 };
        panel.Children.Add(Secondary(fileInfo));

        var where = new ComboBox { Header = L.T("Transfer_Where"), HorizontalAlignment = HorizontalAlignment.Stretch };
        var ids = new List<string?> { null };
        where.Items.Add(L.T("Transfer_Root"));
        void AddFolders(string? parentId, int depth)
        {
            foreach (var f in TreeOps.ChildrenOf(nodes, parentId, sort).Where(n => n.IsFolder))
            {
                ids.Add(f.Id);
                where.Items.Add(new string(' ', depth + 1) + f.Name);
                AddFolders(f.Id, depth + 1);
            }
        }
        AddFolders(null, 0);
        where.SelectedIndex = Math.Max(0, ids.IndexOf(target));
        panel.Children.Add(where);

        var rows = Rows(ShareSelect.FolderList(entries).Select(f => (f.Key, f.Name, f.Parent)));
        var list = new Checklist(rows, rows.Select(r => r.Key));
        var mode = Mode(L.T("Transfer_WhatImport"), L.T("Transfer_AllFile"), L.T("Transfer_Checked"), false, list.View);
        panel.Children.Add(mode.View);
        // Before anything is imported: the connections already in the tree that it will change (as Orkestro X 0.42).
        var changes = Secondary("");
        changes.Visibility = Visibility.Collapsed;
        panel.Children.Add(changes);
        void UpdateChanges()
        {
            var p = preview(ids[Math.Max(0, where.SelectedIndex)], mode.Checked() ? new HashSet<string>(list.Checked) : null);
            var lines = new List<string>();
            if (p.Updated.Count > 0)
            {
                const int shown = 6;
                lines.Add(L.P("Transfer_WillChange", p.Updated.Count));
                lines.AddRange(p.Updated.Take(shown).Select(n => "• " + string.Join(" › ", TreeOps.Ancestry(nodes, n.Id).Select(a => a.Name))));
                if (p.Updated.Count > shown) lines.Add(L.P("Transfer_WillChangeMore", p.Updated.Count - shown));
            }
            // The file's VPNs Windows has not here: what would use them gets none (0.64).
            if (p.MissingVpns.Count > 0) lines.Add(L.F("Transfer_VpnMissing", string.Join(", ", p.MissingVpns.Select(v => string.Concat("«", v, "»")))));
            changes.Visibility = lines.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            changes.Text = string.Join("\n", lines);
        }
        where.SelectionChanged += (_, _) => UpdateChanges();
        mode.Changed += UpdateChanges;
        list.Changed += UpdateChanges;
        UpdateChanges();

        var error = Error();
        panel.Children.Add(error);

        var d = Dialog(title, panel, L.T("Transfer_ImportButton"));
        d.PrimaryButtonClick += (_, args) =>
        {
            if (!mode.Checked() || list.Checked.Count > 0) return;
            args.Cancel = true;
            Show(error, L.T("Transfer_NoneChecked"));
        };
        if (await Dialogs.ShowAsync(d) != ContentDialogResult.Primary) return null;
        return new ImportChoice(ids[Math.Max(0, where.SelectedIndex)], mode.Checked() ? new HashSet<string>(list.Checked) : null);
    }

    /// <param name="share">An Orkestro file (with its password) or a Remote Desktop Manager one.</param>
    /// <param name="folderId">Opened from this folder's menu: it is checked, and said so.</param>
    public static async Task<ExportChoice?> ExportAsync(bool share, IReadOnlyList<Node> nodes, string sort, string? folderId)
    {
        var panel = new StackPanel { Spacing = 12, MinWidth = 420 };
        var what = Secondary("");
        panel.Children.Add(what);

        var rows = new List<Row>();
        void AddFolders(string? parentId, int depth)
        {
            foreach (var f in TreeOps.ChildrenOf(nodes, parentId, sort).Where(n => n.IsFolder))
            {
                rows.Add(new Row(f.Id, f.Name, parentId, depth));
                AddFolders(f.Id, depth + 1);
            }
        }
        AddFolders(null, 0);
        var folderKeys = rows.Select(r => r.Key).ToHashSet();
        var start = folderId is null ? new List<string>() : TreeOps.DescendantIds(nodes, folderId).Where(folderKeys.Contains).Append(folderId).ToList();
        var list = new Checklist(rows, start);
        var mode = Mode(L.T("Transfer_WhatExport"), L.T("Transfer_AllTree"), L.T("Transfer_Checked"), folderId is not null, list.View);
        panel.Children.Add(mode.View);

        // What goes into the file, said in words: one folder (from its menu), the checked ones, or everything.
        var folderName = folderId is not null ? nodes.FirstOrDefault(n => n.Id == folderId)?.Name : null;
        var startSet = new HashSet<string>(start);
        void UpdateWhat()
        {
            what.Text = !mode.Checked() ? L.T("Transfer_AllTree")
                : folderName is not null && list.Checked.SetEquals(startSet) ? L.F("Transfer_FolderAndInside", folderName)
                : L.F("Transfer_CheckedCount", list.Checked.Count);
        }
        list.Changed += UpdateWhat;
        mode.Changed += UpdateWhat;
        UpdateWhat();

        PasswordBox? first = null, second = null;
        if (share)
        {
            panel.Children.Add(Secondary(L.T("Share_PasswordHint")));
            first = new PasswordBox { Header = L.T("Common_Password") };
            second = new PasswordBox { Header = L.T("Common_PasswordAgain") };
            panel.Children.Add(first);
            panel.Children.Add(second);
        }
        var error = Error();
        panel.Children.Add(error);

        var d = Dialog(share ? L.T("Share_ExportTitle") : L.T("Transfer_ExportRdmTitle"), panel, L.T("Share_ExportButton"));
        d.PrimaryButtonClick += (_, args) =>
        {
            string? problem = mode.Checked() && list.Checked.Count == 0 ? L.T("Transfer_NoneChecked")
                : first is null || second is null ? null
                : first.Password.Length < ShareFile.MinPasswordLength ? L.T("Share_TooShort")
                : first.Password != second.Password ? L.T("Common_PasswordsDiffer")
                : null;
            if (problem is null) return;
            args.Cancel = true;
            Show(error, problem);
        };
        // Opened from a folder: the list shows it.
        if (folderId is not null) d.Opened += (_, _) => list.BringIntoView(folderId);
        if (await Dialogs.ShowAsync(d) != ContentDialogResult.Primary) return null;
        return new ExportChoice(mode.Checked() ? new HashSet<string>(list.Checked) : null, first?.Password);
    }

    private static List<Row> Rows(IEnumerable<(string Key, string Name, string? Parent)> folders)
    {
        var depth = new Dictionary<string, int>();
        var rows = new List<Row>();
        foreach (var (key, name, parent) in folders)
        {
            var d = parent is not null && depth.TryGetValue(parent, out var p) ? p + 1 : 0;
            depth[key] = d;
            rows.Add(new Row(key, name, parent, d));
        }
        return rows;
    }

    private sealed class ModeChoice(FrameworkElement view, RadioButton checkedOnes)
    {
        public FrameworkElement View { get; } = view;

        public bool Checked() => checkedOnes.IsChecked == true;

        public event Action? Changed;

        public void Raise() => Changed?.Invoke();
    }

    /// <summary>"Everything" or "The checked folders", the folders' list under it while the second is on.</summary>
    private static ModeChoice Mode(string header, string all, string some, bool startChecked, FrameworkElement list)
    {
        var group = Guid.NewGuid().ToString("N");
        var allButton = new RadioButton { Content = all, GroupName = group, IsChecked = !startChecked, MinWidth = 0 };
        var someButton = new RadioButton { Content = some, GroupName = group, IsChecked = startChecked, MinWidth = 0 };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
        buttons.Children.Add(allButton);
        buttons.Children.Add(someButton);
        var panel = new StackPanel { Spacing = 4 };
        panel.Children.Add(new TextBlock { Text = header });
        panel.Children.Add(buttons);
        panel.Children.Add(list);
        var choice = new ModeChoice(panel, someButton);
        list.Visibility = startChecked ? Visibility.Visible : Visibility.Collapsed;
        void Update()
        {
            list.Visibility = someButton.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            choice.Raise();
        }
        allButton.Checked += (_, _) => Update();
        someButton.Checked += (_, _) => Update();
        return choice;
    }

    /// <summary>Folders with check boxes; checking one checks everything inside it.</summary>
    private sealed class Checklist
    {
        private readonly List<Row> _rows;
        private readonly Dictionary<string, CheckBox> _boxes = [];
        private readonly ScrollViewer _scroll;
        private bool _updating;

        public HashSet<string> Checked { get; }

        public FrameworkElement View { get; }

        public event Action? Changed;

        public Checklist(List<Row> rows, IEnumerable<string> start)
        {
            _rows = rows;
            Checked = new HashSet<string>(start);
            var panel = new StackPanel();
            if (rows.Count == 0)
            {
                panel.Children.Add(Secondary(L.T("Transfer_NoFolders")));
                _scroll = new ScrollViewer();
                View = panel;
                return;
            }
            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 4 };
            var all = new HyperlinkButton { Content = L.T("Transfer_SelectAll") };
            var none = new HyperlinkButton { Content = L.T("Transfer_ClearAll") };
            all.Click += (_, _) => SetAll(true);
            none.Click += (_, _) => SetAll(false);
            actions.Children.Add(all);
            actions.Children.Add(none);
            panel.Children.Add(actions);
            var items = new StackPanel();
            foreach (var row in rows)
            {
                var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
                content.Children.Add(ConnectionIcons.Icon(ConnectionIcons.Folder, 14));
                content.Children.Add(new TextBlock { Text = row.Name, TextTrimming = TextTrimming.CharacterEllipsis });
                var box = FormLook.SmallCheck(new CheckBox
                {
                    Content = content,
                    IsChecked = Checked.Contains(row.Key),
                    Margin = new Thickness(row.Depth * 18, 0, 0, 0),
                    MinHeight = 28,
                    Padding = new Thickness(6, 0, 0, 0),
                });
                var key = row.Key;
                box.Checked += (_, _) => Toggle(key, true);
                box.Unchecked += (_, _) => Toggle(key, false);
                _boxes[key] = box;
                items.Children.Add(box);
            }
            _scroll = new ScrollViewer { Content = items, MaxHeight = 240 };
            panel.Children.Add(_scroll);
            View = panel;
        }

        public void BringIntoView(string key)
        {
            if (_boxes.TryGetValue(key, out var box)) box.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0 });
        }

        private IEnumerable<string> Inside(string key)
        {
            foreach (var row in _rows.Where(r => r.Parent == key))
            {
                yield return row.Key;
                foreach (var deeper in Inside(row.Key)) yield return deeper;
            }
        }

        private void Toggle(string key, bool on)
        {
            if (_updating) return;
            _updating = true;
            foreach (var k in Inside(key).Prepend(key))
            {
                if (on) Checked.Add(k);
                else Checked.Remove(k);
                if (_boxes.TryGetValue(k, out var b)) b.IsChecked = on;
            }
            _updating = false;
            Changed?.Invoke();
        }

        private void SetAll(bool on)
        {
            _updating = true;
            foreach (var (k, b) in _boxes)
            {
                if (on) Checked.Add(k);
                else Checked.Remove(k);
                b.IsChecked = on;
            }
            _updating = false;
            Changed?.Invoke();
        }
    }

    private static ContentDialog Dialog(string title, FrameworkElement content, string ok) => new()
    {
        Title = title,
        Content = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
        PrimaryButtonText = ok,
        CloseButtonText = L.T("Common_Cancel"),
        DefaultButton = ContentDialogButton.Primary,
    };

    private static TextBlock Secondary(string text) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        Style = FormLook.Styled("OrkSecondaryText"),
    };

    private static TextBlock Error() => new() { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, Foreground = Dialogs.ErrorBrush() };

    private static void Show(TextBlock error, string text)
    {
        error.Text = text;
        error.Visibility = Visibility.Visible;
    }
}
