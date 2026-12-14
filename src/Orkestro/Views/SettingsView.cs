using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Orkestro.Core.Localization;
using Orkestro.Core.Model;
using Orkestro.Core.Vault;
using Orkestro.Services;

namespace Orkestro.Views;

/// <summary>
/// The settings (in their own window): sections in a list at the left, the open section at the
/// right; the settings of a group are rows of one card, divided by thin lines (name and hint at
/// the left, its switch or list at the right), as in Orkestro Classic's Windows look. They are
/// stored in the connections file.
/// </summary>
public sealed partial class SettingsView : Grid
{
    private enum Section
    {
        General,
        Appearance,
        Rdp,
        Ssh,
        Files,
        Vpn,
        Security,
        Backups,
        About,
    }

    private readonly MainWindow _window;
    private readonly ListView _nav = new() { SelectionMode = ListViewSelectionMode.Single, Margin = new Thickness(4, 0, 4, 0) };
    private readonly StackPanel _panel = new() { Spacing = 4, Padding = new Thickness(12, 4, 24, 24) };
    /// <summary>
    /// The list of backups, new with every build of the page (1.5): one panel kept for all of them could not go into
    /// a second card when the page was built twice in a row (after restoring: the button, then the file changed on
    /// disk), and the list was empty.
    /// </summary>
    private StackPanel _backups = new();
    private int _backupsFill;

    /// <summary>The card the next rows go into (a heading or another block starts a new one).</summary>
    private StackPanel? _group;
    private Section _section = Section.General;
    private bool _building;

    public SettingsView(MainWindow window)
    {
        _window = window;
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var classic = ClassicLook.On;
        // "Like old Windows": the sections in a white list with a thin frame and File Explorer's selection,
        // the page white and framed (older windows' look).
        Panel left = classic ? new Grid { Padding = new Thickness(4, 0, 6, 4) } : new StackPanel { Padding = new Thickness(4, 0, 4, 12) };
        if (classic)
        {
            _nav.Margin = new Thickness(0);
            _nav.Background = ClassicLook.Solid(0xFFFFFF);
            _nav.BorderBrush = ClassicLook.Solid(0x828790);
            _nav.BorderThickness = new Thickness(1);
            _nav.Padding = new Thickness(0, 2, 0, 2);
            foreach (var state in new[] { "Selected", "SelectedPointerOver", "SelectedPressed", "Pressed" })
                _nav.Resources["ListViewItemBackground" + state] = ClassicLook.Solid(0xCCE8FF);
            _nav.Resources["ListViewItemBackgroundPointerOver"] = ClassicLook.Solid(0xE5F3FF);
            _nav.Resources["ListViewItemSelectionIndicatorVisualEnabled"] = false;
            _panel.Spacing = 2;
            _panel.Padding = new Thickness(14, 10, 14, 14);
        }
        left.Children.Add(_nav);
        Children.Add(left);

        var scroll = new ScrollViewer { Content = _panel };
        if (classic)
        {
            var page = new Border
            {
                Child = scroll,
                Background = ClassicLook.Solid(0xFFFFFF),
                BorderBrush = ClassicLook.Solid(0xD9D9D9),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 0, 4),
            };
            SetColumn(page, 1);
            Children.Add(page);
        }
        else
        {
            SetColumn(scroll, 1);
            Children.Add(scroll);
        }

