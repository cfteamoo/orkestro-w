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
/// The properties of a folder or connection, drawn as a window inside the main window (as in Orkestro Classic): the
/// connection's icon, name and kind at the top, its settings on tabs (General, Sign-in, Display or
/// Terminal), each group of settings rows of one card; Cancel and Save at the bottom. Changes go
/// into the node only on Save.
/// </summary>
internal sealed class ConnectionSheet : Sheet
{
    private readonly TaskCompletionSource<bool> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly MainWindow _w;
    private readonly Node _node;
    private readonly bool _isNew;
    /// <summary>Width of every box at the right of a row (Orkestro Classic: 310 px).</summary>
    private const double BoxWidth = 310;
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

    // FTP/SFTP: the protocol (field "encryption", as in Orkestro Classic) and the folder opened first.
    private static readonly string[] Protocols = ["sftp", "explicit", "implicit", "none"];
    private ComboBox? _protocol;
    private TextBox? _startDir;
    private Action<string>? _protocolChanged;

    private static int StandardPort(string protocol) => protocol switch { "sftp" => 22, "implicit" => 990, _ => 21 };

    private string ChosenProtocol => _protocol is null ? "" : Protocols[Math.Max(0, _protocol.SelectedIndex)];
    private bool _saved;

    public ConnectionSheet(MainWindow owner, Node node, bool isNew)
        : base(owner, node.IsFolder ? 520 : 600, node.IsFolder ? 340 : 540) // Orkestro Classic's size for a connection; a folder has its name and VPN
    {
        _w = owner;
        _node = node;
        _isNew = isNew;
        FormLook.Apply(Resources);
        _title = TitleOf(node, isNew);
        _error.Foreground = Dialogs.ErrorBrush();

        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // The connection's icon, name and kind ("Like old Windows": one line of 9 points with a small icon).
        var classic = ClassicLook.On;
        var header = new Grid { ColumnSpacing = classic ? 7 : 14, Margin = classic ? new Thickness(12, 10, 12, 8) : new Thickness(24, 20, 24, 12) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        // Orkestro's own icon font, as in the list.
        var icon = ConnectionIcons.Icon(ConnectionIcons.GlyphFor(node.Kind, ConnectionIcons.IsSftp(node)), classic ? 16 : 32);
        icon.Style = FormLook.Styled("OrkAccentIcon");
        icon.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(icon);
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        if (classic)
        {
            names.Orientation = Orientation.Horizontal;
            names.Spacing = 6;
            _headerName.FontSize = FormLook.ClassicFontSize;
        }
        names.Children.Add(_headerName);
        var kind = node.Kind switch
        {
            NodeKind.Folder => L.T("Editor_Folder"),
            NodeKind.Rdp => L.T("Editor_TypeRdp"),
            NodeKind.Ssh => L.T("Editor_TypeSsh"),
            _ => L.T("Editor_TypeFtp"),
        };
        names.Children.Add(new TextBlock
        {
            Text = classic ? "— " + kind : kind,
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Style = FormLook.Styled("OrkSecondaryText"),
        });
        Grid.SetColumn(names, 1);
        header.Children.Add(names);
        layout.Children.Add(header);

        BuildPages(owner.Settings);

        // The tabs, in the middle (a connection only).
        if (_tabs.Count > 1)
        {
            // "Like old Windows": tabs of older windows, side by side at the left, standing on the page
            // (over its top line: the chosen one is one with the page).
            var strip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = classic ? 0 : 2 };
            foreach (var (tab, _) in _tabs) strip.Children.Add(tab);
            var tabs = new Border
            {
                Child = strip,
                Style = FormLook.Styled("OrkTabStrip"),
                HorizontalAlignment = classic ? HorizontalAlignment.Left : HorizontalAlignment.Center,
                Margin = classic ? new Thickness(12, 0, 12, -1) : new Thickness(0, 0, 0, 14),
            };
            Grid.SetRow(tabs, 1);
            if (classic) Canvas.SetZIndex(tabs, 1);
            layout.Children.Add(tabs);
        }
        var pages = new Grid();
        foreach (var (_, page) in _tabs) pages.Children.Add(page);
        _scroll.Content = pages;
        if (classic)
        {
            // An older window's page: white, with a thin frame.
            _scroll.Padding = new Thickness(12, 10, 12, 6);
            var page = new Border
            {
                Child = _scroll,
                Background = ClassicLook.Solid(0xFFFFFF),
                BorderBrush = ClassicLook.Solid(0xD9D9D9),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(12, 0, 12, 0),
            };
            Grid.SetRow(page, 2);
            layout.Children.Add(page);
        }
        else
        {
            Grid.SetRow(_scroll, 2);
            layout.Children.Add(_scroll);
        }
        SelectTab(0);

        // The error (if any) at the left, Cancel and Save at the right.
        var footer = new Grid { ColumnSpacing = classic ? 6 : 8, Padding = classic ? new Thickness(12, 10, 12, 12) : new Thickness(20, 10, 20, 16) };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.Children.Add(_error);
        // "Like old Windows": in the order of older windows, Save first (as OK, Cancel).
        var cancel = new Button { Content = L.T("Common_Cancel"), MinWidth = classic ? 85 : 100 };
        cancel.Click += (_, _) => CloseSheet();
        Grid.SetColumn(cancel, ClassicLook.On ? 2 : 1);
        footer.Children.Add(cancel);
        var save = new Button { Content = L.T("Common_Save"), MinWidth = classic ? 85 : 100, Style = (Style)Application.Current.Resources["AccentButtonStyle"] };
        save.Click += (_, _) => Save();
        Grid.SetColumn(save, ClassicLook.On ? 1 : 2);
        footer.Children.Add(save);
        Grid.SetRow(footer, 3);
        layout.Children.Add(footer);

        Children.Add(layout);

        UpdateHeader();
    }

