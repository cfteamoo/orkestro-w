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
}

/// <summary>
/// Dialogs. While one is open the Remote Desktop pictures hide: they are separate windows and
/// would cover the dialog.
/// </summary>
public static class Dialogs
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    /// <param name="root">The window to show it in (the settings window); the main window by default.</param>
    public static async Task<ContentDialogResult> ShowAsync(ContentDialog dialog, XamlRoot? root = null)
    {
        var w = App.Window ?? throw new InvalidOperationException("no window");
        var inMain = root is null || ReferenceEquals(root, w.XamlRoot);
        await Gate.WaitAsync();
        if (inMain) w.BeginOverlay();
        try
        {
            dialog.XamlRoot = root ?? w.XamlRoot;
            dialog.RequestedTheme = w.ActualTheme;
            if (Application.Current.Resources.TryGetValue("DefaultContentDialogStyle", out var style) && style is Style s) dialog.Style = s;
            MakeCompact(dialog);
            return await dialog.ShowAsync();
        }
        catch (Exception e)
        {
            Log.Error("dialog", e);
            return ContentDialogResult.None;
        }
        finally
        {
            if (inMain) w.EndOverlay();
            Gate.Release();
        }
    }

    /// <summary>A smaller title and margins than Windows 11's dialogs.</summary>
    private static void MakeCompact(ContentDialog dialog)
    {
        dialog.Resources["ContentDialogPadding"] = new Thickness(20, 16, 20, 16);
        dialog.Resources["ContentDialogMinWidth"] = 300.0;
        dialog.Resources["ContentDialogMaxWidth"] = 640.0;
        dialog.Resources["ContentDialogTitleMargin"] = new Thickness(0, 0, 0, 10);
        if (dialog.Title is string title)
            dialog.Title = new TextBlock { Text = title, FontSize = 15, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    }

    public static TextBlock Text(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };

    public static Task MessageAsync(string title, string text, XamlRoot? root = null) =>
        ShowAsync(new ContentDialog { Title = title, Content = Text(text), CloseButtonText = L.T("Common_Ok"), DefaultButton = ContentDialogButton.Close }, root);

    public static async Task<bool> ConfirmAsync(string title, string text, string yes, XamlRoot? root = null)
    {
        var d = new ContentDialog
        {
            Title = title,
            Content = Text(text),
            PrimaryButtonText = yes,
            CloseButtonText = L.T("Common_Cancel"),
            DefaultButton = ContentDialogButton.Close,
        };
        return await ShowAsync(d, root) == ContentDialogResult.Primary;
    }

    /// <summary>
    /// Ask for a password; <paramref name="check"/> returns an error to show (the dialog stays
    /// open), or null when the password is right.
    /// </summary>
    public static async Task<bool> PasswordAsync(string title, string note, string ok, Func<string, Task<string?>> check, XamlRoot? root = null)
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
        return await ShowAsync(d, root) == ContentDialogResult.Primary;
    }

    /// <summary>A new password twice (at least <paramref name="minLength"/> characters); null when cancelled.</summary>
    public static async Task<string?> NewPasswordAsync(string title, string note, string ok, int minLength, string tooShortKey, XamlRoot? root = null)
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
        return await ShowAsync(d, root) == ContentDialogResult.Primary ? first.Password : null;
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
        panel.Children.Add(userBox);
        if (withDomain) panel.Children.Add(domainBox);
        panel.Children.Add(passBox);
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
