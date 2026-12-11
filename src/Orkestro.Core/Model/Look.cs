namespace Orkestro.Core.Model;

/// <summary>Colours of the appearance settings (Orkestro Classic's src/shared/theme.ts and icons).</summary>
public static class Look
{
    /// <summary>"standard": as in Windows (a light layer over the window's material, or white without it).</summary>
    public static readonly string[] SidebarColors = ["standard", "white", "gray", "blue", "purple", "pink", "red", "orange", "yellow", "green"];

    /// <summary>"standard": as in Windows (Mica); "gray": the grey of Orkestro Classic.</summary>
    public static readonly string[] TabBarColors = ["standard", "gray", "white", "blue", "purple", "pink", "red", "orange", "yellow", "green"];

    /// <summary>The VPN panel's colours: a shade of the tab bar (out of the box), Windows' own, then the sidebar's.</summary>
    public static readonly string[] VpnPanelColors = ["tabBar", "standard", "white", "gray", "blue", "purple", "pink", "red", "orange", "yellow", "green"];

    private static readonly Dictionary<string, string> Sidebar = new()
    {
        ["white"] = "#ffffff",
        ["gray"] = "#ecedee",
        ["blue"] = "#eef2f9",
        ["purple"] = "#f1effa",
        ["pink"] = "#faeff4",
        ["red"] = "#fbefee",
        ["orange"] = "#fbf2e9",
        ["yellow"] = "#faf5e2",
        ["green"] = "#edf5ee",
    };

    public const string StandardTabBar = "#e1e2e6";

    private static readonly Dictionary<string, string> TabBar = new()
    {
        // The colours of Orkestro Classic with 30 % less saturation (same hue and lightness): quieter.
        ["gray"] = StandardTabBar,
        ["white"] = "#ffffff",
        ["blue"] = "#43649f",
        ["purple"] = "#665ba7",
        ["pink"] = "#9e4c77",
        ["red"] = "#a54c4d",
        ["orange"] = "#a76633",
        ["yellow"] = "#9f8328",
        ["green"] = "#3a7151",
    };

    /// <summary>Icon colours: Blue, Purple, Pink, Red, Orange, Yellow, Green, Graphite (index 0–7).</summary>
    public static readonly string[] Palette = ["#007aff", "#a550a7", "#f74f9e", "#ff5257", "#f7821b", "#ffc600", "#62ba46", "#8c8c8c"];

    /// <summary>Accent colours to choose (names of the palette, in its order).</summary>
    public static readonly string[] AccentColors = ["system", "blue", "purple", "pink", "red", "orange", "yellow", "green", "graphite"];

    /// <summary>The chosen accent colour, or null for Windows' own.</summary>
    public static string? AccentHex(string choice, string custom)
    {
        if (choice == "custom") return IsHex(custom) ? custom.ToLowerInvariant() : null;
        var i = Array.IndexOf(AccentColors, choice);
        return i >= 1 ? Palette[i - 1] : null;
    }

    /// <summary>Lighter (+) or darker (−) shades of a colour, for Windows' accent shades (Light1–3, Dark1–3).</summary>
    public static string Shade(string hex, double amount)
    {
        var (r, g, b) = Rgb(hex);
        byte M(byte v) => (byte)Math.Round(amount >= 0 ? v + (255 - v) * amount : v * (1 + amount));
        return $"#{M(r):x2}{M(g):x2}{M(b):x2}";
    }

    public static bool IsHex(string s) => s.Length == 7 && s[0] == '#' && s.Skip(1).All(Uri.IsHexDigit);

    /// <summary>A sample colour for a choice of the list (for the settings' colour squares).</summary>
    public static string SidebarSample(string choice) => choice == "standard" ? "#f4f6f9" : Sidebar.GetValueOrDefault(choice, "#ffffff");

    public static string TabBarSample(string choice) => choice == "standard" ? StandardTabBar : TabBar.GetValueOrDefault(choice, StandardTabBar);

    /// <summary>The sidebar's colour, or null for the theme's own (the dark theme keeps it dark).</summary>
    public static string? SidebarColor(string choice, string custom, bool dark)
    {
        if (dark) return null;
        if (choice == "custom") return IsHex(custom) ? custom.ToLowerInvariant() : null;
        return Sidebar.GetValueOrDefault(choice);
    }

    /// <summary>The tab bar's colour (null: the standard one) and whether text on it is white.</summary>
    public static (string? Color, bool LightText) TabBarColor(string choice, string custom, bool dark)
    {
        string? c = choice switch
        {
            "standard" => null,
            "custom" => IsHex(custom) ? custom.ToLowerInvariant() : null,
            _ => TabBar.GetValueOrDefault(choice),
        };
        if (c is not null && dark) c = WantsLightText(c) ? MixBlack(c, 0.3) : null;
        return (c, c is not null && WantsLightText(c));
    }