    /// <summary>Enter: Save, from any field of any tab (0.56; before, a number box or a list kept the key).</summary>
    protected override void OnEnter() => Save();

    public override void OnShown()
    {
        var first = _node.IsConnection && _isNew && _host is not null ? (Control)_host : _name;
        first.Focus(FocusState.Programmatic);
        if (first is TextBox tb) tb.SelectAll();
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
            // VPN in a section of its own, with a heading, as the groups of the settings (owner, 1.1).
            if (ClassicLook.On) _caption = L.T("EditorTab_Vpn");
            else
            {
                general.Children.Add(new TextBlock
                {
                    Text = L.T("EditorTab_Vpn"),
                    Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"],
                    Margin = new Thickness(2, 2, 0, 6),
                });
            }
            FolderVpnRow(Card(general));
            return;
        }
        _name.PlaceholderText = L.T("Editor_NamePlaceholder");
        Row(rows, L.T("Editor_Name"), "", _name);
        _host = new TextBox { Text = _node.Host, PlaceholderText = "server.example.test" };
        _host.TextChanged += (_, _) => UpdateHeader();
        Row(rows, L.T("Editor_Host"), "", _host);
        var ftp = _node.Kind == NodeKind.Ftp;
        if (ftp)
        {
            var current = _node.Get("encryption") ?? "explicit";
            _protocol = new ComboBox();
            foreach (var p in Protocols) _protocol.Items.Add(L.T(string.Concat("Protocol_", p)));
            _protocol.SelectedIndex = Math.Max(0, Array.IndexOf(Protocols, current));
            var plain = new TextBlock
            {
                Text = L.T("Editor_PlainWarn"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Style = FormLook.Styled("OrkSecondaryText"),
                Visibility = current == "none" ? Visibility.Visible : Visibility.Collapsed,
            };
            var previous = current;
            _protocol.SelectionChanged += (_, _) =>
            {
                var chosen = ChosenProtocol;
                // The port follows the protocol while it is the standard one.
                if (_port is not null && (double.IsNaN(_port.Value) || (int)_port.Value == StandardPort(previous))) _port.Value = StandardPort(chosen);
                previous = chosen;
                plain.Visibility = chosen == "none" ? Visibility.Visible : Visibility.Collapsed;
                _protocolChanged?.Invoke(chosen);
            };
            Row(rows, L.T("Editor_Protocol"), "", _protocol, plain);
        }
        _port = new NumberBox
        {
            Value = _node.Port,
            Minimum = 1,
            Maximum = 65535,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Hidden,
            HorizontalAlignment = HorizontalAlignment.Left,
            Width = 110,
        };
        Row(rows, L.T("Editor_Port"), "", _port);
        if (ftp)
        {
            _startDir = new TextBox { Text = _node.Get("startDir") ?? "", PlaceholderText = L.T("Editor_StartDirPlaceholder") };
            Row(rows, L.T("Editor_StartDir"), "", _startDir);
        }

        // Sign-in.
        var login = Page(L.T("EditorTab_SignIn"));
        rows = Card(login);
        _user = new TextBox { Text = _node.Username };
        Row(rows, L.T("Editor_Username"), ftp ? L.T("Editor_AnonymousHint") : "", FormLook.FieldWithButtons(_user, IconButton("", L.T("Tree_CopyUsername"), () => _w.CopyUsernameText(_user.Text.Trim()))));
        if (_node.Kind == NodeKind.Rdp)
        {
            _domain = new TextBox { Text = _node.Domain };
            Row(rows, L.T("Editor_Domain"), L.T("Editor_DomainHint"), _domain);
        }
        _password = new PasswordBox { PasswordRevealMode = PasswordRevealMode.Hidden }; // our own "show" button only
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
        Row(rows, L.T("Editor_Password"), "", FormLook.FieldWithButtons(_password, reveal, copy), PasswordStatus());

        if (_node.Kind == NodeKind.Rdp)
        {
            Heading(login, L.T("EditorGroup_Security"));
            rows = Card(login);
            OnOff(rows, "certCheck", L.T("Settings_RdpCertCheck"), L.T("Settings_RdpCertCheckHint"), s.RdpCertCheck);
            OnOff(rows, "nla", L.T("Settings_RdpNla"), L.T("Settings_RdpNlaHint"), s.RdpNla);
            var consoleOn = _node.GetBool("console") == true;
            Row(rows, L.T("Editor_Console"), L.T("Editor_ConsoleHint"), FormLook.Switch(consoleOn, on => consoleOn = on), stretch: false);
            _choices.Add(() => _node.SetBool("console", consoleOn ? true : null));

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
            Heading(display, L.T("Perf_Title"));
            rows = Card(display);
            foreach (var key in AppSettings.RdpPerfKeys) PerfChoice(rows, key, s.RdpPerf(key));
        }
        else if (ftp)
        {
            // SFTP: the server's key; FTPS: its certificate. Only the protocol's own is shown.
            Heading(login, L.T("EditorGroup_Security"));
            var heading = login.Children[^1];
            rows = Card(login);
            var keyCard = login.Children[^1];
            OnOff(rows, "hostKeyCheck", L.T("Settings_HostKeyCheck"), L.T("Settings_HostKeyCheckHint"), s.SshHostKeyCheck);
            rows = Card(login);
            var certCard = login.Children[^1];
            OnOff(rows, "certCheck", L.T("Settings_FtpsCertCheck"), L.T("Settings_FtpsCertCheckHint"), s.FtpsCertCheck);
            _protocolChanged = p =>
            {
                var sftp = p == "sftp";
                var tls = p is "explicit" or "implicit";
                keyCard.Visibility = sftp ? Visibility.Visible : Visibility.Collapsed;
                certCard.Visibility = tls ? Visibility.Visible : Visibility.Collapsed;
                heading.Visibility = sftp || tls ? Visibility.Visible : Visibility.Collapsed;
            };
            _protocolChanged(ChosenProtocol);
        }
        else if (_node.Kind == NodeKind.Ssh)
        {
            var terminal = Page(L.T("EditorTab_Terminal"));
            rows = Card(terminal);
            Choice(rows, "termTheme", L.T("Settings_TerminalTheme"), "",
                new[] { ("dark", L.T("Terminal_Dark")), ("light", L.T("Terminal_Light")), ("app", L.T("Terminal_App")) }, ConnectionEditor.TerminalThemeText(s.TerminalTheme));
            OnOff(rows, "hostKeyCheck", L.T("Settings_HostKeyCheck"), L.T("Settings_HostKeyCheckHint"), s.SshHostKeyCheck);
        }

        // VPN: the folder's (default), none, or its own (the fields of Orkestro Classic).
        var vpnPage = Page(L.T("EditorTab_Vpn"));
        rows = Card(vpnPage);
        var folderVpn = Core.Vpn.VpnPlan.FolderVpn(_w.Store.File, _node.ParentId);
        var mode = new ComboBox();
        mode.Items.Add(L.F("Editor_VpnFolder", folderVpn ?? L.T("Editor_VpnNoneName")));
        mode.Items.Add(L.T("Editor_VpnNone"));
        mode.Items.Add(L.T("Editor_VpnCustom"));
        mode.SelectedIndex = _node.Get("vpnMode") switch { "none" => 1, "custom" => 2, _ => 0 };
        Row(rows, L.T("Editor_VpnMode"), L.T("Editor_VpnHint"), WithReset(mode));
        var own = VpnServiceBox(_node.Get("vpnMode") == "custom" ? _node.Get("vpn") : null, L.T("Editor_VpnChoose"));
        own.Box.IsEnabled = mode.SelectedIndex == 2;
        mode.SelectionChanged += (_, _) => own.Box.IsEnabled = mode.SelectedIndex == 2;
        Row(rows, L.T("Editor_VpnService"), own.Count == 0 ? L.T("Editor_NoVpns") : "", own.Box);
        _choices.Add(() =>
        {
            switch (mode.SelectedIndex)
            {
                case 1:
                    _node.Set("vpnMode", "none");
                    _node.Set("vpn", null);
                    break;
                case 2 when own.Selected() is { } name:
                    _node.Set("vpnMode", "custom");
                    _node.Set("vpn", name);
                    break;
                default:
                    _node.Set("vpnMode", null);
                    _node.Set("vpn", null);
                    break;
            }
        });
    }

