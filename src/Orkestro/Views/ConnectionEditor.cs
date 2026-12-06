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
        var panel = new StackPanel { Spacing = 12, MinWidth = 380 };
        var name = new TextBox { Header = L.T("Editor_Name"), Text = node.Name };
        panel.Children.Add(name);

        TextBox? host = null, user = null, domain = null;
        NumberBox? port = null;
        PasswordBox? password = null;
        CheckBox? forget = null;
        var choices = new List<Action>();

        if (node.IsConnection)
        {
            name.PlaceholderText = L.T("Editor_NamePlaceholder");
            var hostRow = new Grid { ColumnSpacing = 8 };
            hostRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hostRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            host = new TextBox { Header = L.T("Editor_Host"), Text = node.Host, PlaceholderText = "server.example.test" };
            port = new NumberBox { Header = L.T("Editor_Port"), Value = node.Port, Minimum = 1, Maximum = 65535, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Hidden };
            Grid.SetColumn(port, 1);
            hostRow.Children.Add(host);
            hostRow.Children.Add(port);
            panel.Children.Add(hostRow);

            user = new TextBox { Header = L.T("Editor_Username"), Text = node.Username };
            panel.Children.Add(user);
            if (node.Kind == NodeKind.Rdp)
            {
                domain = new TextBox { Header = L.T("Editor_Domain"), Text = node.Domain };
                panel.Children.Add(domain);
            }
            password = new PasswordBox
            {
                Header = L.T("Editor_Password"),
                PlaceholderText = node.Password is not null ? L.T("Editor_PasswordKeep") : "",
            };
            panel.Children.Add(password);
            if (node.Password is not null)
            {
                forget = new CheckBox { Content = L.T("Editor_ForgetPassword") };
                panel.Children.Add(forget);
            }

            if (node.Kind == NodeKind.Rdp)
            {
                panel.Children.Add(Heading(L.T("Editor_RdpSection")));
                choices.Add(Choice(panel, node, "resolution", L.T("Settings_RdpResolution"),
                    Resolutions.Select(r => (r, ResolutionText(r))).ToList(), ResolutionText(s.RdpResolution)));
                choices.Add(Choice(panel, node, "zoom", L.T("Settings_RdpZoom"),
                    Zooms.Select(z => (z.ToString(System.Globalization.CultureInfo.InvariantCulture), $"{z} %")).ToList(), $"{s.RdpZoom} %", numeric: true));
                choices.Add(OnOff(panel, node, "highDpi", L.T("Settings_RdpHighDpi"), s.RdpHighDpi));
                choices.Add(OnOff(panel, node, "nla", L.T("Settings_RdpNla"), s.RdpNla));
                choices.Add(OnOff(panel, node, "clipboard", L.T("Settings_RdpClipboard"), s.RdpClipboard));
                choices.Add(Choice(panel, node, "sound", L.T("Settings_RdpSound"),
                    new[] { ("local", L.T("Sound_Local")), ("remote", L.T("Sound_Remote")), ("off", L.T("Sound_Off")) }, SoundText(s.RdpSound)));
                choices.Add(OnOff(panel, node, "certCheck", L.T("Settings_RdpCertCheck"), s.RdpCertCheck));
                var console = new CheckBox { Content = L.T("Editor_Console"), IsChecked = node.GetBool("console") == true };
                panel.Children.Add(console);
                choices.Add(() => node.SetBool("console", console.IsChecked == true ? true : null));
            }
            else if (node.Kind == NodeKind.Ssh)
            {
                panel.Children.Add(Heading(L.T("Editor_SshSection")));
                choices.Add(Choice(panel, node, "termTheme", L.T("Settings_TerminalTheme"),
                    new[] { ("dark", L.T("Terminal_Dark")), ("light", L.T("Terminal_Light")), ("app", L.T("Terminal_App")) }, TerminalThemeText(s.TerminalTheme)));
                choices.Add(OnOff(panel, node, "hostKeyCheck", L.T("Settings_HostKeyCheck"), s.SshHostKeyCheck));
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

    private static TextBlock Heading(string text) => new()
    {
        Text = text,
        Margin = new Thickness(0, 8, 0, 0),
        Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"],
    };

    /// <summary>A setting the connection can take from the global one: "Default (…)" first.</summary>
    private static Action Choice(StackPanel panel, Node node, string key, string header, IReadOnlyList<(string Value, string Text)> items, string defaultText, bool numeric = false)
    {
        var box = new ComboBox { Header = header, HorizontalAlignment = HorizontalAlignment.Stretch };
        box.Items.Add(L.F("Common_Default", defaultText));
        foreach (var (_, text) in items) box.Items.Add(text);
        var current = numeric ? node.GetInt(key)?.ToString(System.Globalization.CultureInfo.InvariantCulture) : node.Get(key);
        var index = items.ToList().FindIndex(i => i.Value == current);
        box.SelectedIndex = index + 1;
        panel.Children.Add(box);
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

    private static Action OnOff(StackPanel panel, Node node, string key, string header, bool global) =>
        Choice(panel, node, key, header, new[] { ("on", L.T("Common_On")), ("off", L.T("Common_Off")) }, global ? L.T("Common_On") : L.T("Common_Off"));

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
