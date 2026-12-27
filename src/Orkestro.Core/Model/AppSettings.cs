using System.Text.Json.Nodes;

namespace Orkestro.Core.Model;

/// <summary>
/// The settings in the connections file, shared with Orkestro Classic (Settings in
/// src/shared/model.ts). A missing field reads as Classic's default; only fields that are
/// changed here are written, everything else stays as it is.
/// </summary>
public sealed class AppSettings(JsonObject json)
{
    public JsonObject Json { get; } = json;

    private string S(string key, string fallback) => Core.Json.Str(Json, key) ?? fallback;
    private bool B(string key, bool fallback) => Core.Json.Bool(Json, key, fallback);
    private int I(string key, int fallback) => Core.Json.Int(Json, key, fallback);

    /// <summary>"en" (default) or "ru".</summary>
    public string Language
    {
        get => S("language", "en") == "ru" ? "ru" : "en";
        set => Json["language"] = value;
    }

    /// <summary>"system", "light" or "dark".</summary>
    public string Theme
    {
        get => S("theme", "system");
        set => Json["theme"] = value;
    }

    /// <summary>"az" (folders first, then by name) or "manual".</summary>
    public string Sort
    {
        get => S("sort", "az");
        set => Json["sort"] = value;
    }

    public int SidebarWidth
    {
        get => Math.Clamp(I("sidebarWidth", 280), 220, 520);
        set => Json["sidebarWidth"] = Math.Clamp(value, 220, 520);
    }

    /// <summary>Terminal colors: "dark" (owner's choice), "light" or "app".</summary>
    public string TerminalTheme
    {
        get => S("terminalTheme", "dark");
        set => Json["terminalTheme"] = value;
    }

    /// <summary>The terminal's text size out of the box (and after Ctrl+0).</summary>
    public const int DefaultSshFontSize = 13;

    public int SshFontSize
    {
        get => Math.Clamp(I("sshFontSize", DefaultSshFontSize), 9, 28);
        set => Json["sshFontSize"] = value;
    }

    public int SshScrollback
    {
        get => Math.Clamp(I("sshScrollback", 10000), 1000, 100000);
        set => Json["sshScrollback"] = value;
    }

    public bool SshHostKeyCheck
    {
        get => B("sshHostKeyCheck", false);
        set => Json["sshHostKeyCheck"] = value;
    }

    /// <summary>Check FTPS certificates: remember one at the first connection, warn when it changes (Orkestro Classic's field; off out of the box).</summary>
    public bool FtpsCertCheck
    {
        get => B("ftpsCertCheck", false);
        set => Json["ftpsCertCheck"] = value;
    }

    /// <summary>File tabs show hidden files (names starting with a dot); on out of the box, the owner's choice in Orkestro Classic.</summary>
    public bool FilesShowHidden
    {
        get => B("filesShowHidden", true);
        set => Json["filesShowHidden"] = value;
    }

    /// <summary>Where downloads go: "downloads" (the Downloads folder), "ask" (every time) or "custom" (<see cref="FilesDownloadDir"/>).</summary>
    public string FilesDownloadMode
    {
        get => S("filesDownloadMode", "downloads") is "ask" or "custom" ? S("filesDownloadMode", "downloads") : "downloads";
        set => Json["filesDownloadMode"] = value;
    }

    public string FilesDownloadDir
    {
        get => S("filesDownloadDir", "");
        set => Json["filesDownloadDir"] = value;
    }

    /// <summary>An upload whose name is taken: "replace", "ask" (out of the box, the owner's choice in Orkestro Classic) or "skip".</summary>
    public string FilesConflict
    {
        get => S("filesConflict", "ask") is "replace" or "skip" ? S("filesConflict", "ask") : "ask";
        set => Json["filesConflict"] = value;
    }

    /// <summary>
    /// A double-click on a file: "open" (in its program; out of the box, the owner's choice of
    /// 0.25), "auto" (text edited, the rest downloaded, as in Orkestro Classic), "edit" or "download".
    /// </summary>
    public string FilesDoubleClick
    {
        get => S("filesDoubleClick", "open") is "auto" or "edit" or "download" ? S("filesDoubleClick", "open") : "open";
        set => Json["filesDoubleClick"] = value;
    }