    /// <summary>"Saved (encrypted). Forget" under the password; "Removed on Save. Undo" after Forget.</summary>
    private FrameworkElement? PasswordStatus()
    {
        if (_node.Password is null) return null;
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        var text = new TextBlock { FontSize = 12, Style = FormLook.Styled("OrkSecondaryText"), VerticalAlignment = VerticalAlignment.Center };
        var link = new HyperlinkButton { Padding = new Thickness(0), FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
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
            Padding = ClassicLook.On ? new Thickness(10, 2, 10, 3) : new Thickness(14, 4, 14, 5),
            FontSize = ClassicLook.On ? FormLook.ClassicFontSize : 14,
            VerticalAlignment = ClassicLook.On ? VerticalAlignment.Bottom : VerticalAlignment.Center,
            BorderThickness = ClassicLook.On ? new Thickness(1, 1, 1, 0) : new Thickness(1),
            CornerRadius = new CornerRadius(ClassicLook.On ? 0 : 4),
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
            tab.Style = FormLook.Styled(on ? "OrkTabOn" : "OrkTabOff"); // the chosen tab is white, without a frame (as in Orkestro Classic)
            if (ClassicLook.On) tab.Margin = new Thickness(0, on ? 0 : 2, 0, 0); // older windows: the chosen tab a little higher
        }
        _scroll.ChangeView(null, 0, null, true);
    }

