using System.Globalization;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Orkestro.Core.Model;
using Windows.System;

namespace Orkestro.Views;

/// <summary>
/// The properties of a folder or connection, in a window of its own (as in Orkestro Classic): the
/// connection's icon, name and kind at the top, its settings on tabs (General, Sign-in, Display or
/// Terminal), each group of settings rows of one card; Cancel and Save at the bottom. Modal: the
/// main window waits. Changes go into the node only on Save.
/// </summary>
internal sealed class ConnectionWindow : ToolWindow
{
    private readonly TaskCompletionSource<bool> _result = new();
    private readonly MainWindow _w;
    private readonly Node _node;
    private readonly bool _isNew;
    private readonly bool _compact;
    private readonly List<Action> _choices = [];
    private readonly List<(Button Tab, StackPanel Page)> _tabs = [];
    private readonly TextBlock _error = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _headerName = new() { FontSize = 18, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly ScrollViewer _scroll = new() { Padding = new Thickness(20, 0, 20, 8) };
    private readonly string _title;
    private TextBox _name = new();
    private TextBox? _host;
    private TextBox? _user;
    private TextBox? _domain;
    private NumberBox? _port;
    private PasswordBox? _password;
    private bool _forget;
    private bool _saved;
    private bool _focused;

    public ConnectionWindow(MainWindow owner, Node node, bool isNew)
        : base(owner, TitleOf(node, isNew),
            node.IsFolder ? (owner.Settings.CompactView ? 440 : 480) : (owner.Settings.CompactView ? 600 : 640),
            node.IsFolder ? (owner.Settings.CompactView ? 230 : 260) : (owner.Settings.CompactView ? 460 : 620),
            node.IsFolder ? "folder" : "connection", modal: true)
    {
        _w = owner;
        _node = node;
        _isNew = isNew;
        _compact = owner.Settings.CompactView;
        _title = TitleOf(node, isNew);
        _error.Foreground = Dialogs.ErrorBrush();

        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // The connection's icon, name and kind.
        var header = new Grid { ColumnSpacing = 14, Margin = new Thickness(24, 0, 24, _compact ? 8 : 12) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.Children.Add(new FontIcon
        {
            Glyph = node.Kind switch { NodeKind.Folder => "", NodeKind.Ssh => "", _ => "" },
            FontSize = _compact ? 26 : 32,
            Foreground = Res("AccentTextFillColorPrimaryBrush"),
            VerticalAlignment = VerticalAlignment.Center,
        });
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        if (_compact) _headerName.FontSize = 16;
        names.Children.Add(_headerName);
        names.Children.Add(new TextBlock
        {
            Text = node.Kind switch
            {
                NodeKind.Folder => L.T("Editor_Folder"),
                NodeKind.Rdp => L.T("Editor_TypeRdp"),
                NodeKind.Ssh => L.T("Editor_TypeSsh"),
                _ => L.T("Editor_TypeFtp"),
            },
            FontSize = 12,
            Foreground = Secondary(),
        });
        Grid.SetColumn(names, 1);
        header.Children.Add(names);
        layout.Children.Add(header);

        BuildPages(owner.Settings);

        // The tabs, in the middle (a connection only).
        if (_tabs.Count > 1)
        {
            var strip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
            foreach (var (tab, _) in _tabs) strip.Children.Add(tab);
            var tabs = new Border
            {
                Child = strip,
                Background = Res("SubtleFillColorSecondaryBrush"),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(3),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, _compact ? 10 : 14),
            };
            Grid.SetRow(tabs, 1);
            layout.Children.Add(tabs);
        }
        var pages = new Grid();
        foreach (var (_, page) in _tabs) pages.Children.Add(page);
        _scroll.Content = pages;
        Grid.SetRow(_scroll, 2);
        layout.Children.Add(_scroll);
        SelectTab(0);

        // The error (if any) at the left, Cancel and Save at the right.
        var footer = new Grid { ColumnSpacing = 8, Padding = new Thickness(20, 10, 20, 16) };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.Children.Add(_error);
        var cancel = new Button { Content = L.T("Common_Cancel"), MinWidth = 100 };
        cancel.Click += (_, _) => CloseWindow();
        Grid.SetColumn(cancel, 1);
        footer.Children.Add(cancel);
        var save = new Button { Content = L.T("Common_Save"), MinWidth = 100, Style = (Style)Application.Current.Resources["AccentButtonStyle"] };
        save.Click += (_, _) => Save();
        Grid.SetColumn(save, 2);
        footer.Children.Add(save);
        Grid.SetRow(footer, 3);
        layout.Children.Add(footer);

        Grid.SetRow(layout, 1);
        Body.Children.Add(layout);

        var enter = new KeyboardAccelerator { Key = VirtualKey.Enter };
        enter.Invoked += (_, e) =>
        {
            e.Handled = true;
            Save();
        };
        Body.KeyboardAccelerators.Add(enter);

        UpdateHeader();
        Activated += (_, e) =>
        {
            if (_focused || e.WindowActivationState == WindowActivationState.Deactivated) return;
            _focused = true;
            var first = _node.IsConnection && _isNew && _host is not null ? (Control)_host : _name;
            first.Focus(FocusState.Programmatic);
            if (first is TextBox tb) tb.SelectAll();
        };
    }

    /// <summary>True when saved; false when the window was closed in any other way.</summary>
    public Task<bool> Result => _result.Task;

    private static string TitleOf(Node node, bool isNew) => node.Kind switch
    {
        NodeKind.Folder => isNew ? L.T("Editor_NewFolder") : L.T("Editor_Folder"),
        NodeKind.Rdp => isNew ? L.T("Editor_NewRdp") : L.T("Editor_Rdp"),
        NodeKind.Ssh => isNew ? L.T("Editor_NewSsh") : L.T("Editor_Ssh"),
        _ => L.T("Editor_Ftp"),
    };

    protected override void OnClosed() => _result.TrySetResult(_saved);

    // ---- pages ----

    private void BuildPages(AppSettings s)
    {
        var general = Page(L.T("EditorTab_General"));
        var rows = Card(general);
        _name = new TextBox { Text = _node.Name };
        _name.TextChanged += (_, _) => UpdateHeader();
        if (_node.IsFolder)
        {
            Row(rows, L.T("Editor_Name"), "", _name);
            return;
        }
        _name.PlaceholderText = L.T("Editor_NamePlaceholder");
        Row(rows, L.T("Editor_Name"), "", _name);
        _host = new TextBox { Text = _node.Host, PlaceholderText = "server.example.test" };
        _host.TextChanged += (_, _) => UpdateHeader();
        Row(rows, L.T("Editor_Host"), "", _host);
        _port = new NumberBox
        {
            Value = _node.Port,
            Minimum = 1,
            Maximum = 65535,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Hidden,
            HorizontalAlignment = HorizontalAlignment.Left,
            Width = 110,
        };
        Row(rows, L.T("Editor_Port"), L.F("Editor_PortHint", _node.DefaultPort.ToString(CultureInfo.InvariantCulture)), _port);

        // Sign-in.
        var login = Page(L.T("EditorTab_SignIn"));
        rows = Card(login);
        _user = new TextBox { Text = _node.Username };
        Row(rows, L.T("Editor_Username"), "", WithButtons(_user, IconButton("", L.T("Tree_CopyUsername"), () => _w.CopyUsernameText(_user.Text.Trim()))));
        if (_node.Kind == NodeKind.Rdp)
        {
            _domain = new TextBox { Text = _node.Domain };
            Row(rows, L.T("Editor_Domain"), "", _domain);
        }
        _password = new PasswordBox();
        var reveal = IconButton("", L.T("Editor_ShowPassword"), () =>
        {
            if (_password.Password.Length == 0 && !_forget && _w.DecryptPassword(_node) is { } saved) _password.Password = saved;
            _password.PasswordRevealMode = _password.PasswordRevealMode == PasswordRevealMode.Visible ? PasswordRevealMode.Hidden : PasswordRevealMode.Visible;
        });
        var copy = IconButton("", L.T("Tree_CopyPassword"), () =>
        {
            var text = _password.Password.Length > 0 ? _password.Password : _forget ? null : _w.DecryptPassword(_node);
            _w.CopyPasswordText(text);
        });
        Row(rows, L.T("Editor_Password"), "", WithButtons(_password, reveal, copy), PasswordStatus());

        if (_node.Kind == NodeKind.Rdp)
        {
            Heading(login, L.T("EditorGroup_Security"));
            rows = Card(login);
            OnOff(rows, "certCheck", L.T("Settings_RdpCertCheck"), L.T("Settings_RdpCertCheckHint"), s.RdpCertCheck);
            OnOff(rows, "nla", L.T("Settings_RdpNla"), L.T("Settings_RdpNlaHint"), s.RdpNla);
            var console = new ToggleSwitch { IsOn = _node.GetBool("console") == true, OnContent = L.T("Common_On"), OffContent = L.T("Common_Off"), MinWidth = 0 };
            Row(rows, L.T("Editor_Console"), "", console, stretch: false);
            _choices.Add(() => _node.SetBool("console", console.IsOn ? true : null));

            var display = Page(L.T("EditorTab_Display"));
            rows = Card(display);
            Choice(rows, "resolution", L.T("Settings_RdpResolution"), "",
                ConnectionEditor.Resolutions.Select(r => (r, ConnectionEditor.ResolutionText(r))).ToList(), ConnectionEditor.ResolutionText(s.RdpResolution));
            Choice(rows, "zoom", L.T("Settings_RdpZoom"), "",
                ConnectionEditor.Zooms.Select(z => (z.ToString(CultureInfo.InvariantCulture), $"{z} %")).ToList(), $"{s.RdpZoom} %", numeric: true);
            OnOff(rows, "highDpi", L.T("Settings_RdpHighDpi"), "", s.RdpHighDpi);
            Heading(display, L.T("EditorGroup_Redirection"));
            rows = Card(display);
            OnOff(rows, "clipboard", L.T("Settings_RdpClipboard"), "", s.RdpClipboard);
            Choice(rows, "sound", L.T("Settings_RdpSound"), "",
                new[] { ("local", L.T("Sound_Local")), ("remote", L.T("Sound_Remote")), ("off", L.T("Sound_Off")) }, ConnectionEditor.SoundText(s.RdpSound));
        }
        else if (_node.Kind == NodeKind.Ssh)
        {
            var terminal = Page(L.T("EditorTab_Terminal"));
            rows = Card(terminal);
            Choice(rows, "termTheme", L.T("Settings_TerminalTheme"), "",
                new[] { ("dark", L.T("Terminal_Dark")), ("light", L.T("Terminal_Light")), ("app", L.T("Terminal_App")) }, ConnectionEditor.TerminalThemeText(s.TerminalTheme));
            OnOff(rows, "hostKeyCheck", L.T("Settings_HostKeyCheck"), L.T("Settings_HostKeyCheckHint"), s.SshHostKeyCheck);
        }
    }

    /// <summary>"Saved (encrypted). Forget" under the password; "Removed on Save. Undo" after Forget.</summary>
    private FrameworkElement? PasswordStatus()
    {
        if (_node.Password is null) return null;
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        var text = new TextBlock { FontSize = _compact ? 11 : 12, Foreground = Secondary(), VerticalAlignment = VerticalAlignment.Center };
        var link = new HyperlinkButton { Padding = new Thickness(0), FontSize = _compact ? 11 : 12, VerticalAlignment = VerticalAlignment.Center };
        void Show()
        {
            text.Text = _forget ? L.T("Editor_PasswordWillGo") : L.T("Editor_PasswordSaved");
            link.Content = _forget ? L.T("Editor_Undo") : L.T("Editor_Forget");
        }
        link.Click += (_, _) =>
        {
            _forget = !_forget;
            if (_forget && _password is not null) _password.Password = "";
            Show();
        };
        Show();
        line.Children.Add(text);
        line.Children.Add(link);
        return line;
    }

    private StackPanel Page(string title)
    {
        var page = new StackPanel { Visibility = Visibility.Collapsed };
        var tab = new Button
        {
            Content = title,
            Padding = new Thickness(14, 4, 14, 5),
            FontSize = _compact ? 13 : 14,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
        };
        var index = _tabs.Count;
        tab.Click += (_, _) => SelectTab(index);
        _tabs.Add((tab, page));
        return page;
    }

    private void SelectTab(int index)
    {
        for (var i = 0; i < _tabs.Count; i++)
        {
            var (tab, page) = _tabs[i];
            var on = i == index;
            page.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            tab.Background = on ? Res("ControlFillColorDefaultBrush") : Res("SubtleFillColorTransparentBrush");
            tab.BorderBrush = on ? Res("ControlStrokeColorDefaultBrush") : Res("SubtleFillColorTransparentBrush");
        }
        _scroll.ChangeView(null, 0, null, true);
    }

    private void Heading(StackPanel page, string text) => page.Children.Add(new TextBlock
    {
        Text = text,
        Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"],
        Margin = new Thickness(4, _compact ? 4 : 8, 0, _compact ? 4 : 6),
    });

    /// <summary>A card of rows, divided by thin lines.</summary>
    private StackPanel Card(StackPanel page)
    {
        var rows = new StackPanel();
        page.Children.Add(new Border
        {
            Child = rows,
            Background = Res("CardBackgroundFillColorDefaultBrush"),
            BorderBrush = Res("CardStrokeColorDefaultBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(_compact ? 4 : 6),
            Margin = new Thickness(0, 0, 0, _compact ? 8 : 12),
        });
        return rows;
    }

    /// <summary>
    /// One setting: its name (and hint) at the left, its box at the right. Compact: a lower row,
    /// the hint in the tooltip of an ⓘ; <paramref name="status"/> stays under the name anyway.
    /// </summary>
    private void Row(StackPanel rows, string label, string hint, FrameworkElement control, FrameworkElement? status = null, bool stretch = true)
    {
        var grid = new Grid { ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.3, GridUnitType.Star) });
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = _compact ? 0 : 2 };
        var name = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        if (_compact) name.FontSize = 13;
        if (_compact && hint.Length > 0)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            line.Children.Add(name);
            var info = new FontIcon { Glyph = "", FontSize = 12, Foreground = Secondary(), VerticalAlignment = VerticalAlignment.Center };
            ToolTipService.SetToolTip(info, hint);
            ToolTipService.SetToolTip(name, hint);
            line.Children.Add(info);
            left.Children.Add(line);
        }
        else
        {
            left.Children.Add(name);
            if (hint.Length > 0)
                left.Children.Add(new TextBlock { Text = hint, TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Secondary() });
        }
        if (status is not null) left.Children.Add(status);
        grid.Children.Add(left);
        control.VerticalAlignment = VerticalAlignment.Center;
        if (stretch && control is not NumberBox) control.HorizontalAlignment = HorizontalAlignment.Stretch;
        if (!stretch) control.HorizontalAlignment = HorizontalAlignment.Right;
        if (_compact) Shrink(control);
        Grid.SetColumn(control, 1);
        grid.Children.Add(control);
        var row = new Border
        {
            Child = grid,
            Padding = _compact ? new Thickness(12, 3, 12, 3) : new Thickness(16, 8, 16, 8),
            MinHeight = _compact ? 36 : 52,
        };
        if (rows.Children.Count > 0)
        {
            row.BorderThickness = new Thickness(0, 1, 0, 0);
            row.BorderBrush = Res("CardStrokeColorDefaultBrush");
        }
        rows.Children.Add(row);
    }

    /// <summary>A box with small buttons after it (copy, show).</summary>
    private static Grid WithButtons(FrameworkElement box, params Button[] buttons)
    {
        var grid = new Grid { ColumnSpacing = 4 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(box);
        for (var i = 0; i < buttons.Length; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(buttons[i], i + 1);
            grid.Children.Add(buttons[i]);
        }
        return grid;
    }

    private Button IconButton(string glyph, string tip, Action click)
    {
        var b = new Button
        {
            Content = new FontIcon { Glyph = glyph, FontSize = 14 },
            Padding = _compact ? new Thickness(6, 4, 6, 4) : new Thickness(8, 6, 8, 6),
            Background = Res("SubtleFillColorTransparentBrush"),
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        ToolTipService.SetToolTip(b, tip);
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>Lower boxes and lists for the compact view.</summary>
    private static void Shrink(FrameworkElement control)
    {
        switch (control)
        {
            case TextBox t:
                t.FontSize = 13;
                t.MinHeight = 28;
                t.Padding = new Thickness(8, 4, 8, 4);
                break;
            case PasswordBox p:
                p.FontSize = 13;
                p.MinHeight = 28;
                p.Padding = new Thickness(8, 4, 8, 4);
                break;
            case NumberBox n:
                n.FontSize = 13;
                n.MinHeight = 28;
                break;
            case ComboBox c:
                c.FontSize = 13;
                c.MinHeight = 28;
                c.Padding = new Thickness(10, 3, 0, 4);
                break;
            case Panel panel:
                foreach (var child in panel.Children.OfType<FrameworkElement>()) Shrink(child);
                break;
        }
    }

    /// <summary>A setting the connection can take from the global one: "Default (…)" first.</summary>
    private void Choice(StackPanel rows, string key, string label, string hint, IReadOnlyList<(string Value, string Text)> items, string defaultText, bool numeric = false)
    {
        var box = new ComboBox();
        box.Items.Add(L.F("Common_Default", defaultText));
        foreach (var (_, text) in items) box.Items.Add(text);
        var current = numeric ? _node.GetInt(key)?.ToString(CultureInfo.InvariantCulture) : _node.Get(key);
        box.SelectedIndex = items.ToList().FindIndex(i => i.Value == current) + 1;
        Row(rows, label, hint, box);
        _choices.Add(() =>
        {
            var i = box.SelectedIndex - 1;
            if (i < 0) _node.Json.Remove(key);
            else if (numeric) _node.SetInt(key, int.Parse(items[i].Value, CultureInfo.InvariantCulture));
            else _node.Set(key, items[i].Value);
        });
    }

    private void OnOff(StackPanel rows, string key, string label, string hint, bool global) =>
        Choice(rows, key, label, hint, new[] { ("on", L.T("Common_On")), ("off", L.T("Common_Off")) }, global ? L.T("Common_On") : L.T("Common_Off"));

    private void UpdateHeader()
    {
        var name = _name.Text.Trim();
        if (name.Length == 0 && _host is not null) name = _host.Text.Trim();
        _headerName.Text = name.Length > 0 ? name : _title;
    }

    // ---- saving ----

    private void Save()
    {
        if (_host is not null && _host.Text.Trim().Length == 0)
        {
            ShowError(L.T("Editor_HostRequired"), _host);
            return;
        }
        if (_node.IsFolder && _name.Text.Trim().Length == 0)
        {
            ShowError(L.T("Editor_NameRequired"), _name);
            return;
        }
        _node.Name = _name.Text.Trim();
        if (_node.IsConnection)
        {
            _node.Host = _host!.Text.Trim();
            if (_node.Name.Length == 0) _node.Name = _node.Host;
            _node.Port = double.IsNaN(_port!.Value) ? _node.DefaultPort : (int)Math.Clamp(_port.Value, 1, 65535);
            _node.Username = _user!.Text.Trim();
            if (_domain is not null) _node.Domain = _domain.Text.Trim();
            if (_password!.Password.Length > 0) _node.Password = _w.Store.Encrypt(_password.Password);
            else if (_forget) _node.Password = null;
            foreach (var apply in _choices) apply();
        }
        _saved = true;
        CloseWindow();
    }

    private void ShowError(string text, Control focus)
    {
        _error.Text = text;
        SelectTab(0);
        focus.Focus(FocusState.Programmatic);
    }

    private static Brush Res(string key) => (Brush)Application.Current.Resources[key];

    private static Brush Secondary() => Res("TextFillColorSecondaryBrush");
}
