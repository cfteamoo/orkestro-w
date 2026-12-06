using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Orkestro.Core.Model;

namespace Orkestro.Views;

/// <summary>The properties of a folder or connection. Changes go into the given node only on Save.</summary>
public static class ConnectionEditor
{
    public static readonly string[] Resolutions = ["window", "1280x720", "1366x768", "1600x900", "1920x1080", "2560x1440"];
    public static readonly int[] Zooms = [50, 75, 90, 100, 110, 125, 150, 175, 200];

    public static async Task<bool> EditAsync(MainWindow w, Node node, bool isNew)
    {
        var s = w.Settings;
        var compact = s.CompactView;
        var panel = new StackPanel { Spacing = compact ? 6 : 12, MinWidth = compact ? 420 : 380 };
        var form = new Form(compact);
        var name = new TextBox { Text = node.Name };
        form.Add(panel, L.T("Editor_Name"), name);

        TextBox? host = null, user = null, domain = null;
        NumberBox? port = null;
        PasswordBox? password = null;
        CheckBox? forget = null;
        var choices = new List<Action>();

        if (node.IsConnection)
        {
            name.PlaceholderText = L.T("Editor_NamePlaceholder");
            var hostRow = new Grid { ColumnSpacing = compact ? 6 : 8 };
            hostRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hostRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(compact ? 70 : 110) });
            host = new TextBox { Text = node.Host, PlaceholderText = "server.example.test" };
            port = new NumberBox { Value = node.Port, Minimum = 1, Maximum = 65535, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Hidden };
            if (!compact)
            {
                host.Header = L.T("Editor_Host");
                port.Header = L.T("Editor_Port");
            }
            else
            {
                ToolTipService.SetToolTip(port, L.T("Editor_Port"));
            }
            Grid.SetColumn(port, 1);
            hostRow.Children.Add(host);
            hostRow.Children.Add(port);
            form.Add(panel, compact ? L.T("Editor_Host") : null, hostRow);

            user = new TextBox { Text = node.Username };
            form.Add(panel, L.T("Editor_Username"), user);
            if (node.Kind == NodeKind.Rdp)
            {
                domain = new TextBox { Text = node.Domain };
                form.Add(panel, L.T("Editor_Domain"), domain);
            }
            password = new PasswordBox { PlaceholderText = node.Password is not null ? L.T("Editor_PasswordKeep") : "" };
            form.Add(panel, L.T("Editor_Password"), password);
            if (node.Password is not null)
            {
                forget = new CheckBox { Content = L.T("Editor_ForgetPassword") };
                form.Add(panel, compact ? "" : null, forget);
            }