    /// <summary>The program of "Edit" (a path to its .exe); empty: Notepad.</summary>
    public string FilesEditor
    {
        get => S("filesEditor", "");
        set => Json["filesEditor"] = value;
    }

    /// <summary>
    /// These settings come from a backup, maybe one of another computer, and take the place of
    /// <paramref name="mine"/>: the download folder and the editor chosen here stay (as Orkestro X 1.2). Where none is
    /// chosen here, those of the backup are taken when they are on this computer.
    /// </summary>
    public void KeepPlaces(AppSettings mine, Func<string, bool>? folderExists = null, Func<string, bool>? fileExists = null)
    {
        // A path of a Mac ("/Users/…") would be looked for on the current drive: only a full path of Windows counts.
        folderExists ??= p => Path.IsPathFullyQualified(p) && Directory.Exists(p);
        fileExists ??= p => Path.IsPathFullyQualified(p) && File.Exists(p);
        if (mine.FilesDownloadDir.Length > 0)
        {
            FilesDownloadDir = mine.FilesDownloadDir;
            FilesDownloadMode = mine.FilesDownloadMode;
        }
        else if (FilesDownloadDir.Length > 0 && !folderExists(FilesDownloadDir))
        {
            FilesDownloadDir = "";
            if (FilesDownloadMode == "custom") FilesDownloadMode = "downloads";
        }
        if (mine.FilesEditor.Length > 0) FilesEditor = mine.FilesEditor;
        else if (FilesEditor.Length > 0 && !fileExists(FilesEditor)) FilesEditor = "";
    }

    /// <summary>Transfers at the same time, 1–4 (4 out of the box, the owner's choice in Orkestro Classic).</summary>
    public int FilesParallel
    {
        get => Math.Clamp(I("filesParallel", 4), 1, 4);
        set => Json["filesParallel"] = value;
    }

    /// <summary>The protocol of a new FTP/SFTP connection: sftp, explicit (out of the box), implicit or none.</summary>
    public string FtpDefaultProtocol
    {
        get => S("ftpDefaultProtocol", "explicit") is "sftp" or "implicit" or "none" ? S("ftpDefaultProtocol", "explicit") : "explicit";
        set => Json["ftpDefaultProtocol"] = value;
    }

    /// <summary>"window" or a fixed size such as "1920x1080".</summary>
    public string RdpResolution
    {
        get => S("rdpResolution", "window");
        set => Json["rdpResolution"] = value;
    }

    public int RdpColorDepth
    {
        get => I("rdpColorDepth", 32);
        set => Json["rdpColorDepth"] = value;
    }

    public bool RdpClipboard
    {
        get => B("rdpClipboard", true);
        set => Json["rdpClipboard"] = value;
    }

    /// <summary>"local", "remote" or "off" (owner's choice).</summary>
    public string RdpSound
    {
        get => S("rdpSound", "off");
        set => Json["rdpSound"] = value;
    }

    public bool RdpNla
    {
        get => B("rdpNla", true);
        set => Json["rdpNla"] = value;
    }

    public bool RdpCertCheck
    {
        get => B("rdpCertCheck", false);
        set => Json["rdpCertCheck"] = value;
    }

    /// <summary>The server gets the full resolution of the screen and its scale (owner's choice: on).</summary>
    public bool RdpHighDpi
    {
        get => B("rdpHighDpi", true);
        set => Json["rdpHighDpi"] = value;
    }

    /// <summary>Picture scale, % (50–200).</summary>
    public int RdpZoom
    {
        get => Math.Clamp(I("rdpZoom", 100), 50, 200);
        set => Json["rdpZoom"] = value;
    }

    public bool BackupEnabled
    {
        get => B("backupEnabled", true);
        set => Json["backupEnabled"] = value;
    }

    /// <summary>"daily", "weekly" or "launch".</summary>
    public string BackupFrequency
    {
        get => S("backupFrequency", "daily");
        set => Json["backupFrequency"] = value;
    }

