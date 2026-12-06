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

    public int SshFontSize
    {
        get => Math.Clamp(I("sshFontSize", 13), 9, 28);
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
        get => Math.Max(1, I("backupKeep", 7));
        set => Json["backupKeep"] = value;
    }

    public bool MasterPassword
    {
        get => B("masterPassword", false);
        set => Json["masterPassword"] = value;
    }

    /// <summary>Tabs as wide as their titles ("dynamic", owner's choice) or all of one width.</summary>
    public string TabWidthMode
    {
        get => S("tabWidthMode", "dynamic");
        set => Json["tabWidthMode"] = value;
    }
}