            // The rest is seldom changed: under "Advanced settings", closed when the window opens.
            var advanced = new StackPanel { Spacing = compact ? 6 : 12, Visibility = Visibility.Collapsed };
            string[] keys = node.Kind == NodeKind.Rdp
                ? ["resolution", "zoom", "highDpi", "nla", "clipboard", "sound", "certCheck"]
                : ["termTheme", "hostKeyCheck"];
            var changed = keys.Count(k => node.Json.ContainsKey(k)) + (node.Kind == NodeKind.Rdp && node.GetBool("console") == true ? 1 : 0);
            if (node.Kind == NodeKind.Rdp)
            {
                choices.Add(Choice(form, advanced, node, "resolution", L.T("Settings_RdpResolution"),
                    Resolutions.Select(r => (r, ResolutionText(r))).ToList(), ResolutionText(s.RdpResolution)));
                choices.Add(Choice(form, advanced, node, "zoom", L.T("Settings_RdpZoom"),
                    Zooms.Select(z => (z.ToString(System.Globalization.CultureInfo.InvariantCulture), $"{z} %")).ToList(), $"{s.RdpZoom} %", numeric: true));
                choices.Add(OnOff(form, advanced, node, "highDpi", L.T("Settings_RdpHighDpi"), s.RdpHighDpi));
                choices.Add(OnOff(form, advanced, node, "nla", L.T("Settings_RdpNla"), s.RdpNla));
                choices.Add(OnOff(form, advanced, node, "clipboard", L.T("Settings_RdpClipboard"), s.RdpClipboard));
                choices.Add(Choice(form, advanced, node, "sound", L.T("Settings_RdpSound"),
                    new[] { ("local", L.T("Sound_Local")), ("remote", L.T("Sound_Remote")), ("off", L.T("Sound_Off")) }, SoundText(s.RdpSound)));
                choices.Add(OnOff(form, advanced, node, "certCheck", L.T("Settings_RdpCertCheck"), s.RdpCertCheck));
                var console = new CheckBox { Content = L.T("Editor_Console"), IsChecked = node.GetBool("console") == true };
                form.Add(advanced, compact ? "" : null, console);
                choices.Add(() => node.SetBool("console", console.IsChecked == true ? true : null));
            }
            else if (node.Kind == NodeKind.Ssh)
            {
                choices.Add(Choice(form, advanced, node, "termTheme", L.T("Settings_TerminalTheme"),
                    new[] { ("dark", L.T("Terminal_Dark")), ("light", L.T("Terminal_Light")), ("app", L.T("Terminal_App")) }, TerminalThemeText(s.TerminalTheme)));
                choices.Add(OnOff(form, advanced, node, "hostKeyCheck", L.T("Settings_HostKeyCheck"), s.SshHostKeyCheck));
            }
            if (advanced.Children.Count > 0)
            {
                var linkText = new TextBlock { Text = changed > 0 ? L.F("Editor_AdvancedChanged", changed) : L.T("Editor_Advanced") };
                var chevron = new FontIcon { Glyph = "\uE70D", FontSize = 10, VerticalAlignment = VerticalAlignment.Center };
                var linkContent = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
                linkContent.Children.Add(linkText);
                linkContent.Children.Add(chevron);
                var link = new HyperlinkButton { Content = linkContent, Padding = new Thickness(0, 2, 0, 2) };
                if (compact) link.FontSize = 13;
                link.Click += (_, _) =>
                {
                    var open = advanced.Visibility != Visibility.Visible;
                    advanced.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                    chevron.Glyph = open ? "\uE70E" : "\uE70D";
                };
                form.Add(panel, compact ? "" : null, link);
                panel.Children.Add(advanced);
            }
        }

        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, Foreground = Dialogs.ErrorBrush() };
        panel.Children.Add(error);

        var title = node.Kind switch
        {
            NodeKind.Folder => isNew ? L.T("Editor_NewFolder") : L.T("Editor_Folder"),
            NodeKind.Rdp => isNew ? L.T("Editor_NewRdp") : L.T("Editor_Rdp"),
            NodeKind.Ssh => isNew ? L.T("Editor_NewSsh") : L.T("Editor_Ssh"),
            _ => L.T("Editor_Ftp"),
        };
        var dialog = new ContentDialog
        {
            Title = title,
            Content = new ScrollViewer { Content = panel, MaxHeight = 560, Padding = new Thickness(0, 0, 12, 0) },
            PrimaryButtonText = L.T("Common_Save"),
            CloseButtonText = L.T("Common_Cancel"),
            DefaultButton = ContentDialogButton.Primary,
        };
        dialog.Opened += (_, _) =>
        {
            var first = node.IsConnection && isNew ? (Control)host! : name;
            first.Focus(FocusState.Programmatic);
            if (first is TextBox tb) tb.SelectAll();
        };
        dialog.PrimaryButtonClick += (_, args) =>
        {
            if (host is not null && host.Text.Trim().Length == 0)
            {
                args.Cancel = true;
                error.Text = L.T("Editor_HostRequired");
                error.Visibility = Visibility.Visible;
                return;
            }
            if (node.IsFolder && name.Text.Trim().Length == 0)
            {
                args.Cancel = true;
                error.Text = L.T("Editor_NameRequired");
                error.Visibility = Visibility.Visible;
            }
        };

        if (await Dialogs.ShowAsync(dialog) != ContentDialogResult.Primary) return false;

        node.Name = name.Text.Trim();
        if (node.IsConnection)
        {
            node.Host = host!.Text.Trim();
            if (node.Name.Length == 0) node.Name = node.Host;
            node.Port = double.IsNaN(port!.Value) ? node.DefaultPort : (int)Math.Clamp(port.Value, 1, 65535);
            node.Username = user!.Text.Trim();
            if (domain is not null) node.Domain = domain.Text.Trim();
            if (password!.Password.Length > 0) node.Password = w.Store.Encrypt(password.Password);
            else if (forget?.IsChecked == true) node.Password = null;
            foreach (var apply in choices) apply();
        }
        return true;
    }

    /// <summary>
    /// Rows of the window: the name above its box (as Windows does it), or, in the compact view,
    /// at the left of a lower box.
    /// </summary>
    private sealed class Form(bool compact)
    {
        public void Add(Panel panel, string? label, FrameworkElement control)
        {
            if (!compact)
            {
                switch (control)
                {
                    case TextBox t when label is not null: t.Header = label; break;
                    case PasswordBox p when label is not null: p.Header = label; break;
                    case ComboBox c when label is not null: c.Header = label; break;
                    case NumberBox n when label is not null: n.Header = label; break;
                }
                panel.Children.Add(control);
                return;
            }
            Shrink(control);
            var row = new Grid { ColumnSpacing = 10 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var text = new TextBlock
            {
                Text = label ?? "",
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            };
            if (label is { Length: > 0 }) ToolTipService.SetToolTip(text, label);
            row.Children.Add(text);
            Grid.SetColumn(control, 1);
            row.Children.Add(control);
            panel.Children.Add(row);
        }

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
                case CheckBox b:
                    b.FontSize = 13;
                    b.MinHeight = 24;
                    break;
                case Panel panel:
                    foreach (var child in panel.Children.OfType<FrameworkElement>()) Shrink(child);
                    break;
            }
        }
    }

    /// <summary>A setting the connection can take from the global one: "Default (…)" first.</summary>
    private static Action Choice(Form form, Panel panel, Node node, string key, string header, IReadOnlyList<(string Value, string Text)> items, string defaultText, bool numeric = false)
    {
        var box = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        box.Items.Add(L.F("Common_Default", defaultText));
        foreach (var (_, text) in items) box.Items.Add(text);
        var current = numeric ? node.GetInt(key)?.ToString(System.Globalization.CultureInfo.InvariantCulture) : node.Get(key);
        var index = items.ToList().FindIndex(i => i.Value == current);
        box.SelectedIndex = index + 1;
        form.Add(panel, header, box);
        return () =>
        {
            var i = box.SelectedIndex - 1;
            if (i < 0)
            {
                node.Json.Remove(key);
            }
            else if (numeric)
            {
                node.SetInt(key, int.Parse(items[i].Value, System.Globalization.CultureInfo.InvariantCulture));
            }
            else
            {
                node.Set(key, items[i].Value);
            }
        };
    }

    private static Action OnOff(Form form, Panel panel, Node node, string key, string header, bool global) =>
        Choice(form, panel, node, key, header, new[] { ("on", L.T("Common_On")), ("off", L.T("Common_Off")) }, global ? L.T("Common_On") : L.T("Common_Off"));

    public static string ResolutionText(string r) => r == "window" ? L.T("Resolution_Window") : r.Replace("x", " × ");

    public static string SoundText(string s) => s switch
    {
        "local" => L.T("Sound_Local"),
        "remote" => L.T("Sound_Remote"),
        _ => L.T("Sound_Off"),
    };

    public static string TerminalThemeText(string t) => t switch
    {
        "light" => L.T("Terminal_Light"),
        "app" => L.T("Terminal_App"),
        _ => L.T("Terminal_Dark"),
    };
}