    public int BackupKeep
    {
        get => Math.Max(1, I("backupKeep", 14)); // 14 out of the box (owner, 1.6)
        set => Json["backupKeep"] = value;
    }

    public bool MasterPassword
    {
        get => B("masterPassword", false);
        set => Json["masterPassword"] = value;
    }

    /// <summary>
    /// The tabs' width: "medium", all 180 px (the default since 0.65, owner's choice; Orkestro Classic's "fixed"
    /// width), "fixed", all as wide as Windows makes them (240 px; "Like Windows"), or "dynamic", each as wide as
    /// its title. All of them shrink alike when they don't fit.
    /// </summary>
    public string TabWidthMode
    {
        get => S("tabWidthMode", "medium") switch
        {
            "fixed" => "fixed",
            "dynamic" => "dynamic",
            _ => "medium",
        };
        set => Json["tabWidthMode"] = value;
    }

    /// <summary>The width of each tab in the "medium" and "fixed" modes.</summary>
    public double TabFixedWidth => TabWidthMode == "fixed" ? 240 : 180;

    // ---- Appearance (the same fields as Orkestro Classic; defaults: this app's look out of the box) ----

    // ---- Accent, icon colours, updates (this app's own fields unless said) ----

    // The accent colour is always Windows' own (1.12-beta4: the "Accent colour" setting is gone; a file's
    // accentColor / accentCustomColor fields stay as they are).

    /// <summary>Icon colour of the list in one colour (Orkestro Classic's field): a palette index, -1 the accent, -2 the custom colour, -3 the standard grey. Blue (0) out of the box (owner, 1.2).</summary>
    public int IconColor
    {
        get => I("iconColor", 0);
        set => Json["iconColor"] = value;
    }

    public string IconCustomColor
    {
        get => S("iconCustomColor", "");
        set => Json["iconCustomColor"] = value;
    }

    /// <summary>A kind's own colour (index -2 in typeColors; Orkestro Classic's field).</summary>
    public string TypeCustomColor(string kind) => Json["typeCustomColors"] is JsonObject o ? (string?)o[kind] ?? "" : "";

    public void SetTypeCustomColor(string kind, string hex)
    {
        if (Json["typeCustomColors"] is not JsonObject o)
        {
            o = new JsonObject();
            Json["typeCustomColors"] = o;
        }
        o[kind] = hex;
    }

    /// <summary>Look for a newer version at start.</summary>
    /// <summary>
    /// Settings → Updates → Get beta versions (0.58, as Orkestro X); null: never touched — then on when this build is a
    /// beta itself (whoever installed a beta keeps getting them; owner's choice), off on a release for everyone.
    /// This app's own field.
    /// </summary>
    public bool? GetBetas
    {
        get => Json["getBetas"] is JsonValue v && v.TryGetValue<bool>(out var b) ? b : null;
        set => Json["getBetas"] = value;
    }

    public bool CheckUpdates
    {
        get => B("checkUpdates", true);
        set => Json["checkUpdates"] = value;
    }

    // ---- VPN (the fields of Orkestro Classic) ----

    /// <summary>Disconnect a VPN when its last session closes (one Orkestro connected, or one a session went through).</summary>
    public bool VpnDisconnectAfterLast
    {
        get => B("vpnDisconnectAfterLast", true);
        set => Json["vpnDisconnectAfterLast"] = value;
    }

    public bool VpnDisconnectOnQuit
    {
        get => B("vpnDisconnectOnQuit", true);
        set => Json["vpnDisconnectOnQuit"] = value;
    }

    public bool VpnShowInTabBar
    {
        get => B("vpnShowInTabBar", true);
        set => Json["vpnShowInTabBar"] = value;
    }

    /// <summary>Before a company's VPN connects, disconnect another company's VPN.</summary>
    public bool VpnSwitchOthers
    {
        // Off out of the box (owner, 0.34): Windows keeps several VPNs up at once.
        get => B("vpnSwitchOthers", false);
        set => Json["vpnSwitchOthers"] = value;
    }