    private void Heading(StackPanel page, string text)
    {
        // "Like old Windows": the heading is the caption of the next card's group box.
        if (ClassicLook.On)
        {
            _caption = text;
            return;
        }
        page.Children.Add(new TextBlock
        {
            Text = text,
            Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"],
            Margin = new Thickness(4, 8, 0, 6),
        });
    }

    /// <summary>"Like old Windows": the caption for the next card (<see cref="Heading"/>).</summary>
    private string? _caption;

    /// <summary>A card of rows, divided by thin lines ("Like old Windows": the rows on the page, in a group box after a heading).</summary>
    private StackPanel Card(StackPanel page)
    {
        var rows = new StackPanel();
        if (ClassicLook.On)
        {
            if (_caption is { } caption) page.Children.Add(FormLook.GroupBox(caption, rows));
            else page.Children.Add(rows);
            _caption = null;
            return rows;
        }
        var card = FormLook.Card(rows);
        card.Margin = new Thickness(0, 0, 0, 12);
        page.Children.Add(card);
        return rows;
    }

    /// <summary>
    /// One setting: its name at the left and its box at the right on one line (every box of one
    /// width, as in Orkestro Classic), the hint and <paramref name="status"/> under them across the row.
    /// </summary>
    private static void Row(StackPanel rows, string label, string hint, FrameworkElement control, FrameworkElement? status = null, bool stretch = true)
    {
        if (!stretch) control.HorizontalAlignment = HorizontalAlignment.Right;
        else if (control is not NumberBox) control.HorizontalAlignment = HorizontalAlignment.Stretch;
        // Every box starts at one line on every page (owner, 1.1): the boxes without a ↺ keep its space too, so all
        // are as wide as those with one. The port too, narrow as it is (1.1-beta2).
        if (stretch && !ReferenceEquals(control.Tag, ResetTag))
            control.Margin = new Thickness(ResetWidth, control.Margin.Top, control.Margin.Right, control.Margin.Bottom);
        FormLook.Prepare(control, double.NaN);
        FormLook.AddRow(rows, FormLook.Row(label, hint, control, status, BoxWidth));
    }

