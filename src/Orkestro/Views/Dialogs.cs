using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Orkestro.Core.Share;
using Orkestro.Services;

namespace Orkestro.Views;

/// <summary>What a tab shows: a session or the settings.</summary>
public interface ITabContent
{
    /// <summary>The connection of a session; null for the settings.</summary>
    string? NodeId { get; }

    void SetSelected(bool selected);

    /// <summary>Place or hide the Remote Desktop window, if the tab has one.</summary>
    void UpdateNative();

    void Close();

    /// <summary>Connect again (sessions); nothing for the settings.</summary>
    void Reconnect()
    {
    }

    /// <summary>
    /// Open or being opened (from its sign-in and VPN steps on); false once it ended or failed.
    /// Its server shows as connected in the list (as in Orkestro Classic).
    /// </summary>
    bool IsLive { get; }

    event Action? LiveChanged;
}

/// <summary>
/// Dialogs. While one is open the Remote Desktop pictures hide: they are separate windows and
/// would cover the dialog.
/// </summary>
public static class Dialogs
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static async Task<ContentDialogResult> ShowAsync(ContentDialog dialog)
    {
        var w = App.Window ?? throw new InvalidOperationException("no window");
        await Gate.WaitAsync();
        w.BeginOverlay();
        try
        {
            dialog.XamlRoot = w.XamlRoot;
            dialog.RequestedTheme = w.ActualTheme;
            if (Application.Current.Resources.TryGetValue("DefaultContentDialogStyle", out var style) && style is Style s) dialog.Style = s;
            return await dialog.ShowAsync();
        }
        catch (Exception e)
        {
            Log.Error("dialog", e);
            return ContentDialogResult.None;
        }
        finally
        {
            w.EndOverlay();
            Gate.Release();
        }
    }

    public static TextBlock Text(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };

    public static Task MessageAsync(string title, string text) =>
        ShowAsync(new ContentDialog { Title = title, Content = Text(text), CloseButtonText = L.T("Common_Ok"), DefaultButton = ContentDialogButton.Close });

    public static async Task<bool> ConfirmAsync(string title, string text, string yes)
    {
        var d = new ContentDialog
        {
            Title = title,
            Content = Text(text),
            PrimaryButtonText = yes,
            CloseButtonText = L.T("Common_Cancel"),
            DefaultButton = ContentDialogButton.Close,
        };
        return await ShowAsync(d) == ContentDialogResult.Primary;
    }

    /// <summary>Two answers and Cancel: Primary, Secondary, or None (cancelled).</summary>
    public static Task<ContentDialogResult> ChoiceAsync(string title, string text, string primary, string secondary) =>
        ShowAsync(new ContentDialog
        {
            Title = title,
            Content = Text(text),
            PrimaryButtonText = primary,
            SecondaryButtonText = secondary,
            CloseButtonText = L.T("Common_Cancel"),
            DefaultButton = ContentDialogButton.Primary,
        });

    /// <summary>
    /// Ask for a password; <paramref name="check"/> returns an error to show (the dialog stays
    /// open), or null when the password is right.
    /// </summary>
    public static async Task<bool> PasswordAsync(string title, string note, string ok, Func<string, Task<string?>> check)
    {
        var box = new PasswordBox { PlaceholderText = L.T("Common_Password") };
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, Foreground = ErrorBrush() };
        var panel = new StackPanel { Spacing = 10, MinWidth = 320 };
        panel.Children.Add(Text(note));
        panel.Children.Add(box);
        panel.Children.Add(error);
        var d = new ContentDialog
        {
            Title = title,
            Content = panel,
            PrimaryButtonText = ok,
            CloseButtonText = L.T("Common_Cancel"),
            DefaultButton = ContentDialogButton.Primary,
        };
        d.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try
            {
                if (box.Password.Length == 0)
                {
                    args.Cancel = true;
                    return;
                }
                var problem = await check(box.Password);
                if (problem is not null)
                {
                    args.Cancel = true;
                    error.Text = problem;
                    error.Visibility = Visibility.Visible;
                    box.SelectAll();
                }
            }
            finally
            {
                deferral.Complete();
            }
        };
        d.Opened += (_, _) => box.Focus(FocusState.Programmatic);
        return await ShowAsync(d) == ContentDialogResult.Primary;
    }

    /// <summary>
    /// A line of text: <paramref name="check"/> returns an error to show (the dialog stays open),
    /// or null when the text will do. Null when cancelled. <paramref name="select"/> characters
    /// from the start are selected (a name without its extension); -1: all of it.
    /// </summary>
    public static async Task<string?> TextAsync(string title, string note, string initial, string ok, Func<string, string?> check, int select = -1)
    {
        var box = new TextBox { Text = initial };
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, Foreground = ErrorBrush() };
        var panel = new StackPanel { Spacing = 10, MinWidth = 320 };
        if (note.Length > 0) panel.Children.Add(Text(note));
        panel.Children.Add(box);
        panel.Children.Add(error);
        var d = new ContentDialog
        {
            Title = title,
            Content = panel,
            PrimaryButtonText = ok,
            CloseButtonText = L.T("Common_Cancel"),
            DefaultButton = ContentDialogButton.Primary,
        };
        d.PrimaryButtonClick += (_, args) =>
        {
            var problem = check(box.Text);
            if (problem is null) return;
            args.Cancel = true;
            error.Text = problem;
            error.Visibility = Visibility.Visible;
        };
        d.Opened += (_, _) =>
        {
            box.Focus(FocusState.Programmatic);
            if (select >= 0 && select <= box.Text.Length) box.Select(0, select);
            else box.SelectAll();
        };
        return await ShowAsync(d) == ContentDialogResult.Primary ? box.Text.Trim() : null;
    }

    /// <summary>A new password twice (at least <paramref name="minLength"/> characters); null when cancelled.</summary>
    public static async Task<string?> NewPasswordAsync(string title, string note, string ok, int minLength, string tooShortKey)
    {
        var first = new PasswordBox { Header = L.T("Common_Password") };
        var second = new PasswordBox { Header = L.T("Common_PasswordAgain") };
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, Foreground = ErrorBrush() };
        var panel = new StackPanel { Spacing = 10, MinWidth = 320 };
        if (note.Length > 0) panel.Children.Add(Text(note));
        panel.Children.Add(first);
        panel.Children.Add(second);
        panel.Children.Add(error);
        var d = new ContentDialog
        {
            Title = title,
            Content = panel,
            PrimaryButtonText = ok,
            CloseButtonText = L.T("Common_Cancel"),
            DefaultButton = ContentDialogButton.Primary,
        };
        d.PrimaryButtonClick += (_, args) =>
        {
            string? problem = first.Password.Length < minLength ? L.T(tooShortKey)
                : first.Password != second.Password ? L.T("Common_PasswordsDiffer")
                : null;
            if (problem is null) return;
            args.Cancel = true;
            error.Text = problem;
            error.Visibility = Visibility.Visible;
        };
        d.Opened += (_, _) => first.Focus(FocusState.Programmatic);
        return await ShowAsync(d) == ContentDialogResult.Primary ? first.Password : null;
    }

    /// <summary>
    /// A new master password, and whether this computer remembers it (checked: owner, 0.40). <paramref name="atStart"/>:
    /// asked at the start of the program, with "Not now" instead of Cancel (owner, 0.41). Password is null when it
    /// was not set; NotNow tells that the user closed the window ("Not now", Esc), not that it failed to open.
    /// </summary>
    public static async Task<(string? Password, bool Remember, bool NotNow)> MasterPasswordAsync(bool atStart)
    {
        var first = new PasswordBox { Header = L.T("Common_Password") };
        var second = new PasswordBox { Header = L.T("Common_PasswordAgain") };
        var remember = new CheckBox { IsChecked = true, Margin = new Thickness(0, 4, 0, 0) };
        var rememberText = new StackPanel { Spacing = 2 };
        rememberText.Children.Add(new TextBlock { Text = L.T("Master_Remember"), TextWrapping = TextWrapping.Wrap });
        rememberText.Children.Add(new TextBlock { Text = L.T("Master_RememberHint"), Style = FormLook.Styled("OrkHint") });
        remember.Content = rememberText;
        var warning = atStart ? string.Concat(L.T("Master_Warning"), " ", L.T("Master_WarningLater")) : L.T("Master_Warning");
        var note = new Border
        {
            Style = FormLook.Styled("OrkNote"),
            Child = new TextBlock { Text = warning, Style = FormLook.Styled("OrkHint") },
        };
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, Foreground = ErrorBrush() };
        var panel = new StackPanel { Spacing = 10, MinWidth = 320, MaxWidth = 420 };
        panel.Children.Add(Text(atStart ? L.T("Master_SetNote") : L.T("Settings_MasterHint")));
        panel.Children.Add(first);
        panel.Children.Add(second);
        panel.Children.Add(remember);
        panel.Children.Add(note);
        panel.Children.Add(error);
        var d = new ContentDialog
        {
            Title = atStart ? L.T("Master_SetTitle") : L.T("Settings_MasterTurnOnTitle"),
            Content = panel,
            PrimaryButtonText = L.T("Master_TurnOn"),
            CloseButtonText = atStart ? L.T("Master_NotNow") : L.T("Common_Cancel"),
            DefaultButton = ContentDialogButton.Primary,
        };
        var accepted = false;
        var closed = false;
        d.PrimaryButtonClick += (_, args) =>
        {
            string? problem = first.Password.Length < 4 ? L.T("Settings_TooShort")
                : first.Password != second.Password ? L.T("Common_PasswordsDiffer")
                : null;
            if (problem is null)
            {
                accepted = true;
                return;
            }
            args.Cancel = true;
            error.Text = problem;
            error.Visibility = Visibility.Visible;
        };
        d.Closing += (_, args) => closed = !accepted;
        d.Opened += (_, _) => first.Focus(FocusState.Programmatic);
        return await ShowAsync(d) == ContentDialogResult.Primary && accepted
            ? (first.Password, remember.IsChecked == true, false)
            : (null, false, closed);
    }

    public static Task<string?> NewSharePasswordAsync() =>
        NewPasswordAsync(L.T("Share_ExportTitle"), L.T("Share_PasswordHint"), L.T("Share_ExportButton"), ShareFile.MinPasswordLength, "Share_TooShort");

    /// <summary>User, domain (Remote Desktop) and password for one connection, not saved.</summary>
    public static async Task<(string User, string Domain, string Password)?> CredentialsAsync(string host, bool withDomain, string user, string domain)
    {
        var userBox = new TextBox { Header = L.T("Prompt_Username"), Text = user };
        var domainBox = new TextBox { Header = L.T("Prompt_Domain"), Text = domain };
        var passBox = new PasswordBox { Header = L.T("Prompt_Password") };
        var panel = new StackPanel { Spacing = 10, MinWidth = 320 };
        panel.Children.Add(Text(L.T("Prompt_Note")));
        // The user name, the password, then the domain (it is usually filled in already).
        panel.Children.Add(userBox);
        panel.Children.Add(passBox);
        if (withDomain) panel.Children.Add(domainBox);
        var d = new ContentDialog
        {
            Title = host,
            Content = panel,
            PrimaryButtonText = L.T("Prompt_Connect"),
            CloseButtonText = L.T("Common_Cancel"),
            DefaultButton = ContentDialogButton.Primary,
        };
        d.Opened += (_, _) => (user.Length > 0 ? passBox : (Control)userBox).Focus(FocusState.Programmatic);
        if (await ShowAsync(d) != ContentDialogResult.Primary) return null;
        return (userBox.Text.Trim(), domainBox.Text.Trim(), passBox.Password);
    }

    public static async Task AboutAsync()
    {
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(Text(L.F("About_Version", AppPaths.Version)));
        panel.Children.Add(Text(L.T("About_Text")));
        var link = new HyperlinkButton { Content = L.T("About_Releases"), NavigateUri = new Uri(AppPaths.ReleasesUrl), Padding = new Thickness(0) };
        panel.Children.Add(link);
        await ShowAsync(new ContentDialog { Title = "Orkestro", Content = panel, CloseButtonText = L.T("Common_Close"), DefaultButton = ContentDialogButton.Close });
    }

    public static Microsoft.UI.Xaml.Media.Brush ErrorBrush() =>
        Application.Current.Resources.TryGetValue("SystemFillColorCriticalBrush", out var b) && b is Microsoft.UI.Xaml.Media.Brush brush
            ? brush
            : new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Red);
}