    public bool VpnAskSwitch
    {
        get => B("vpnAskSwitch", false);
        set => Json["vpnAskSwitch"] = value;
    }

    /// <summary>What a Remote Desktop server draws (the fields of Orkestro Classic, "rdpPerf"): font smoothing, desktop composition, visual styles, desktop background, menu animations, window contents while dragging.</summary>
    public static readonly string[] RdpPerfKeys = ["font", "comp", "themes", "wallpaper", "menuanim", "fulldrag"];

    /// <summary>Out of the box: font smoothing and the desktop background on (owner, 0.35), the rest off.</summary>
    public static bool RdpPerfDefault(string key) => key is "font" or "wallpaper";

    public bool RdpPerf(string key) =>
        Json["rdpPerf"] is JsonObject o && o[key] is JsonValue v && v.TryGetValue<bool>(out var b) ? b : RdpPerfDefault(key);

    public void SetRdpPerf(string key, bool on)
    {
        if (Json["rdpPerf"] is not JsonObject o)
        {
            o = new JsonObject();
            Json["rdpPerf"] = o;
        }
        o[key] = on;
    }

    /// <summary>Servers and folders cannot be dragged in the list (this app's own field; off: they can).</summary>
    public bool LockTreeDrag
    {
        get => B("lockTreeDrag", false);
        set => Json["lockTreeDrag"] = value;
    }

    /// <summary>
    /// A double click on a row's icon opens its properties (the selected row's: one click). Off: the icon is as the name,
    /// a double click connects or opens the folder (1.19; the name of the field is Orkestro X's).
    /// </summary>
    public bool IconOpensProperties
    {
        get => B("iconOpensProperties", true);
        set => Json["iconOpensProperties"] = value;
    }

    /// <summary>
    /// Settings → Appearance → Interface (owner, 1.12): "classic", "Optimal" (out of the box: owner, 1.12-beta2), the
    /// sizes of Orkestro Classic's connection and settings windows; or "standard", "Like Windows" (this app's own field).
    /// The menus are always Orkestro Classic's (1.12-beta2: the "Classic menus" setting is gone; its field is kept).
    /// </summary>
    public string WindowSizes
    {
        get => S("windowSizes", "classic") == "standard" ? "standard" : "classic";
        set => Json["windowSizes"] = value == "classic" ? "classic" : "standard";
    }

    public bool ClassicSizes => WindowSizes == "classic";

    /// <summary>
    /// Settings → Appearance → VPN panel → Panel colour: standard (Windows' own, out of the box: owner, 0.53), tabBar (a
    /// light shade of the tab bar's colour, as it was from 0.34 to 0.52), a colour of the sidebar's list (white, gray,
    /// blue, purple, pink, red, orange, yellow, green) or custom. This app's own field.
    /// </summary>
    public string VpnPanelColor
    {
        get => S("vpnPanelColor", "standard");
        set => Json["vpnPanelColor"] = value;
    }

    /// <summary>#rrggbb for VpnPanelColor "custom".</summary>
    public string VpnPanelCustomColor
    {
        get => S("vpnPanelCustomColor", "");
        set => Json["vpnPanelCustomColor"] = value;
    }

    /// <summary>
    /// Settings → Appearance → VPN panel: list (the rows as they were before 0.50, out of the box) or cards (as the
    /// settings, 0.50–0.51). This app's own field.
    /// </summary>
    public string VpnPanelLook
    {
        get => S("vpnPanelLook", "list");
        set => Json["vpnPanelLook"] = value;
    }

    /// <summary>standard (as in Windows), white, gray, blue, purple, pink, red, orange, yellow, green or custom.</summary>
    public string SidebarColor
    {
        get => S("sidebarColor", "standard");
        set => Json["sidebarColor"] = value;
    }

    /// <summary>#rrggbb for SidebarColor "custom".</summary>
    public string SidebarCustomColor
    {
        get => S("sidebarCustomColor", "");
        set => Json["sidebarCustomColor"] = value;
    }