        AddNav(Section.General, "", L.T("Settings_General"));
        AddNav(Section.Appearance, "\uE790", L.T("Settings_Appearance"));
        AddNav(Section.Rdp, ConnectionIcons.Icon(ConnectionIcons.Rdp, 16), L.T("Settings_NavRdp"));
        AddNav(Section.Ssh, ConnectionIcons.Icon(ConnectionIcons.Ssh, 16), L.T("Settings_Ssh"));
        AddNav(Section.Files, ConnectionIcons.Icon(ConnectionIcons.Ftp, 16), L.T("Settings_Files"));
        AddNav(Section.Vpn, ConnectionIcons.Icon(ConnectionIcons.Vpn, 16), L.T("Settings_Vpn"));
        AddNav(Section.Security, "", L.T("Settings_Security"));
        AddNav(Section.Backups, "", L.T("Backup_Title"));
        AddNav(Section.About, "", L.T("Settings_NavAbout"));
        _nav.SelectionChanged += (_, _) =>
        {
            if (_nav.SelectedItem is ListViewItem { Tag: Section s })
            {
                _section = s;
                Build();
            }
        };
        _nav.SelectedIndex = 0;
    }

    private AppSettings S => _window.Settings;

    public void Refresh() => Build();

    private void AddNav(Section section, string glyph, string text) => AddNav(section, new FontIcon { Glyph = glyph, FontSize = 16 }, text);

    private void AddNav(Section section, IconElement icon, string text)
    {
        var classic = ClassicLook.On;
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = classic ? 8 : 12 };
        content.Children.Add(icon);
        var name = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center };
        if (classic) name.FontSize = FormLook.ClassicFontSize;
        content.Children.Add(name);
        var item = new ListViewItem { Content = content, Tag = section, MinHeight = classic ? 24 : 34, Height = classic ? 24 : 34 };
        if (classic)
        {
            item.CornerRadius = new CornerRadius(0);
            item.Padding = new Thickness(6, 0, 6, 0);
        }
        _nav.Items.Add(item);
    }

    private void Build()
    {
        _building = true;
        _panel.Children.Clear();
        _group = null;
        _caption = null;
        FormLook.Apply(Resources);
        _panel.Spacing = 0;
        if (!_window.Store.IsOpen)
        {
            _building = false;
            return;
        }
        switch (_section)
        {
            case Section.General:
                BuildGeneral();
                break;
            case Section.Appearance:
                BuildAppearance();
                break;
            case Section.Vpn:
                BuildVpn();
                break;
            case Section.Rdp:
                BuildRdp();
                break;
            case Section.Ssh:
                BuildSsh();
                break;
            case Section.Files:
                BuildFiles();
                break;
            case Section.Security:
                BuildSecurity();
                break;
            case Section.Backups:
                BuildBackups();
                break;
            case Section.About:
                BuildAbout();
                break;
        }
        _building = false;
    }

    // ---- sections ----

    private void BuildGeneral()
    {
        Title(L.T("Settings_General"));
        Combo(L.T("Settings_Language"), L.T("Settings_LanguageHint"), new[] { ("en", "English"), ("ru", "Русский") }, S.Language, async v =>
        {
            S.Language = v;
            if (!await _window.SaveAsync()) return;
            if (await Dialogs.ConfirmAsync(L.T("Settings_Language"), L.T("Settings_LanguageRestart"), L.T("Settings_RestartNow"))) App.Restart();
        });
        // "Like old Windows" is light only (Settings → Appearance → Look).
        Combo(L.T("Settings_Theme"), ClassicLook.On ? L.T("Settings_ThemeClassic") : "",
            new[] { ("system", L.T("Theme_System")), ("light", L.T("Theme_Light")), ("dark", L.T("Theme_Dark")) }, ClassicLook.On ? "light" : S.Theme, async v =>
            {
                S.Theme = v;
                await SaveAndApply();
            }, enabled: !ClassicLook.On);

        Group(L.T("Settings_Updates"));
        Hint(L.T("Settings_UpdatesHint"));
        Toggle(L.T("Settings_CheckOnLaunch"), "", S.CheckUpdates, async v =>
        {
            S.CheckUpdates = v;
            await _window.SaveAsync();
        });
        Toggle(L.T("Settings_GetBetas"), L.T("Settings_GetBetasHint"), _window.GetsBetas, async v =>
        {
            S.GetBetas = v;
            await _window.SaveAsync();
        });
        Row(L.T("Settings_CheckNow"), "", MakeButton(L.T("Settings_CheckButton"), true, () => _window.CheckUpdatesAsync(manual: true)));
    }

    /// <summary>Settings → VPN: what to do with the VPNs sessions go through (a folder chooses its VPN).</summary>
    private void BuildVpn()
    {
        Title(L.T("Settings_Vpn"));
        Hint(L.T("Vpn_SettingsHint"));
        Toggle(L.T("Vpn_AfterLast"), "", S.VpnDisconnectAfterLast, async v =>
        {
            S.VpnDisconnectAfterLast = v;
            await _window.SaveAsync();
        });
        Toggle(L.T("Vpn_OnQuit"), "", S.VpnDisconnectOnQuit, async v =>
        {
            S.VpnDisconnectOnQuit = v;
            await _window.SaveAsync();
        });
        Toggle(L.T("Vpn_ShowInTabBar"), "", S.VpnShowInTabBar, async v =>
        {
            S.VpnShowInTabBar = v;
            await SaveAndApply();
        });
        Toggle(L.T("Vpn_SwitchOthers"), L.T("Vpn_SwitchOthersHint"), S.VpnSwitchOthers, async v =>
        {
            S.VpnSwitchOthers = v;
            await _window.SaveAsync();
        });
        Toggle(L.T("Vpn_AskSwitch"), "", S.VpnAskSwitch, async v =>
        {
            S.VpnAskSwitch = v;
            await _window.SaveAsync();
        });
    }

    /// <summary>Settings → Appearance, grouped as in Orkestro Classic: colours, the connection list, its text and icons, tabs, toolbar.</summary>
    private void BuildAppearance()
    {
        Title(L.T("Settings_Appearance"));
        // The look of the whole program, first (owner, 1.11): taken when the program starts.
        Combo(L.T("Appearance_Look"), L.T("Appearance_LookHint"), new[] { ("windows11", L.T("Look_Windows11")), ("classic", L.T("Look_Classic")) }, S.UiLook, async v =>
        {
            S.UiLook = v;
            if (!await _window.SaveAsync()) return;
            if ((v == "classic") != ClassicLook.On && await Dialogs.ConfirmAsync(L.T("Appearance_Look"), L.T("Appearance_LookRestart"), L.T("Settings_RestartNow"))) App.Restart();
        });

        Group(L.T("Appearance_Colors"));
        if (!ClassicLook.On) Hint(L.T("Appearance_ColorsHint")); // about the dark theme
        AccentCombo();
        ColorCombo(L.T("Appearance_SidebarColor"), "", Look.SidebarColors, Look.SidebarSample,
            S.SidebarColor, S.SidebarCustomColor, async (choice, custom) =>
            {
                S.SidebarColor = choice;
                if (custom is not null) S.SidebarCustomColor = custom;
                await SaveAndApply();
            });
        ColorCombo(L.T("Appearance_TabBarColor"), "", Look.TabBarColors, Look.TabBarSample,
            S.TabBarColor, S.TabBarCustomColor, async (choice, custom) =>
            {
                S.TabBarColor = choice;
                if (custom is not null) S.TabBarCustomColor = custom;
                await SaveAndApply();
            });
        // "Like old Windows": Windows' own menus, always with Orkestro Classic's items and no icons.
        Toggle(L.T("Appearance_ClassicMenu"), ClassicLook.On ? L.T("Appearance_ClassicMenuSystem") : L.T("Appearance_ClassicMenuHint"), S.ClassicMenu || ClassicLook.On, async v =>
        {
            S.ClassicMenu = v;
            await SaveAndApply();
        }, enabled: !ClassicLook.On);

        // VPN panel (owner, 0.53): its own group, right after the colours.
        Group(L.T("Appearance_VpnPanel"));
        Combo(L.T("Appearance_VpnStyle"), L.T("Appearance_VpnPanelHint"),
            new[] { ("list", L.T("VpnLook_List")), ("cards", L.T("VpnLook_Cards")) }, S.VpnPanelLook, async v =>
            {
                S.VpnPanelLook = v;
                await SaveAndApply();
            });
        ColorCombo(L.T("Appearance_VpnPanelColor"), "", Look.VpnPanelColors, c => Look.VpnPanelSample(c, S.TabBarColor, S.TabBarCustomColor),
            S.VpnPanelColor, S.VpnPanelCustomColor, async (choice, custom) =>
            {
                S.VpnPanelColor = choice;
                if (custom is not null) S.VpnPanelCustomColor = custom;
                await SaveAndApply();
            });

        Group(L.T("Appearance_List"));
        Combo(L.T("Settings_Sort"), L.T("Appearance_SortHint"), new[] { ("az", L.T("Tree_SortAz")), ("manual", L.T("Tree_SortManual")) }, S.Sort, async v =>
        {
            S.Sort = v;
            if (await _window.SaveAsync()) _window.RebuildTree();
        });
        Toggle(L.T("Appearance_LockDrag"), L.T("Appearance_LockDragHint"), S.LockTreeDrag, async v =>
        {
            S.LockTreeDrag = v;
            await SaveAndApply();
        });

        Group(L.T("Appearance_Text"));
        Combo(L.T("Appearance_TextSize"), "", Enumerable.Range(11, 7).Select(n => (Num(n), L.F("Appearance_Px", Num(n)))).ToList(), Num(S.ListFontSize), async v =>
        {
            S.ListFontSize = int.Parse(v, CultureInfo.InvariantCulture);
            await SaveAndApply();
        });
        Combo(L.T("Appearance_FontWeight"), "", new[] { ("regular", L.T("Weight_Regular")), ("medium", L.T("Weight_Medium")), ("semibold", L.T("Weight_Semibold")) },
            S.ListFontWeight, async v =>
            {
                S.ListFontWeight = v;
                await SaveAndApply();
            });
        Combo(L.T("Appearance_RowHeight"), "", new[] { 22, 24, 28 }.Select(n => (Num(n), L.F("Appearance_Px", Num(n)))).ToList(), Num(S.ListRowHeight), async v =>
        {
            S.ListRowHeight = int.Parse(v, CultureInfo.InvariantCulture);
            await SaveAndApply();
        });

        Group(L.T("Appearance_Icons"));
        Hint(L.T("Appearance_IconsHint"));
        Combo(L.T("Appearance_IconSize"), "", new[] { 14, 16, 18, 20 }.Select(n => (Num(n), L.F("Appearance_Px", Num(n)))).ToList(), Num(S.ListIconSize), async v =>
        {
            S.ListIconSize = int.Parse(v, CultureInfo.InvariantCulture);
            await SaveAndApply();
        });
        Combo(L.T("Appearance_IconColor"), "", new[] { ("single", L.T("IconColor_Single")), ("type", L.T("IconColor_Type")) }, S.IconColorMode, async v =>
        {
            S.IconColorMode = v;
            await SaveAndApply();
            Build();
        });
        if (S.IconColorMode == "type")
        {
            foreach (var (kind, name) in new[] { ("folder", "Type_Folders"), ("rdp", "Type_Rdp"), ("ssh", "Type_Ssh"), ("ftp", "Type_Ftp") })
            {
                PaletteCombo(L.T(name), S.TypeColor(kind), S.TypeCustomColor(kind), standard: false, async (index, custom) =>
                {
                    S.SetTypeColor(kind, index);
                    if (custom is not null) S.SetTypeCustomColor(kind, custom);
                    await SaveAndApply();
                });
            }
        }
        else
        {
            PaletteCombo(L.T("Appearance_SingleColor"), S.IconColor, S.IconCustomColor, standard: true, async (index, custom) =>
            {
                S.IconColor = index;
                if (custom is not null) S.IconCustomColor = custom;
                await SaveAndApply();
            });
        }

        Group(L.T("Appearance_Tabs"));
        Combo(L.T("Settings_TabWidth"), "", new[] { ("medium", L.T("TabWidth_Medium")), ("fixed", L.T("TabWidth_Fixed")), ("dynamic", L.T("TabWidth_Dynamic")) }, S.TabWidthMode, async v =>
        {
            S.TabWidthMode = v;
            await SaveAndApply();
        });
        Combo(L.T("Appearance_Company"), L.T("Appearance_CompanyHint"),
            new[] { ("always", L.T("Company_Always")), ("same", L.T("Company_Same")), ("never", L.T("Company_Never")) }, S.TabCompanyMode, async v =>
            {
                S.TabCompanyMode = v;
                await SaveAndApply();
            });
        Combo(L.T("Appearance_CompanyWidth"), "",
            new[] { ("short", L.T("CompanyWidth_Short")), ("medium", L.T("CompanyWidth_Medium")), ("long", L.T("CompanyWidth_Long")), ("full", L.T("CompanyWidth_Full")) },
            S.TabCompanyWidth, async v =>
            {
                S.TabCompanyWidth = v;
                await SaveAndApply();
            });
        Toggle(L.T("Appearance_CompanyPlain"), L.T("Appearance_CompanyPlainHint"), S.TabCompanyPlain, async v =>
        {
            S.TabCompanyPlain = v;
            await SaveAndApply();
        });

        Group(L.T("Appearance_Toolbar"));
        ToolbarButtonsCard();
    }

    /// <summary>Accent colour: Windows' own, one of the palette or a custom one; Windows takes it at start, so a restart follows.</summary>
    private void AccentCombo()
    {
        var accent = new Windows.UI.ViewManagement.UISettings().GetColorValue(Windows.UI.ViewManagement.UIColorType.Accent);
        var system = $"#{accent.R:x2}{accent.G:x2}{accent.B:x2}";
        ColorCombo(L.T("Appearance_Accent"), "", Look.AccentColors, c => Look.AccentHex(c, "") ?? system,
            S.AccentColor, S.AccentCustomColor, async (choice, custom) =>
            {
                S.AccentColor = choice;
                if (custom is not null) S.AccentCustomColor = custom;
                if (!await _window.SaveAsync()) return;
                if (await Dialogs.ConfirmAsync(L.T("Appearance_Accent"), L.T("Appearance_AccentRestart"), L.T("Settings_RestartNow"))) App.Restart();
            });
    }

    private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);

    private async Task SaveAndApply()
    {
        if (await _window.SaveAsync()) _window.ApplySettingsToUi();
    }

    /// <summary>A small rounded square of a colour, for the colour lists.</summary>
    private static Border Swatch(Windows.UI.Color color) => new()
    {
        Width = 16,
        Height = 16,
        Style = FormLook.Styled("OrkSwatch"),
        Background = new SolidColorBrush(color),
        VerticalAlignment = VerticalAlignment.Center,
    };

    private static Windows.UI.Color ColorOf(string hex)
    {
        var (r, g, b) = Look.Rgb(hex);
        return Windows.UI.Color.FromArgb(0xff, r, g, b);
    }

    private static StackPanel SwatchItem(Windows.UI.Color? color, string text, string glyph = "")
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        if (color is { } c) row.Children.Add(Swatch(c));
        else row.Children.Add(new FontIcon { Glyph = glyph, FontSize = 14, Width = 16 });
        row.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        return row;
    }

    /// <summary>A colour list: a square and a name per colour, then "Custom colour…" (a colour picker).</summary>
    private void ColorCombo(string title, string hint, string[] choices, Func<string, string> sample, string current, string custom,
        Func<string, string?, Task> changed)
    {
        var box = new ComboBox();
        foreach (var c in choices) box.Items.Add(SwatchItem(ColorOf(sample(c)), L.T(string.Concat("Color_", c))));
        var customText = Look.IsHex(custom) ? L.F("Color_CustomValue", custom.ToUpperInvariant()) : L.T("Color_Custom");
        box.Items.Add(SwatchItem(Look.IsHex(custom) ? ColorOf(custom) : null, customText, ""));
        var index = Array.IndexOf(choices, current);
        box.SelectedIndex = current == "custom" ? choices.Length : Math.Max(0, index);
        var last = box.SelectedIndex;
        box.SelectionChanged += async (_, _) =>
        {
            if (_building || box.SelectedIndex < 0) return;
            if (box.SelectedIndex < choices.Length)
            {
                last = box.SelectedIndex;
                await changed(choices[box.SelectedIndex], null);
                return;
            }
            var picked = await PickColorAsync(title, Look.IsHex(custom) ? custom : sample(current == "custom" ? choices[0] : current));
            if (picked is null)
            {
                _building = true;
                box.SelectedIndex = last;
                _building = false;
                return;
            }
            await changed("custom", picked);
            Build();
        };
        Row(title, hint, box);
    }

    private static async Task<string?> PickColorAsync(string title, string start)
    {
        var picker = new ColorPicker
        {
            Color = ColorOf(start),
            IsAlphaEnabled = false,
            IsMoreButtonVisible = false,
            IsColorChannelTextInputVisible = false,
            IsHexInputVisible = true,
        };
        var dialog = new ContentDialog
        {
            Title = title,
            Content = picker,
            PrimaryButtonText = L.T("Common_Ok"),
            CloseButtonText = L.T("Common_Cancel"),
            DefaultButton = ContentDialogButton.Primary,
        };
        if (await Dialogs.ShowAsync(dialog) != ContentDialogResult.Primary) return null;
        var c = picker.Color;
        return $"#{c.R:x2}{c.G:x2}{c.B:x2}";
    }

    /// <summary>
    /// An icon colour: (the standard grey,) Windows' accent colour, one of the eight of Orkestro
    /// Classic or a custom one (index -3, -1, 0–7, -2, as in Orkestro Classic's fields).
    /// </summary>
    private void PaletteCombo(string title, int current, string custom, bool standard, Func<int, string?, Task> changed)
    {
        var names = new[] { "Blue", "Purple", "Pink", "Red", "Orange", "Yellow", "Green", "Graphite" };
        var values = new List<int>();
        var box = new ComboBox();
        if (standard)
        {
            box.Items.Add(SwatchItem(Windows.UI.Color.FromArgb(0xff, 0x8a, 0x8a, 0x8a), L.T("Palette_Standard")));
            values.Add(-3);
        }
        var accent = new Windows.UI.ViewManagement.UISettings().GetColorValue(Windows.UI.ViewManagement.UIColorType.Accent);
        box.Items.Add(SwatchItem(accent, L.T("Palette_Accent")));
        values.Add(-1);
        for (var i = 0; i < names.Length; i++)
        {
            box.Items.Add(SwatchItem(ColorOf(Look.Palette[i]), L.T(string.Concat("Palette_", names[i]))));
            values.Add(i);
        }
        box.Items.Add(SwatchItem(Look.IsHex(custom) ? ColorOf(custom) : null,
            Look.IsHex(custom) ? L.F("Color_CustomValue", custom.ToUpperInvariant()) : L.T("Color_Custom"), "\uE790"));
        values.Add(-2);
        var index = values.IndexOf(current);
        box.SelectedIndex = index >= 0 ? index : 0;
        var last = box.SelectedIndex;
        box.SelectionChanged += async (_, _) =>
        {
            if (_building || box.SelectedIndex < 0) return;
            var value = values[box.SelectedIndex];
            if (value != -2)
            {
                last = box.SelectedIndex;
                await changed(value, null);
                return;
            }
            var picked = await PickColorAsync(title, Look.IsHex(custom) ? custom : Look.Palette[0]);
            if (picked is null)
            {
                _building = true;
                box.SelectedIndex = last;
                _building = false;
                return;
            }
            await changed(-2, picked);
            Build();
        };
        Row(title, "", box);
    }

    /// <summary>Which toolbar buttons show and in which order: tick them, drag them up and down.</summary>
    /// <summary>
    /// The toolbar's buttons: the list holds only the buttons on the toolbar (ticked; dragged to
    /// change the order). Unticked, a button leaves the toolbar and the list and goes into
    /// "Add a button", from where it comes back at the end.
    /// </summary>
    private void ToolbarButtonsCard()
    {
        var list = new ListView
        {
            SelectionMode = ListViewSelectionMode.None,
            CanReorderItems = true,
            CanDragItems = true,
            AllowDrop = true,
            MinWidth = 260,
        };
        var addMenu = new MenuFlyout();
        var addButton = new DropDownButton { Content = L.T("Appearance_ToolbarAdd"), Flyout = addMenu };
        async Task Save()
        {
            S.ToolbarButtons = list.Items.OfType<ListViewItem>().Select(i => (string)i.Tag).ToList();
            await SaveAndApply();
        }
        (string Glyph, string Name)? Catalog(string key)
        {
            var (_, glyph, name) = MainWindow.ToolbarCatalog.FirstOrDefault(c => c.Key == key);
            return name is null ? null : (glyph, L.T(string.Concat("Toolbar_Name_", name)));
        }
        void UpdateAdd() => addButton.IsEnabled = addMenu.Items.Count > 0;
        void AddRow(string key)
        {
            if (Catalog(key) is not { } c) return;
            var grid = new Grid { ColumnSpacing = 8 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var check = new CheckBox { IsChecked = true, MinWidth = 0 };
            grid.Children.Add(check);
            var icon = MainWindow.ToolbarIcon(key, c.Glyph, 15);
            icon.VerticalAlignment = VerticalAlignment.Center;
            SetColumn(icon, 1);
            grid.Children.Add(icon);
            var text = new TextBlock { Text = c.Name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            SetColumn(text, 2);
            grid.Children.Add(text);
            var grip = new FontIcon { Glyph = "\uE76F", FontSize = 14, Style = FormLook.Styled("OrkSecondaryIcon"), VerticalAlignment = VerticalAlignment.Center };
            SetColumn(grip, 3);
            grid.Children.Add(grip);
            var row = new ListViewItem { Content = grid, Tag = key, HorizontalContentAlignment = HorizontalAlignment.Stretch, MinHeight = 36 };
            check.Click += async (_, _) =>
            {
                // Unticked: off the toolbar and out of the list, into "Add a button".
                list.Items.Remove(row);
                AddChoice(key);
                await Save();
            };
            list.Items.Add(row);
        }
        void AddChoice(string key)
        {
            if (Catalog(key) is not { } c) return;
            var item = new MenuFlyoutItem { Text = c.Name, Icon = MainWindow.ToolbarIcon(key, c.Glyph, 16) };
            item.Click += async (_, _) =>
            {
                addMenu.Items.Remove(item);
                UpdateAdd();
                AddRow(key);
                await Save();
            };
            // In the catalogue's order.
            var order = Array.IndexOf(AppSettings.AllToolbarButtons, key);
            var at = addMenu.Items.OfType<MenuFlyoutItem>().TakeWhile(i => Array.IndexOf(AppSettings.AllToolbarButtons, (string)i.Tag) < order).Count();
            item.Tag = key;
            addMenu.Items.Insert(at, item);
            Menus.Prepare(addMenu);
            UpdateAdd();
        }
        var shown = S.ToolbarButtons;
        foreach (var key in shown) AddRow(key);
        foreach (var key in AppSettings.AllToolbarButtons.Where(k => !shown.Contains(k))) AddChoice(key);
        UpdateAdd();
        list.DragItemsCompleted += async (_, _) => await Save();
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(new TextBlock { Text = L.T("Appearance_ToolbarButtons") });
        panel.Children.Add(new TextBlock { Text = L.T("Appearance_ToolbarButtonsHint"), Style = FormLook.Styled("OrkHint") });
        panel.Children.Add(list);
        panel.Children.Add(addButton);
        Add(new Border
        {
            Child = panel,
            Style = FormLook.Styled("OrkCard"),
            Padding = new Thickness(16, 12, 16, 12),
        });
    }

    private void BuildRdp()
    {
        Title(L.T("Settings_Rdp"));
        Hint(L.T("Settings_RdpHint"));
        Combo(L.T("Settings_RdpResolution"), "", ConnectionEditor.Resolutions.Select(r => (r, ConnectionEditor.ResolutionText(r))).ToList(), S.RdpResolution, async v =>
        {
            S.RdpResolution = v;
            await _window.SaveAsync();
        });
        Combo(L.T("Settings_RdpZoom"), "", ConnectionEditor.Zooms.Select(z => (z.ToString(CultureInfo.InvariantCulture), $"{z} %")).ToList(),
            S.RdpZoom.ToString(CultureInfo.InvariantCulture), async v =>
            {
                S.RdpZoom = int.Parse(v, CultureInfo.InvariantCulture);
                await _window.SaveAsync();
            });
        Toggle(L.T("Settings_RdpHighDpi"), L.T("Settings_RdpHighDpiHint"), S.RdpHighDpi, async v =>
        {
            S.RdpHighDpi = v;
            await _window.SaveAsync();
        });
        Combo(L.T("Settings_RdpColorDepth"), "", new[] { "32", "24", "16", "15" }.Select(b => (b, L.F("Settings_Bits", b))).ToList(),
            S.RdpColorDepth.ToString(CultureInfo.InvariantCulture), async v =>
            {
                S.RdpColorDepth = int.Parse(v, CultureInfo.InvariantCulture);
                await _window.SaveAsync();
            });
        Toggle(L.T("Settings_RdpClipboard"), "", S.RdpClipboard, async v =>
        {
            S.RdpClipboard = v;
            await _window.SaveAsync();
        });
        Combo(L.T("Settings_RdpSound"), "", new[] { ("local", L.T("Sound_Local")), ("remote", L.T("Sound_Remote")), ("off", L.T("Sound_Off")) }, S.RdpSound, async v =>
        {
            S.RdpSound = v;
            await _window.SaveAsync();
        });
        Toggle(L.T("Settings_RdpNla"), L.T("Settings_RdpNlaHint"), S.RdpNla, async v =>
        {
            S.RdpNla = v;
            await _window.SaveAsync();
        });
        Toggle(L.T("Settings_RdpCertCheck"), L.T("Settings_RdpCertCheckHint"), S.RdpCertCheck, async v =>
        {
            S.RdpCertCheck = v;
            await _window.SaveAsync();
        });

        Group(L.T("Perf_Title"));
        Hint(L.T("Perf_Hint"));
        foreach (var key in AppSettings.RdpPerfKeys)
        {
            Toggle(L.T(string.Concat("Perf_", key)), "", S.RdpPerf(key), async v =>
            {
                S.SetRdpPerf(key, v);
                await _window.SaveAsync();
            });
        }
    }

    private void BuildSsh()
    {
        Title(L.T("Settings_Ssh"));
        Hint(L.T("Settings_SshNewSessions"));
        Combo(L.T("Settings_TerminalTheme"), "", new[] { ("dark", L.T("Terminal_Dark")), ("light", L.T("Terminal_Light")), ("app", L.T("Terminal_App")) }, S.TerminalTheme, async v =>
        {
            S.TerminalTheme = v;
            await _window.SaveAsync();
        });
        Number(L.T("Settings_FontSize"), S.SshFontSize, 9, 28, 1, async v =>
        {
            S.SshFontSize = v;
            await _window.SaveAsync();
        });
        Number(L.T("Settings_Scrollback"), S.SshScrollback, 1000, 100000, 1000, async v =>
        {
            S.SshScrollback = v;
            await _window.SaveAsync();
        });
        Toggle(L.T("Settings_HostKeyCheck"), L.T("Settings_HostKeyCheckHint"), S.SshHostKeyCheck, async v =>
        {
            S.SshHostKeyCheck = v;
            await _window.SaveAsync();
        });
    }

    /// <summary>FTP/SFTP, as in Orkestro Classic: downloads, uploads, opening files, the list, new connections, FTPS.</summary>
    private void BuildFiles()
    {
        Title(L.T("Settings_Files"));
        Hint(L.T("Settings_FilesHint"));

        Group(L.T("Settings_FilesDownloads"));
        var modes = new[] { ("downloads", L.T("FilesDownload_Downloads")), ("ask", L.T("FilesDownload_Ask")), ("custom", L.T("FilesDownload_Custom")) };
        Combo(L.T("Settings_FilesDownloadTo"), "", modes, S.FilesDownloadMode, async v =>
        {
            if (v == "custom" && !Directory.Exists(S.FilesDownloadDir))
            {
                if (await PickFolderAsync() is not { } dir)
                {
                    DispatcherQueue.TryEnqueue(Build); // cancelled: the list shows what it was
                    return;
                }
                S.FilesDownloadDir = dir;
            }
            S.FilesDownloadMode = v;
            await _window.SaveAsync();
            DispatcherQueue.TryEnqueue(Build);
        });
        if (S.FilesDownloadMode == "custom")
        {
            var choose = new Button { Content = L.T("Settings_Choose") };
            choose.Click += async (_, _) =>
            {
                if (await PickFolderAsync() is not { } dir) return;
                S.FilesDownloadDir = dir;
                await _window.SaveAsync();
                Build();
            };
            Row(L.T("Settings_FilesFolder"), S.FilesDownloadDir, choose);
        }

        Group(L.T("Settings_FilesUploads"));
        var conflicts = new[] { ("replace", L.T("FilesConflict_Replace")), ("ask", L.T("FilesConflict_Ask")), ("skip", L.T("FilesConflict_Skip")) };
        Combo(L.T("Settings_FilesConflict"), L.T("Settings_FilesConflictHint"), conflicts, S.FilesConflict, async v =>
        {
            S.FilesConflict = v;
            await _window.SaveAsync();
        });

        Group(L.T("Settings_FilesOpening"));
        var clicks = new[]
        {
            ("open", L.T("FilesDoubleClick_Open")), ("auto", L.T("FilesDoubleClick_Auto")),
            ("edit", L.T("FilesDoubleClick_Edit")), ("download", L.T("FilesDoubleClick_Download")),
        };
        Combo(L.T("Settings_FilesDoubleClick"), "", clicks, S.FilesDoubleClick, async v =>
        {
            S.FilesDoubleClick = v;
            await _window.SaveAsync();
        });
        const string pick = "\u0000pick";
        var editors = new List<(string, string)> { ("", L.T("Settings_FilesNotepad")) };
        if (S.FilesEditor.Length > 0) editors.Add((S.FilesEditor, Path.GetFileNameWithoutExtension(S.FilesEditor)));
        editors.Add((pick, L.T("Settings_FilesPickEditor")));
        Combo(L.T("Settings_FilesEditor"), S.FilesEditor, editors, S.FilesEditor, async v =>
        {
            if (v == pick)
            {
                if (await PickProgramAsync() is { } exe)
                {
                    S.FilesEditor = exe;
                    await _window.SaveAsync();
                }
                DispatcherQueue.TryEnqueue(Build);
                return;
            }
            S.FilesEditor = v;
            await _window.SaveAsync();
            DispatcherQueue.TryEnqueue(Build);
        });

        Group(L.T("Settings_FilesList"));
        Toggle(L.T("Files_ShowHidden"), "", S.FilesShowHidden, async v =>
        {
            S.FilesShowHidden = v;
            await _window.SaveAsync();
        });
        var counts = new[] { ("1", "1"), ("2", "2"), ("3", "3"), ("4", "4") };
        Combo(L.T("Settings_FilesParallel"), "", counts, S.FilesParallel.ToString(CultureInfo.InvariantCulture), async v =>
        {
            S.FilesParallel = int.Parse(v, CultureInfo.InvariantCulture);
            await _window.SaveAsync();
        });

        Group(L.T("Settings_FilesNew"));
        var protocols = new[]
        {
            ("sftp", L.T("Protocol_sftp")), ("explicit", L.T("Protocol_explicit")),
            ("implicit", L.T("Protocol_implicit")), ("none", L.T("Protocol_none")),
        };
        Combo(L.T("Editor_Protocol"), "", protocols, S.FtpDefaultProtocol, async v =>
        {
            S.FtpDefaultProtocol = v;
            await _window.SaveAsync();
        });

        Group(L.T("EditorGroup_Security"));
        Toggle(L.T("Settings_FtpsCertCheck"), L.T("Settings_FtpsCertCheckHint"), S.FtpsCertCheck, async v =>
        {
            S.FtpsCertCheck = v;
            await _window.SaveAsync();
        });
    }

    private async Task<string?> PickFolderAsync()
    {
        var picker = new Windows.Storage.Pickers.FolderPicker { SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.Downloads };
        picker.FileTypeFilter.Add("*");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, _window.Hwnd);
        return (await picker.PickSingleFolderAsync())?.Path;
    }

    private async Task<string?> PickProgramAsync()
    {
        var picker = new Windows.Storage.Pickers.FileOpenPicker { SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.ComputerFolder };
        picker.FileTypeFilter.Add(".exe");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, _window.Hwnd);
        return (await picker.PickSingleFileAsync())?.Path;
    }

    private void BuildSecurity()
    {
        Title(L.T("Settings_Security"));
        var unlocked = _window.Store.Status == VaultStatus.Unlocked;
        // There is always a password (owner, 0.42): the default one until the user sets their own. Locked means one's
        // own: the default password opens the file by itself.
        var byDefault = unlocked && (!_window.Store.HasMasterPassword || _window.Store.UsesDefaultPassword);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (byDefault)
        {
            buttons.Children.Add(MakeButton(L.T("Settings_MasterSetOwn"), unlocked, SetOwnPasswordAsync));
            // The password itself is not shown, and there is no Copy (owner, 0.47): it is in the file next to the backups.
            Row(L.T("Settings_MasterDefault"), L.T("Settings_MasterDefaultHint"), buttons);
        }
        else
        {
            // No way back to the default password (owner, 0.47): one's own changes only to another one's own.
            buttons.Children.Add(MakeButton(L.T("Settings_MasterChange"), unlocked, ChangeMasterAsync));
            Row(L.T("Settings_MasterOwn"), L.T("Settings_MasterOwnHint"), buttons);
            // This computer's copy of the password's key (master.key): no password at the start. With the default
            // password there is nothing to choose: it opens the file by itself.
            var remember = FormLook.Switch(_window.Store.IsRemembered, async on =>
            {
                if (_building) return;
                try
                {
                    await _window.Store.SetRememberedAsync(on);
                    Log.Info($"password: remembered {on} (settings)");
                }
                catch (Exception e)
                {
                    Log.Error("remember password", e);
                    await Dialogs.MessageAsync(L.T("Settings_Security"), L.F("Settings_MasterFailed", e.Message));
                    Build();
                }
            });
            remember.IsHitTestVisible = unlocked;
            remember.Opacity = unlocked ? 1 : 0.5;
            Row(L.T("Master_Remember"), L.T("Settings_RememberHint"), remember);
        }

        Group(L.T("Settings_VaultFile"));
        Row(L.T("Settings_VaultFile"), AppPaths.VaultFile, MakeButton(L.T("Settings_OpenFolder"), true, () =>
        {
            MainWindow.OpenFolder(AppPaths.DocumentsFolder);
            return Task.CompletedTask;
        }));
    }

    private void BuildBackups()
    {
        Title(L.T("Backup_Title"));
        Hint(L.T("Backup_Hint"));
        Toggle(L.T("Backup_Enabled"), "", S.BackupEnabled, async v =>
        {
            S.BackupEnabled = v;
            await _window.SaveAsync();
        });
        Combo(L.T("Backup_Frequency"), "", new[] { ("daily", L.T("Backup_Daily")), ("weekly", L.T("Backup_Weekly")), ("launch", L.T("Backup_Launch")) }, S.BackupFrequency, async v =>
        {
            S.BackupFrequency = v;
            await _window.SaveAsync();
        });
        var keepChoices = new[] { 3, 5, 7, 10, 14, 30 }.Union(new[] { S.BackupKeep }).OrderBy(n => n)
            .Select(n => (n.ToString(CultureInfo.InvariantCulture), L.P("Backup_KeepN", n))).ToList();
        Combo(L.T("Backup_Keep"), "", keepChoices, S.BackupKeep.ToString(CultureInfo.InvariantCulture), async v =>
        {
            S.BackupKeep = int.Parse(v, CultureInfo.InvariantCulture);
            await _window.SaveAsync();
        });
        var folder = _window.RefreshBackupFolder();
        var chosen = AppPaths.ChosenBackupFolder;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(MakeButton(L.T("Backup_Now"), true, BackupNowAsync));
        buttons.Children.Add(MakeButton(L.T("Backup_Change"), true, ChangeBackupFolderAsync));
        buttons.Children.Add(MakeButton(L.T("Settings_OpenFolder"), true, () =>
        {
            MainWindow.OpenFolder(_window.Store.Paths.BackupDir);
            return Task.CompletedTask;
        }));
        // A chosen folder that can't be reached now: the backups go to the default one meanwhile, and it says so.
        var where = chosen is not null && !AppPaths.SamePath(chosen, folder) ? L.F("Backup_FolderMissing", chosen, folder) : folder;
        Row(L.T("Backup_Folder"), where, buttons);

        Group(L.T("Backup_List"));
        _backups = new StackPanel();
        Add(GroupCard(_backups));
        _ = FillBackupsAsync(_backups, ++_backupsFill);
    }

    private void BuildAbout()
    {
        Title(L.T("Settings_NavAbout"));
        Row(L.F("About_Version", AppPaths.DisplayVersion), L.T("About_Text"),
            new HyperlinkButton { Content = L.T("About_Releases"), NavigateUri = new Uri(AppPaths.ReleasesUrl) });
        Row(L.T("Settings_Log"), L.T("Settings_LogHint"), MakeButton(L.T("Menu_OpenLog"), true, () =>
        {
            MainWindow.OpenFolder(AppPaths.OwnLocalData);
            return Task.CompletedTask;
        }));
    }

    // ---- master password ----

    /// <summary>
    /// From the default password to one's own; this computer keeps remembering it. Then a window says once what became
    /// of the default password's file, and offers the old password for backups copied elsewhere before (owner, 0.47).
    /// </summary>
    private async Task SetOwnPasswordAsync()
    {
        var pw = await Dialogs.NewPasswordAsync(L.T("Settings_MasterSetOwnTitle"), L.T("Master_Warning"), L.T("Settings_MasterSetOwnButton"), 4, "Settings_TooShort");
        if (pw is null) return;
        if (!_window.Store.HasMasterPassword)
        {
            await RunAsync(() => _window.Store.EnableMasterPasswordAsync(pw, remember: true), L.T("Settings_MasterOwnSet"));
            return;
        }
        (string Old, int Skipped)? done = null;
        await RunAsync(async () => done = await _window.Store.SetOwnPasswordAsync(pw), null,
            () => done is { } d ? OwnPasswordSetAsync(d.Old, d.Skipped) : Task.CompletedTask);
    }

    /// <summary>"Your own password is set": the old password is not shown, only copied (owner, 0.47).</summary>
    private async Task OwnPasswordSetAsync(string old, int skipped)
    {
        var d = new ContentDialog
        {
            Title = L.T("Master_OwnSetTitle"),
            Content = Dialogs.Text(skipped == 0 ? L.T("Master_OwnSetText") : L.P("Master_OwnSetKept", skipped)),
            PrimaryButtonText = L.T("Master_CopyOld"),
            CloseButtonText = L.T("Common_Done"),
            DefaultButton = ContentDialogButton.Close,
        };
        d.PrimaryButtonClick += (_, args) =>
        {
            args.Cancel = true;
            _window.CopyPasswordText(old);
        };
        await Dialogs.ShowAsync(d);
    }

    /// <summary>Checks the current password for a password window; a right one is handed to <paramref name="keep"/>.</summary>
    private Func<string, Task<string?>> CurrentPassword(Action<string> keep) => async pw =>
    {
        try
        {
            if (!await _window.Store.CheckPasswordAsync(pw)) return L.T("Lock_Wrong");
            keep(pw);
            return null;
        }
        catch (Exception e)
        {
            return e.Message;
        }
    };

    private async Task ChangeMasterAsync()
    {
        string? current = null;
        var ok = await Dialogs.PasswordAsync(L.T("Settings_MasterChange"), L.T("Settings_CurrentPassword"), L.T("Common_Next"), CurrentPassword(pw => current = pw));
        if (!ok || current is null) return;
        var pw = await Dialogs.NewPasswordAsync(L.T("Settings_MasterChange"), L.T("Settings_NewPassword"), L.T("Common_Save"), 4, "Settings_TooShort");
        if (pw is null) return;
        await RunAsync(() => _window.Store.ChangeMasterPasswordAsync(current, pw), L.T("Settings_MasterChanged"));
    }

    private async Task RunAsync(Func<Task> action, string? done, Func<Task>? then = null)
    {
        if (!_window.EnsureWritable()) return;
        try
        {
            await action();
            if (done is not null) await Dialogs.MessageAsync(L.T("Settings_Security"), done);
            if (then is not null) await then();
            await _window.TellUnreadablePasswordsAsync();
        }
        catch (VaultChangedOnDiskException)
        {
            await _window.ReloadFromDiskAsync();
            await Dialogs.MessageAsync(L.T("Vault_ChangedTitle"), L.T("Vault_ChangedText"));
        }
        catch (WrongPasswordException)
        {
            await Dialogs.MessageAsync(L.T("Settings_Security"), L.T("Lock_Wrong"));
        }
        catch (VaultException e)
        {
            Log.Error("master password", e);
            await Dialogs.MessageAsync(L.T("Settings_Security"), L.F("Settings_MasterFailed", L.T(e.Key)));
        }
        catch (Exception e)
        {
            Log.Error("master password", e);
            await Dialogs.MessageAsync(L.T("Settings_Security"), L.F("Settings_MasterFailed", e.Message));
        }
        Build();
    }

    // ---- backups ----

    /// <summary>
    /// Settings → Backups → Change…: another folder for the backups (owner, 0.43). The backups and the password files
    /// move to it without a question (owner, 0.47, as in Orkestro X; copied first, the old ones removed only when every
    /// copy is there); a folder that already has backups warns first: Keep counts them with these. Choosing
    /// Documents\Orkestro\Backups goes back to the default one (no warning: only this computer's backups are there).
    /// </summary>
    private async Task ChangeBackupFolderAsync()
    {
        var picker = new Windows.Storage.Pickers.FolderPicker { SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.DocumentsLibrary };
        picker.FileTypeFilter.Add("*");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, _window.Hwnd);
        var picked = await picker.PickSingleFolderAsync();
        if (picked is null) return;
        var target = picked.Path;
        var current = _window.Store.Paths.BackupDir;
        if (AppPaths.SamePath(target, current))
        {
            AppPaths.ChooseBackupFolder(target);
            Build();
            return;
        }
        if (!AppPaths.SamePath(target, AppPaths.DefaultBackupFolder) && VaultStore.CountBackupsIn(target) > 0)
        {
            var keep = L.P("Backup_KeepN", S.BackupKeep).ToLower(CultureInfo.CurrentUICulture);
            if (!await Dialogs.ConfirmAsync(L.T("Backup_Folder"), L.F("Backup_FolderHasBackups", keep), L.T("Backup_UseThisFolder"), yesIsDefault: true)) return;
        }
        try
        {
            var moved = await _window.Store.MoveBackupsAsync(target);
            AppPaths.ChooseBackupFolder(target);
            Log.Info($"backups: folder changed ({(AppPaths.ChosenBackupFolder is null ? "the default one" : "a chosen one")}), {moved} moved");
        }
        catch (Exception e)
        {
            Log.Error("backup folder", e);
            await Dialogs.MessageAsync(L.T("Backup_Title"), L.F("Backup_MoveFailed", e.Message));
        }
        Build();
    }

    private async Task BackupNowAsync()
    {
        try
        {
            await _window.GatherBackupsAsync();
            await _window.Store.BackupAsync("manual", S.BackupKeep);
            _window.ShowStatus(L.T("Backup_Made"), InfoBarSeverity.Success);
        }
        catch (Exception e)
        {
            Log.Error("backup", e);
            await Dialogs.MessageAsync(L.T("Backup_Title"), e.Message);
        }
        await FillBackupsAsync(_backups, ++_backupsFill);
    }

    /// <summary>Only the newest fill writes, into its own panel: an older one still under way leaves.</summary>
    private async Task FillBackupsAsync(StackPanel panel, int fill)
    {
        List<BackupInfo> list;
        try
        {
            list = await _window.Store.ListBackupsAsync();
        }
        catch (Exception e)
        {
            Log.Error("list backups", e);
            list = [];
        }
        if (fill != _backupsFill) return;
        panel.Children.Clear();
        // First: a backup kept anywhere else (owner, 1.3).
        AddRow(panel, Card(L.T("Backup_FromFile"), L.T("Backup_FromFileHint"), MakeButton(L.T("Backup_RestoreFromFile"), true, RestoreFromFileAsync)));
        if (list.Count == 0)
        {
            panel.Children.Add(new TextBlock { Text = L.T("Backup_Empty"), Style = FormLook.Styled("OrkSecondaryText"), Margin = new Thickness(16, 12, 16, 12) });
            return;
        }
        foreach (var b in list)
        {
            var kind = b.Kind switch
            {
                BackupKind.Auto => L.T("Backup_KindAuto"),
                BackupKind.Restore => L.T("Backup_KindRestore"),
                BackupKind.Update => L.F("Backup_KindUpdate", b.Version ?? ""),
                _ => L.T("Backup_KindManual"),
            };
            var access = b.Access switch
            {
                BackupAccess.Master => " · " + L.T("Backup_WithMaster"),
                BackupAccess.OtherKey => " · " + L.T("Backup_OtherKeyShort"),
                BackupAccess.Damaged => " · " + L.T("Backup_Damaged"),
                _ => "",
            };
            // Some of its passwords don't open (it was made from a damaged file): restoring it still brings the rest back.
            if (b.Unreadable > 0) access += " · " + L.F("Backup_Unreadable", b.Unreadable);
            var when = b.Time.ToLocalTime().ToString("g", Strings.Culture);
            var canRestore = b.Access is BackupAccess.Key or BackupAccess.Master;
            var restore = MakeButton(L.T("Backup_Restore"), canRestore, async () =>
            {
                if (!await Dialogs.ConfirmAsync(L.T("Backup_Restore"), L.F("Backup_RestoreConfirm", when), L.T("Backup_Restore"))) return;
                await _window.RestoreBackupAsync(b.Name);
                Build();
            });
            AddRow(panel, Card(when, $"{kind} · {SizeText(b.Size)}{access}", restore, hintIsDetail: true));
        }
    }

    private async Task RestoreFromFileAsync()
    {
        var picker = new Windows.Storage.Pickers.FileOpenPicker { SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.ComputerFolder };
        picker.FileTypeFilter.Add(".orkestro");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, _window.Hwnd);
        if (await picker.PickSingleFileAsync() is not { } file) return;
        if (!await Dialogs.ConfirmAsync(L.T("Backup_Restore"), L.F("Backup_RestoreFileConfirm", file.Name), L.T("Backup_Restore"))) return;
        await _window.RestoreBackupFileAsync(file.Path);
        Build();
    }

    private static string SizeText(long bytes) =>
        bytes < 1024 ? L.F("Size_Bytes", bytes) : L.F("Size_Kilobytes", Math.Round(bytes / 1024.0, 1));

    // ---- building blocks ----

    private static Style St(string key) => (Style)Application.Current.Resources[key];



    /// <summary>Width of every list and box at the right of a row (Orkestro Classic: 250 px).</summary>
    private const double BoxWidth = 250;

    private void Title(string text)
    {
        var title = new TextBlock
        {
            Text = text,
            Style = St("TitleTextBlockStyle"),
            Margin = new Thickness(0, 0, 0, 8),
        };
        if (ClassicLook.On) title.FontSize = 16; // older windows: a smaller heading
        Add(title);
    }

    /// <summary>A heading inside a section ("Like old Windows": the caption of the next rows' group box).</summary>
    private void Group(string text)
    {
        if (ClassicLook.On)
        {
            Add(null);
            _caption = text;
            return;
        }
        Add(new TextBlock
        {
            Text = text,
            Style = St("BodyStrongTextBlockStyle"),
            Margin = new Thickness(2, 14, 0, 6),
        });
    }

    /// <summary>"Like old Windows": the caption waiting for its group box (<see cref="Group"/>).</summary>
    private string? _caption;

    private void Hint(string text)
    {
        if (text.Length == 0) return;
        var words = new TextBlock { Text = text, Style = FormLook.Styled("OrkHint"), Margin = new Thickness(2, 0, 0, 8) };
        if (ClassicLook.On && _caption is not null)
        {
            // A group's words: inside its box, before its rows.
            words.FontSize = FormLook.ClassicFontSize - 0.5;
            words.Margin = new Thickness(0, 0, 0, 6);
            OpenGroup().Children.Add(words);
            return;
        }
        Add(words);
    }

    /// <summary>The card (or, "Like old Windows", the group box) the next rows go into.</summary>
    private StackPanel OpenGroup()
    {
        if (_group is not null) return _group;
        _group = new StackPanel();
        if (ClassicLook.On)
        {
            _panel.Children.Add(_caption is { } caption ? FormLook.GroupBox(caption, _group) : _group);
            _caption = null;
        }
        else _panel.Children.Add(GroupCard(_group));
        return _group;
    }

    /// <summary>
    /// One setting: its name at the left and its list, box or switch at the right on one line, the
    /// hint under them across the row; every list and box of one width (as in Orkestro Classic).
    /// </summary>
    private Border Card(string title, string hint, FrameworkElement control, bool hintIsDetail = false)
    {
        _ = hintIsDetail;
        control.HorizontalAlignment = HorizontalAlignment.Right;
        FormLook.Prepare(control, BoxWidth);
        return FormLook.Row(title, hint, control, null, null);
    }

    private void Row(string title, string hint, FrameworkElement control) => AddRow(OpenGroup(), Card(title, hint, control));

    /// <summary>Something that is not a row: the rows after it go into a new card (null: only that).</summary>
    private void Add(UIElement? element)
    {
        _group = null;
        if (element is null) return;
        // "Like old Windows": a group whose first thing is no row keeps its heading as a line of text.
        if (_caption is { } caption)
        {
            _caption = null;
            _panel.Children.Add(new TextBlock { Text = caption, Style = St("BodyStrongTextBlockStyle"), FontSize = FormLook.ClassicFontSize, Margin = new Thickness(2, 12, 0, 4) });
        }
        _panel.Children.Add(element);
    }

    private static Border GroupCard(StackPanel rows) => FormLook.Card(rows);

    private static void AddRow(StackPanel rows, Border row) => FormLook.AddRow(rows, row);

    private void Combo(string title, string hint, IReadOnlyList<(string Value, string Text)> items, string current, Func<string, Task> changed, bool enabled = true)
    {
        var box = new ComboBox { IsEnabled = enabled };
        foreach (var (_, text) in items) box.Items.Add(text);
        box.SelectedIndex = Math.Max(0, items.ToList().FindIndex(i => i.Value == current));
        box.SelectionChanged += async (_, _) =>
        {
            if (_building || box.SelectedIndex < 0) return;
            await changed(items[box.SelectedIndex].Value);
        };
        Row(title, hint, box);
    }

    private void Toggle(string title, string hint, bool value, Func<bool, Task> changed, bool enabled = true)
    {
        var control = FormLook.Switch(value, async on =>
        {
            if (!_building) await changed(on);
        });
        if (!enabled)
        {
            foreach (var part in control.Children.OfType<Control>()) part.IsEnabled = false;
        }
        Row(title, hint, control);
    }

    private void Number(string title, int value, int min, int max, int step, Func<int, Task> changed)
    {
        var box = new NumberBox
        {
            Value = value,
            Minimum = min,
            Maximum = max,
            SmallChange = step,
            LargeChange = step * 10,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline,
        };
        box.ValueChanged += async (_, args) =>
        {
            if (_building || double.IsNaN(args.NewValue)) return;
            await changed((int)Math.Clamp(Math.Round(args.NewValue), min, max));
        };
        Row(title, "", box);
    }

    private static Button MakeButton(string text, bool enabled, Func<Task> click)
    {
        var b = new Button { Content = text, IsEnabled = enabled };
        b.Click += async (_, _) =>
        {
            b.IsEnabled = false;
            try
            {
                await click();
            }
            finally
            {
                b.IsEnabled = enabled;
            }
        };
        return b;
    }

}