    private Button IconButton(string glyph, string tip, Action click)
    {
        var b = new Button
        {
            Content = new FontIcon { Glyph = glyph, FontSize = 14 },
            Padding = new Thickness(0),
            Style = FormLook.Styled("OrkIconButton"),
            VerticalAlignment = VerticalAlignment.Center,
        };
        ToolTipService.SetToolTip(b, tip);
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>The space the ↺ takes at the left of a box that can follow the default (the box is that much narrower).</summary>
    private const double ResetWidth = 22;

    /// <summary>Marks the box of <see cref="WithReset"/>, which has the ↺ space of its own.</summary>
    private static readonly object ResetTag = new();

    /// <summary>
    /// A box whose first choice follows the default ("Default (…)", "As the folder's (…)"): a ↺ at
    /// its left while it has a value of its own puts the default back; the default shows in grey.
    /// The space for the ↺ is kept also while it is hidden: the right edges of all boxes stay in
    /// one line (as in Orkestro X, version 0.48).
    /// </summary>
    private static FrameworkElement WithReset(ComboBox box)
    {
        var reset = new Button
        {
            Content = new FontIcon { Glyph = "\uE7A7", FontSize = 12 },
            Width = ResetWidth,
            Height = FormLook.BoxHeight,
            Padding = new Thickness(0),
            Style = FormLook.Styled("OrkIconButton"),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        };
        ToolTipService.SetToolTip(reset, L.T("Editor_ResetToDefault"));
        reset.Click += (_, _) => box.SelectedIndex = 0;
        FormLook.Prepare(box, double.NaN);
        box.HorizontalAlignment = HorizontalAlignment.Stretch;
        var grid = new Grid { Tag = ResetTag };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ResetWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(box, 1);
        grid.Children.Add(reset);
        grid.Children.Add(box);
        void Update()
        {
            var own = box.SelectedIndex > 0;
            reset.Visibility = own ? Visibility.Visible : Visibility.Collapsed;
            // Only the text of the chosen item: the box itself (its frame, its arrow) stays as it is.
            if (SelectedText(box) is { } text) text.Opacity = own ? 1 : 0.6;
        }
        box.SelectionChanged += (_, _) => Update();
        box.Loaded += (_, _) => Update();
        Update();
        return grid;
    }

    /// <summary>The part of a ComboBox that shows the chosen item (WinUI's template part "ContentPresenter").</summary>
    private static ContentPresenter? SelectedText(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is ContentPresenter { Name: "ContentPresenter" } p) return p;
            if (SelectedText(child) is { } found) return found;
        }
        return null;
    }

    /// <summary>A setting the connection can take from the global one: "Default (…)" first.</summary>
    private void Choice(StackPanel rows, string key, string label, string hint, IReadOnlyList<(string Value, string Text)> items, string defaultText, bool numeric = false)
    {
        var box = new ComboBox();
        box.Items.Add(L.F("Common_Default", defaultText));
        foreach (var (_, text) in items) box.Items.Add(text);
        var current = numeric ? _node.GetInt(key)?.ToString(CultureInfo.InvariantCulture) : _node.Get(key);
        box.SelectedIndex = items.ToList().FindIndex(i => i.Value == current) + 1;
        Row(rows, label, hint, WithReset(box));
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

    /// <summary>A performance setting of the connection: "Default (…)", On or Off (field "perf", as in Orkestro Classic).</summary>
    private void PerfChoice(StackPanel rows, string key, bool global)
    {
        var box = new ComboBox();
        box.Items.Add(L.F("Common_Default", global ? L.T("Common_On") : L.T("Common_Off")));
        box.Items.Add(L.T("Common_On"));
        box.Items.Add(L.T("Common_Off"));
        var current = (_node.Json["perf"] as System.Text.Json.Nodes.JsonObject)?[key]?.ToString();
        box.SelectedIndex = current switch { "on" => 1, "off" => 2, _ => 0 };
        Row(rows, L.T(string.Concat("Perf_", key)), "", WithReset(box));
        _choices.Add(() =>
        {
            var perf = _node.Json["perf"] as System.Text.Json.Nodes.JsonObject;
            if (box.SelectedIndex == 0)
            {
                perf?.Remove(key);
                if (perf is { Count: 0 }) _node.Json.Remove("perf");
                return;
            }
            if (perf is null)
            {
                perf = new System.Text.Json.Nodes.JsonObject();
                _node.Json["perf"] = perf;
            }
            perf[key] = box.SelectedIndex == 1 ? "on" : "off";
        });
    }

    /// <summary>
    /// A list of Windows' VPN connections, with <paramref name="empty"/> first (no VPN / choose);
    /// a VPN chosen before that Windows no longer has stays in the list as "(not found)".
    /// </summary>
    private static VpnBox VpnServiceBox(string? current, string empty)
    {
        var names = Core.Vpn.WindowsVpn.List().Select(v => v.Name).ToList();
        var count = names.Count;
        var box = new ComboBox();
        box.Items.Add(empty);
        foreach (var n in names) box.Items.Add(n);
        if (!string.IsNullOrEmpty(current) && !names.Contains(current, StringComparer.OrdinalIgnoreCase))
        {
            names.Add(current);
            box.Items.Add(L.F("Editor_VpnNotFound", current));
        }
        box.SelectedIndex = string.IsNullOrEmpty(current) ? 0 : names.FindIndex(n => string.Equals(n, current, StringComparison.OrdinalIgnoreCase)) + 1;
        return new VpnBox(box, names, count);
    }

    /// <summary>A VPN list: <see cref="Box"/> has one item before the VPN names (<see cref="Selected"/>).</summary>
    private sealed record VpnBox(ComboBox Box, List<string> Names, int Count)
    {
        public string? Selected() => Box.SelectedIndex > 0 ? Names[Box.SelectedIndex - 1] : null;

        /// <summary>The VPN at <paramref name="index"/> of the names (not of the list's items).</summary>
        public string? Name(int index) => index >= 0 && index < Names.Count ? Names[index] : null;
    }

    /// <summary>
    /// A folder's VPN. A folder at the top: "No VPN" or one of Windows' VPNs. A folder inside another
    /// (Orkestro X 0.54): "As the folder above (its VPN)" — no field of its own —, "No VPN"
    /// ("vpnMode": "none": none for what is inside, whatever the folders above have) or a VPN.
    /// </summary>
    private void FolderVpnRow(StackPanel rows)
    {
        var nested = _node.ParentId is not null && _w.Store.File.Find(_node.ParentId) is not null;
        var own = _node.Get("vpn");
        var service = VpnServiceBox(own, L.T("Editor_VpnNone"));
        if (!nested)
        {
            Row(rows, L.T("Editor_VpnService"), L.T("Editor_FolderVpnHint"), service.Box);
            _choices.Add(() =>
            {
                var name = service.Selected();
                _node.Set("vpn", name);
                if (name is not null) _node.Set("vpnMode", null);
            });
            return;
        }
        var above = Core.Vpn.VpnPlan.FolderVpn(_w.Store.File, _node.ParentId);
        var box = service.Box;
        box.Items.Insert(0, L.F("Editor_VpnAbove", above ?? L.T("Editor_VpnAboveNone")));
        var none = _node.Get("vpnMode") == "none";
        var at = string.IsNullOrWhiteSpace(own) ? -1 : service.Names.FindIndex(n => string.Equals(n, own, StringComparison.OrdinalIgnoreCase));
        box.SelectedIndex = none ? 1 : at >= 0 ? at + 2 : 0;
        Row(rows, L.T("Editor_VpnService"), L.T("Editor_SubfolderVpnHint"), box);
        _choices.Add(() =>
        {
            switch (box.SelectedIndex)
            {
                case 0:
                    _node.Set("vpnMode", null);
                    _node.Set("vpn", null);
                    break;
                case 1:
                    _node.Set("vpnMode", "none");
                    _node.Set("vpn", null);
                    break;
                default:
                    _node.Set("vpn", service.Name(box.SelectedIndex - 2));
                    _node.Set("vpnMode", null);
                    break;
            }
        });
    }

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
            // The protocol before the port: the standard port depends on it.
            if (_protocol is not null) _node.Set("encryption", ChosenProtocol);
            if (_startDir is not null) _node.Set("startDir", _startDir.Text.Trim() is { Length: > 0 } dir ? dir : null);
            _node.Port = double.IsNaN(_port!.Value) ? _node.DefaultPort : (int)Math.Clamp(_port.Value, 1, 65535);
            _node.Username = _user!.Text.Trim();
            if (_domain is not null) _node.Domain = _domain.Text.Trim();
            if (_password!.Password.Length > 0) _node.Password = _w.Store.Encrypt(_password.Password);
            else if (_forget) _node.Password = null;
        }
        foreach (var apply in _choices) apply();
        _saved = true;
        CloseSheet();
    }

    private void ShowError(string text, Control focus)
    {
        _error.Text = text;
        SelectTab(0);
        focus.Focus(FocusState.Programmatic);
    }
}
