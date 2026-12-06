using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Orkestro.Core.Model;

namespace Orkestro.Views;

/// <summary>
/// The properties of a folder or connection, in a compact dialog: for a connection the fields are
/// split into tabs (Connection / Display / Advanced, or Terminal for SSH), so nothing scrolls; a
/// folder has only its name. Changes go into the given node only on Save.
/// </summary>
public static class ConnectionEditor
{
    public static readonly string[] Resolutions = ["window", "1280x720", "1366x768", "1600x900", "1920x1080", "2560x1440"];
    public static readonly int[] Zooms = [50, 75, 90, 100, 110, 125, 150, 175, 200];

    private const double LabelWidth = 100;

    public static Task<bool> EditAsync(MainWindow w, Node node, bool isNew) =>
        node.IsFolder ? EditFolderAsync(node, isNew) : EditConnectionAsync(w, node, isNew);

    private static async Task<bool> EditFolderAsync(Node node, bool isNew)
    {
        var name = new TextBox { Header = L.T("Editor_Name"), Text = node.Name, Width = 260 };
        var error = ErrorText();
        error.Margin = new Thickness(0, 6, 0, 0);
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(name);
        panel.Children.Add(error);
        var dialog = new ContentDialog
        {
            Title = isNew ? L.T("Editor_NewFolder") : L.T("Editor_Folder"),
            Content = panel,
            PrimaryButtonText = L.T("Common_Save"),
            CloseButtonText = L.T("Common_Cancel"),
            DefaultButton = ContentDialogButton.Primary,
        };
        dialog.Opened += (_, _) =>
        {
            name.Focus(FocusState.Programmatic);
            name.SelectAll();
        };
        dialog.PrimaryButtonClick += (_, args) =>
        {
            if (name.Text.Trim().Length > 0) return;
            args.Cancel = true;
            Show(error, L.T("Editor_NameRequired"));
        };
        if (await Dialogs.ShowAsync(dialog) != ContentDialogResult.Primary) return false;
        node.Name = name.Text.Trim();
        return true;
    }

    private static async Task<bool> EditConnectionAsync(MainWindow w, Node node, bool isNew)
    {
        var s = w.Settings;
        var apply = new List<Action>();
        var pages = new List<(string Title, StackPanel Page)>();

        // ---- Connection ----
        var connection = Page();
        var name = new TextBox { Text = node.Name, PlaceholderText = L.T("Editor_NamePlaceholder") };
        Row(connection, L.T("Editor_Name"), name);
        var host = new TextBox { Text = node.Host, PlaceholderText = "server.example.test" };
        var port = new NumberBox { Value = node.Port, Minimum = 1, Maximum = 65535, Width = 70, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Hidden };
        var address = new Grid { ColumnSpacing = 6 };
        address.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        address.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(port, 1);
        address.Children.Add(host);
        address.Children.Add(port);
        Row(connection, L.T("Editor_Host"), address);
        var user = new TextBox { Text = node.Username };
        Row(connection, L.T("Editor_Username"), user);
        TextBox? domain = null;
        if (node.Kind == NodeKind.Rdp)
        {
            domain = new TextBox { Text = node.Domain };
            Row(connection, L.T("Editor_Domain"), domain);
        }
        var password = new PasswordBox { PlaceholderText = node.Password is not null ? L.T("Editor_PasswordKeep") : "" };
        Row(connection, L.T("Editor_Password"), password);
        CheckBox? forget = null;
        if (node.Password is not null)
        {
            forget = new CheckBox { Content = L.T("Editor_ForgetPassword") };
            Row(connection, "", forget);
        }
        pages.Add((L.T("Editor_TabConnection"), connection));

        if (node.Kind == NodeKind.Rdp)
        {
            // ---- Display ----
            var display = Page();
            apply.Add(Choice(display, node, "resolution", L.T("Editor_Resolution"),
                Resolutions.Select(r => (r, ResolutionText(r))).ToList(), ResolutionText(s.RdpResolution)));
            apply.Add(Choice(display, node, "zoom", L.T("Editor_Zoom"),
                Zooms.Select(z => (z.ToString(CultureInfo.InvariantCulture), $"{z} %")).ToList(), $"{s.RdpZoom} %", numeric: true));
            apply.Add(OnOff(display, node, "highDpi", L.T("Editor_HighDpi"), s.RdpHighDpi));
            apply.Add(Choice(display, node, "colorDepth", L.T("Settings_RdpColorDepth"),
                new[] { "32", "24", "16", "15" }.Select(b => (b, L.F("Settings_Bits", b))).ToList(), L.F("Settings_Bits", s.RdpColorDepth), numeric: true));
            pages.Add((L.T("Editor_TabDisplay"), display));

            // ---- Advanced ----
            var advanced = Page();
            apply.Add(OnOff(advanced, node, "nla", L.T("Editor_Nla"), s.RdpNla));
            apply.Add(OnOff(advanced, node, "clipboard", L.T("Editor_Clipboard"), s.RdpClipboard));
            apply.Add(Choice(advanced, node, "sound", L.T("Editor_Sound"),
                new[] { ("local", L.T("Sound_Local")), ("remote", L.T("Sound_Remote")), ("off", L.T("Sound_Off")) }, SoundText(s.RdpSound)));
            apply.Add(OnOff(advanced, node, "certCheck", L.T("Editor_CertCheck"), s.RdpCertCheck));
            var console = new CheckBox { Content = L.T("Editor_Console"), IsChecked = node.GetBool("console") == true };
            Row(advanced, "", console);
            apply.Add(() => node.SetBool("console", console.IsChecked == true ? true : null));
            pages.Add((L.T("Editor_TabAdvanced"), advanced));
        }
        else if (node.Kind == NodeKind.Ssh)
        {
            var terminal = Page();
            apply.Add(Choice(terminal, node, "termTheme", L.T("Editor_Colors"),
                new[] { ("dark", L.T("Terminal_Dark")), ("light", L.T("Terminal_Light")), ("app", L.T("Terminal_App")) }, TerminalThemeText(s.TerminalTheme)));
            apply.Add(OnOff(terminal, node, "hostKeyCheck", L.T("Editor_HostKey"), s.SshHostKeyCheck));
            pages.Add((L.T("Editor_TabTerminal"), terminal));
        }

        // ---- tabs: every page in the same place, one visible; the dialog keeps its size ----
        var body = new Grid { Height = node.Kind == NodeKind.Rdp ? 232 : 200, Margin = new Thickness(0, 10, 0, 0) };
        foreach (var (_, page) in pages) body.Children.Add(page);
        var bar = new SelectorBar();
        foreach (var (title, _) in pages) bar.Items.Add(new SelectorBarItem { Text = title });
        void ShowPage(int index)
        {
            for (var i = 0; i < pages.Count; i++) pages[i].Page.Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
        }
        bar.SelectionChanged += (_, _) => ShowPage(Math.Max(0, bar.Items.IndexOf(bar.SelectedItem)));
        bar.SelectedItem = bar.Items[0];
        ShowPage(0);

        var error = ErrorText();
        var content = new StackPanel { Width = 420 };
        if (pages.Count > 1) content.Children.Add(bar);
        content.Children.Add(body);
        content.Children.Add(error);

        var titleText = node.Kind switch
        {
            NodeKind.Rdp => isNew ? L.T("Editor_NewRdp") : L.T("Editor_Rdp"),
            NodeKind.Ssh => isNew ? L.T("Editor_NewSsh") : L.T("Editor_Ssh"),
            _ => L.T("Editor_Ftp"),
        };
        var dialog = new ContentDialog
        {
            Title = titleText,
            Content = content,
            PrimaryButtonText = L.T("Common_Save"),
            CloseButtonText = L.T("Common_Cancel"),
            DefaultButton = ContentDialogButton.Primary,
        };
        dialog.Opened += (_, _) =>
        {
            Control first = isNew ? host : name;
            first.Focus(FocusState.Programmatic);
            if (first is TextBox tb) tb.SelectAll();
        };
        dialog.PrimaryButtonClick += (_, args) =>
        {
            if (host.Text.Trim().Length > 0) return;
            args.Cancel = true;
            bar.SelectedItem = bar.Items[0];
            Show(error, L.T("Editor_HostRequired"));
        };

        if (await Dialogs.ShowAsync(dialog) != ContentDialogResult.Primary) return false;

        node.Name = name.Text.Trim();
        node.Host = host.Text.Trim();
        if (node.Name.Length == 0) node.Name = node.Host;
        node.Port = double.IsNaN(port.Value) ? node.DefaultPort : (int)Math.Clamp(port.Value, 1, 65535);
        node.Username = user.Text.Trim();
        if (domain is not null) node.Domain = domain.Text.Trim();
        if (password.Password.Length > 0) node.Password = w.Store.Encrypt(password.Password);
        else if (forget?.IsChecked == true) node.Password = null;
        foreach (var a in apply) a();
        return true;
    }