    public static (byte R, byte G, byte B) Rgb(string hex)
    {
        var n = Convert.ToInt32(hex[1..], 16);
        return ((byte)(n >> 16), (byte)(n >> 8), (byte)n);
    }

    private static double Luminance(string hex)
    {
        var (r, g, b) = Rgb(hex);
        static double Lin(byte v)
        {
            var x = v / 255.0;
            return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Lin(r) + 0.7152 * Lin(g) + 0.0722 * Lin(b);
    }

    /// <summary>White text reads better than black on this colour.</summary>
    public static bool WantsLightText(string hex) => Luminance(hex) < 0.179;

    /// <summary>
    /// The VPN panel's colour (owner's choice, 0.34): a light shade of the tab bar's — the sidebar
    /// colour of the same name, a custom colour mixed with white —, in the dark theme a dark shade
    /// of it. Null: Windows' own (the standard tab bar; white and grey ones in the dark theme).
    /// </summary>
    public static string? PanelColor(string choice, string custom, bool dark)
    {
        string? bar = choice switch
        {
            "standard" => null,
            "custom" => IsHex(custom) ? custom.ToLowerInvariant() : null,
            _ => TabBar.GetValueOrDefault(choice),
        };
        if (bar is null) return null;
        if (dark) return choice is "white" or "gray" ? null : Mix(bar, "#202020", 0.75);
        if (choice != "custom" && Sidebar.TryGetValue(choice, out var pale)) return pale;
        return Shade(bar, 0.88);
    }

    /// <summary>
    /// The VPN panel's colour, or null for Windows' own. tabBar: <see cref="PanelColor"/> of the tab bar's choice; a
    /// colour of the sidebar's list: that light colour; custom: as it is. The dark theme: a dark shade of the tab bar's
    /// colour of the same name (white and grey: Windows' own); a custom colour only if it is dark itself.
    /// </summary>
    public static string? VpnPanelColor(string choice, string custom, string tabBarChoice, string tabBarCustom, bool dark)
    {
        switch (choice)
        {
            case "tabBar":
                return PanelColor(tabBarChoice, tabBarCustom, dark);
            case "custom":
                if (!IsHex(custom)) return null;
                var c = custom.ToLowerInvariant();
                return !dark ? c : WantsLightText(c) ? c : null;
        }
        if (!Sidebar.TryGetValue(choice, out var pale)) return null; // standard
        if (!dark) return pale;
        return choice is "white" or "gray" ? null : Mix(TabBar[choice], "#202020", 0.75);
    }

    /// <summary>A sample colour for the VPN panel's choices (tabBar: the shade of the tab bar as it is set).</summary>
    public static string VpnPanelSample(string choice, string tabBarChoice, string tabBarCustom) => choice switch
    {
        "tabBar" => PanelColor(tabBarChoice, tabBarCustom, false) ?? "#f9f9f9",
        "standard" => "#f9f9f9",
        _ => Sidebar.GetValueOrDefault(choice, "#ffffff"),
    };

    /// <summary><paramref name="amount"/> of <paramref name="other"/> into <paramref name="hex"/>.</summary>
    public static string Mix(string hex, string other, double amount)
    {
        var (r, g, b) = Rgb(hex);
        var (r2, g2, b2) = Rgb(other);
        byte M(byte v, byte w) => (byte)Math.Round(v * (1 - amount) + w * amount);
        return $"#{M(r, r2):x2}{M(g, g2):x2}{M(b, b2):x2}";
    }

    public static string MixBlack(string hex, double amount)
    {
        var (r, g, b) = Rgb(hex);
        byte M(byte v) => (byte)Math.Round(v * (1 - amount));
        return $"#{M(r):x2}{M(g):x2}{M(b):x2}";
    }

    /// <summary>"Company (AB-3)" → "Company": a name ending in ")" loses everything from the first "(".</summary>
    public static string PlainName(string name)
    {
        if (!name.TrimEnd().EndsWith(')')) return name;
        var i = name.IndexOf('(');
        var head = i < 0 ? "" : name[..i].Trim();
        return head.Length > 0 ? head : name;
    }

    /// <summary>Widest a company may be on a tab, px; null = as wide as the tab allows.</summary>
    public static double? CompanyWidth(string width) => width switch
    {
        "short" => 60,
        "long" => 140,
        "full" => null,
        _ => 90,
    };
}