    /// <summary>standard, white, blue, purple, pink, red, orange, yellow, green or custom.</summary>
    public string TabBarColor
    {
        get => S("tabBarColor", "standard");
        set => Json["tabBarColor"] = value;
    }

    public string TabBarCustomColor
    {
        get => S("tabBarCustomColor", "");
        set => Json["tabBarCustomColor"] = value;
    }

    /// <summary>Text size of the connection list, px.</summary>
    public int ListFontSize
    {
        get => Math.Clamp(I("listFontSize", 13), 10, 18);
        set => Json["listFontSize"] = value;
    }

    /// <summary>regular, medium or semibold.</summary>
    public string ListFontWeight
    {
        get => S("listFontWeight", "regular");
        set => Json["listFontWeight"] = value;
    }

    /// <summary>Row height of the connection list, px: 22 (out of the box, as in Orkestro Classic), 24 or 28.</summary>
    public int ListRowHeight
    {
        get => Math.Clamp(I("listRowHeight", 22), 22, 28);
        set => Json["listRowHeight"] = value;
    }

    public int ListIconSize
    {
        get => Math.Clamp(I("listIconSize", 16), 12, 24);
        set => Json["listIconSize"] = value;
    }

    /// <summary>single (one colour) or type (a colour per kind).</summary>
    public string IconColorMode
    {
        get => S("iconColorMode", "single");
        set => Json["iconColorMode"] = value;
    }

    /// <summary>Palette index of a kind's icons (-1 = Windows' accent colour).</summary>
    public int TypeColor(string kind)
    {
        var fallback = kind switch { "rdp" => 4, "ssh" => 6, "ftp" => 1, _ => 0 };
        return Json["typeColors"] is JsonObject o ? Core.Json.Int(o, kind, fallback) : fallback;
    }

    public void SetTypeColor(string kind, int index)
    {
        if (Json["typeColors"] is not JsonObject o)
        {
            o = new JsonObject { ["folder"] = 0, ["rdp"] = 4, ["ssh"] = 6, ["ftp"] = 1 };
            Json["typeColors"] = o;
        }
        o[kind] = index;
    }

    /// <summary>always, same (only where titles repeat) or never.</summary>
    public string TabCompanyMode
    {
        get => S("tabCompanyMode", "same");
        set => Json["tabCompanyMode"] = value;
    }

    /// <summary>short, medium, long or full.</summary>
    public string TabCompanyWidth
    {
        get => S("tabCompanyWidth", "medium");
        set => Json["tabCompanyWidth"] = value;
    }

    public bool TabCompanyPlain
    {
        get => B("tabCompanyPlain", true);
        set => Json["tabCompanyPlain"] = value;
    }

    /// <summary>Buttons of this app's toolbar (its own field: Orkestro Classic's toolbar has other buttons).</summary>
    public static readonly string[] AllToolbarButtons =
        ["add", "new-folder", "search", "new-rdp", "new-ssh", "properties", "copy-user", "copy-pass", "delete", "collapse", "sort", "settings"];

    /// <summary>The toolbar out of the box (owner's choice, as in Orkestro Classic): settings, collapse all folders, edit, copy username, copy password.</summary>
    public static readonly string[] DefaultToolbarButtons = ["settings", "collapse", "properties", "copy-user", "copy-pass"];

    /// <summary>
    /// Raised when the buttons out of the box change: a list saved under an older one gives way to
    /// the new default once (as Orkestro Classic's toolbarVersion); the user's own choice after that stays.
    /// </summary>
    public const int ToolbarVersion = 2;

    public List<string> ToolbarButtons
    {
        get => I("toolbarWindowsVersion", 1) >= ToolbarVersion && Json["toolbarWindows"] is JsonArray a
            ? a.Select(x => (string?)x ?? "").Where(x => AllToolbarButtons.Contains(x)).Distinct().ToList()
            : DefaultToolbarButtons.ToList();
        set
        {
            Json["toolbarWindows"] = new JsonArray(value.Select(v => (JsonNode?)v).ToArray());
            Json["toolbarWindowsVersion"] = ToolbarVersion;
        }
    }
}