    // ---- building blocks ----

    private static StackPanel Page() => new() { Spacing = 6 };

    /// <summary>A field: its name at the left (right-aligned), the control filling the rest.</summary>
    private static void Row(StackPanel page, string label, FrameworkElement control)
    {
        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(new TextBlock
        {
            Text = label,
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Right,
            TextWrapping = TextWrapping.Wrap,
        });
        control.VerticalAlignment = VerticalAlignment.Center;
        if (control is not CheckBox) control.HorizontalAlignment = HorizontalAlignment.Stretch;
        Grid.SetColumn(control, 1);
        grid.Children.Add(control);
        page.Children.Add(grid);
    }

    private static TextBlock ErrorText() =>
        new() { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, Foreground = Dialogs.ErrorBrush(), Margin = new Thickness(LabelWidth + 10, 6, 0, 0) };

    private static void Show(TextBlock error, string text)
    {
        error.Text = text;
        error.Visibility = Visibility.Visible;
    }

    /// <summary>A setting the connection can take from the global one: "Default (…)" first.</summary>
    private static Action Choice(StackPanel page, Node node, string key, string label, IReadOnlyList<(string Value, string Text)> items, string defaultText, bool numeric = false)
    {
        var box = new ComboBox();
        box.Items.Add(L.F("Common_Default", defaultText));
        foreach (var (_, text) in items) box.Items.Add(text);
        var current = numeric ? node.GetInt(key)?.ToString(CultureInfo.InvariantCulture) : node.Get(key);
        box.SelectedIndex = items.ToList().FindIndex(i => i.Value == current) + 1;
        Row(page, label, box);
        return () =>
        {
            var i = box.SelectedIndex - 1;
            if (i < 0) node.Json.Remove(key);
            else if (numeric) node.SetInt(key, int.Parse(items[i].Value, CultureInfo.InvariantCulture));
            else node.Set(key, items[i].Value);
        };
    }

    private static Action OnOff(StackPanel page, Node node, string key, string label, bool global) =>
        Choice(page, node, key, label, new[] { ("on", L.T("Common_On")), ("off", L.T("Common_Off")) }, global ? L.T("Common_On") : L.T("Common_Off"));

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
