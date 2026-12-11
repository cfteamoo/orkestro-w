using System.Text.Json.Nodes;
using Orkestro.Core.Rdm;
using Orkestro.Core.Updates;
using Xunit;

namespace Orkestro.Core.Tests;

public class RdmAndReleaseTests
{
    // From an export made in Remote Desktop Manager with made-up data (as in Orkestro Classic's tests).
    [Fact]
    public void Decodes_passwords_of_a_real_export()
    {
        Assert.Equal("Test-RDP-123", RdmPassword.Decode("v7WH/SIX/6S8qiqbulx/JQ==", "rdp"));
        Assert.Equal("Test-SSH-456", RdmPassword.Decode("HoX6S6i1SgRpriAjgjr7bQ==", "ssh"));
        Assert.Equal("v7WH/SIX/6S8qiqbulx/JQ==", RdmPassword.Encode("Test-RDP-123", "rdp"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("a")]
    [InlineData("12345678")]
    [InlineData("Пароль №1 🔑")]
    public void Round_trips(string password)
    {
        Assert.Equal(password, RdmPassword.Decode(RdmPassword.Encode(password, "rdp"), "rdp"));
        Assert.Equal(password, RdmPassword.Decode(RdmPassword.Encode(password, "ssh"), "ssh"));
    }

    [Fact]
    public void Rejects_what_it_cannot_decode()
    {
        Assert.Null(RdmPassword.Decode("not base64 at all!!", "rdp"));
        Assert.Null(RdmPassword.Decode("AAAA", "rdp"));
        Assert.Null(RdmPassword.Decode("v7WH/SIX/6S8qiqbulx/JQ==", "ssh"));
    }

    [Fact]
    public void Compares_versions()
    {
        Assert.True(Releases.Compare("1.10", "1.9") > 0);
        Assert.True(Releases.Compare("v0.6", "0.5") > 0);
        Assert.Equal(0, Releases.Compare("0.6", "v0.6"));
    }

    [Fact]
    public void Picks_the_newest_release_with_its_installer()
    {
        var list = JsonNode.Parse("""
        [
          { "tag_name": "v0.5", "html_url": "https://example.com/v0.5", "assets": [] },
          { "tag_name": "v0.10", "html_url": "https://example.com/v0.10",
            "assets": [ { "name": "Orkestro-0.10-Setup.exe", "browser_download_url": "https://example.com/setup.exe" } ] },
          { "tag_name": "v0.11", "draft": true, "html_url": "https://example.com/v0.11" },
          { "tag_name": "win-v0.14", "html_url": "https://example.com/classic" }
        ]
        """)!.AsArray();
        var r = Releases.Newest(list)!;
        Assert.Equal("0.10", r.Version);
        Assert.Equal("https://example.com/setup.exe", r.Download);
    }
}

public class RdmFileTests
{
    // Made up, in the shape of a Remote Desktop Manager 2026 export.
    private const string Sample = """
    <?xml version="1.0" encoding="utf-8"?>
    <RDMExport>
      <Connections>
        <Connection>
          <ConnectionType>Group</ConnectionType>
          <Group>Клиенты\Ромашка</Group>
          <Name>Ромашка</Name>
        </Connection>
        <Connection>
          <ConnectionType>RDPConfigured</ConnectionType>
          <Group>Клиенты\Ромашка</Group>
          <Name>Бухгалтерия 1С</Name>
          <Url>10.0.0.11:3390</Url>
          <MetaInformation><PasswordHistory><PasswordHistory><SafePassword>AAAA</SafePassword></PasswordHistory></PasswordHistory></MetaInformation>
          <RDP><Domain>EXAMPLE</Domain><SafePassword>v7WH/SIX/6S8qiqbulx/JQ==</SafePassword><UserName>buh</UserName></RDP>
        </Connection>
        <Connection>
          <ConnectionType>SSHShell</ConnectionType>
          <Group>Клиенты\Ромашка</Group>
          <Name>Шлюз</Name>
          <Terminal><Host>gateway.example.com</Host><SafePassword>HoX6S6i1SgRpriAjgjr7bQ==</SafePassword><Username>root</Username></Terminal>
        </Connection>
        <Connection>
          <ConnectionType>WebBrowser</ConnectionType>
          <Name>Портал</Name>
        </Connection>
      </Connections>
    </RDMExport>
    """;

    [Fact]
    public void Reads_folders_connections_and_passwords()
    {
        var r = RdmFile.Parse(Sample.Trim());
        Assert.Equal(3, r.Entries.Count);
        var folder = r.Entries[0];
        Assert.Equal("folder", folder.Kind);
        Assert.Equal(new[] { "Клиенты" }, folder.Path);
        var rdp = r.Entries[1];
        Assert.Equal(("10.0.0.11", 3390), (rdp.Host, rdp.Port));
        Assert.Equal(("buh", "EXAMPLE", "Test-RDP-123"), (rdp.Username, rdp.Domain, rdp.Password));
        Assert.Equal(new[] { "Клиенты", "Ромашка" }, rdp.Path);
        var ssh = r.Entries[2];
        Assert.Equal(("gateway.example.com", 22, "Test-SSH-456"), (ssh.Host, ssh.Port, ssh.Password));
        Assert.Equal(new[] { ("Портал", "WebBrowser") }, r.Skipped);
        Assert.Equal(0, r.PasswordsFailed);
    }

    [Fact]
    public void Writes_a_file_it_reads_back()
    {
        var back = RdmFile.Parse(RdmFile.Export(RdmFile.Parse(Sample.Trim()).Entries));
        Assert.Equal(3, back.Entries.Count);
        Assert.Equal("Test-RDP-123", back.Entries[1].Password);
        Assert.Equal(3390, back.Entries[1].Port);
        Assert.Equal("Test-SSH-456", back.Entries[2].Password);
        Assert.Equal(new[] { "Клиенты", "Ромашка" }, back.Entries[2].Path);
    }

    [Fact]
    public void Knows_a_file_with_its_own_password()
    {
        Assert.True(RdmFile.IsProtected(Convert.ToBase64String(new byte[] { 0x0d, 0x0c, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 })));
        Assert.False(RdmFile.IsProtected("<?xml version=\"1.0\"?><RDMExport/>"));
    }
}

public class LookTests
{
    [Fact]
    public void Colours_follow_orkestro_classic()
    {
        Assert.Equal("#ffffff", Orkestro.Core.Model.Look.SidebarColor("white", "", dark: false));
        Assert.Null(Orkestro.Core.Model.Look.SidebarColor("white", "", dark: true));
        Assert.Equal("#123456", Orkestro.Core.Model.Look.SidebarColor("custom", "#123456", dark: false));
        Assert.Equal(((string?)null, false), Orkestro.Core.Model.Look.TabBarColor("standard", "", dark: false));
        var (blue, light) = Orkestro.Core.Model.Look.TabBarColor("blue", "", dark: false);
        Assert.Equal("#43649f", blue);
        Assert.True(light);
        // Grey: the tab bar of Orkestro Classic, with dark text.
        Assert.Equal(("#e1e2e6", false), Orkestro.Core.Model.Look.TabBarColor("gray", "", dark: false));
        Assert.Equal(new[] { "standard", "gray", "white" }, Orkestro.Core.Model.Look.TabBarColors.Take(3));
        Assert.Null(Orkestro.Core.Model.Look.TabBarColor("white", "", dark: true).Color);
    }

    /// <summary>Out of the box both follow Windows: no colour of their own (the window's material shows).</summary>
    [Fact]
    public void Sidebar_and_tab_bar_are_as_in_windows_by_default()
    {
        var settings = new Orkestro.Core.Model.AppSettings(new System.Text.Json.Nodes.JsonObject());
        Assert.Equal("standard", settings.SidebarColor);
        Assert.Equal("standard", settings.TabBarColor);
        Assert.Null(Orkestro.Core.Model.Look.SidebarColor("standard", "", dark: false));
        Assert.Equal("standard", Orkestro.Core.Model.Look.SidebarColors[0]);
    }

    [Theory]
    [InlineData("Ромашка (АБ-3)", "Ромашка")]
    [InlineData("Ромашка", "Ромашка")]
    [InlineData("(только скобки)", "(только скобки)")]
    public void Plain_company_names(string name, string plain) => Assert.Equal(plain, Orkestro.Core.Model.Look.PlainName(name));
}

public class LockTreeDragTests
{
    [Fact]
    public void Dragging_is_allowed_out_of_the_box()
    {
        var s = new Orkestro.Core.Model.AppSettings(new System.Text.Json.Nodes.JsonObject());
        Assert.False(s.LockTreeDrag);
        s.LockTreeDrag = true;
        Assert.True(s.LockTreeDrag);
    }
}

public class ToolbarDefaultsTests
{
    [Fact]
    public void Out_of_the_box_as_in_orkestro_classic()
    {
        var s = new Orkestro.Core.Model.AppSettings(new System.Text.Json.Nodes.JsonObject());
        Assert.Equal(new[] { "settings", "collapse", "properties", "copy-user", "copy-pass" }, s.ToolbarButtons);
    }

    [Fact]
    public void A_list_saved_before_gives_way_once_then_the_users_choice_stays()
    {
        var json = new System.Text.Json.Nodes.JsonObject { ["toolbarWindows"] = new System.Text.Json.Nodes.JsonArray("add", "search") };
        var s = new Orkestro.Core.Model.AppSettings(json);
        Assert.Equal(Orkestro.Core.Model.AppSettings.DefaultToolbarButtons, s.ToolbarButtons);
        s.ToolbarButtons = ["search", "settings"];
        Assert.Equal(new[] { "search", "settings" }, new Orkestro.Core.Model.AppSettings(json).ToolbarButtons);
    }
}

public class ListLookDefaultsTests
{
    [Fact]
    public void List_looks_like_orkestro_classic_out_of_the_box()
    {
        var s = new Orkestro.Core.Model.AppSettings(new System.Text.Json.Nodes.JsonObject());
        Assert.Equal(13, s.ListFontSize);
        Assert.Equal(22, s.ListRowHeight);
        Assert.True(s.ClassicMenu);
    }

    /// <summary>32 and 36 are no longer offered: a list set to one of them takes the tallest left, 28.</summary>
    [Theory]
    [InlineData(32, 28)]
    [InlineData(36, 28)]
    [InlineData(24, 24)]
    public void Rows_taller_than_28_become_28(int stored, int shown)
    {
        var s = new Orkestro.Core.Model.AppSettings(new System.Text.Json.Nodes.JsonObject { ["listRowHeight"] = stored });
        Assert.Equal(shown, s.ListRowHeight);
    }
}

public class RdpPerfTests
{
    [Fact]
    public void Font_smoothing_and_the_desktop_background_on_the_rest_off_out_of_the_box()
    {
        var s = new Orkestro.Core.Model.AppSettings(new System.Text.Json.Nodes.JsonObject());
        Assert.True(s.RdpPerf("font"));
        Assert.True(s.RdpPerf("wallpaper"));
        Assert.False(s.RdpPerf("themes"));
        s.SetRdpPerf("wallpaper", false);
        Assert.False(s.RdpPerf("wallpaper"));
    }
}

public class VpnPlanTests
{
    [Fact]
    public void A_connection_follows_its_folders_vpn_or_its_own_choice()
    {
        var file = Orkestro.Core.Vault.VaultFile.CreateNew(Orkestro.Core.Vault.VaultCrypto.NewKey());
        var company = Orkestro.Core.Model.Node.NewFolder("Ромашка", null, 0);
        company.Set("vpn", "Ромашка VPN");
        var inner = Orkestro.Core.Model.Node.NewFolder("Склад", company.Id, 0);
        var server = Orkestro.Core.Model.Node.NewConnection(Orkestro.Core.Model.NodeKind.Rdp, "Сервер 1", inner.Id, 0);
        var top = Orkestro.Core.Model.Node.NewConnection(Orkestro.Core.Model.NodeKind.Ssh, "Без папки", null, 1);
        foreach (var n in new[] { company, inner, server, top }) file.AddNode(n);

        Assert.Equal("Ромашка VPN", Orkestro.Core.Vpn.VpnPlan.Resolve(file, server));
        Assert.Null(Orkestro.Core.Vpn.VpnPlan.Resolve(file, top));
        server.Set("vpnMode", "none");
        Assert.Null(Orkestro.Core.Vpn.VpnPlan.Resolve(file, server));
        server.Set("vpnMode", "custom");
        server.Set("vpn", "Другой VPN");
        Assert.Equal("Другой VPN", Orkestro.Core.Vpn.VpnPlan.Resolve(file, server));
        Assert.Equal(new[] { "Другой VPN", "Ромашка VPN" }, Orkestro.Core.Vpn.VpnPlan.CompanyVpns(file.Nodes).OrderBy(x => x));
    }

    [Fact]
    public void The_vpn_panel_takes_a_shade_of_the_tab_bar()
    {
        Assert.Null(Orkestro.Core.Model.Look.PanelColor("standard", "", false));
        Assert.Equal("#eef2f9", Orkestro.Core.Model.Look.PanelColor("blue", "", false));
        Assert.Equal("#ffffff", Orkestro.Core.Model.Look.PanelColor("white", "", false));
        // A custom colour: mixed with white, light enough for black text.
        var custom = Orkestro.Core.Model.Look.PanelColor("custom", "#336699", false)!;
        Assert.False(Orkestro.Core.Model.Look.WantsLightText(custom));
        // The dark theme: a dark shade, for white text; the white and grey bars keep Windows' own.
        var dark = Orkestro.Core.Model.Look.PanelColor("blue", "", true)!;
        Assert.True(Orkestro.Core.Model.Look.WantsLightText(dark));
        Assert.Null(Orkestro.Core.Model.Look.PanelColor("gray", "", true));
        Assert.Null(Orkestro.Core.Model.Look.PanelColor("custom", "nonsense", false));
    }

    [Fact]
    public void The_vpn_panel_has_a_colour_of_its_own()
    {
        var settings = new Orkestro.Core.Model.AppSettings(new System.Text.Json.Nodes.JsonObject());
        Assert.Equal("tabBar", settings.VpnPanelColor);
        Assert.Equal("list", settings.VpnPanelLook);
        // Out of the box: the shade of the tab bar, as before the setting.
        Assert.Equal(Orkestro.Core.Model.Look.PanelColor("blue", "", false), Orkestro.Core.Model.Look.VpnPanelColor("tabBar", "", "blue", "", false));
        Assert.Null(Orkestro.Core.Model.Look.VpnPanelColor("tabBar", "", "standard", "", false));
        // Windows' own, whatever the tab bar.
        Assert.Null(Orkestro.Core.Model.Look.VpnPanelColor("standard", "", "blue", "", false));
        // The sidebar's light colours.
        Assert.Equal("#edf5ee", Orkestro.Core.Model.Look.VpnPanelColor("green", "", "blue", "", false));
        Assert.Equal("#ffffff", Orkestro.Core.Model.Look.VpnPanelColor("white", "", "standard", "", false));
        Assert.Equal("#abcdef", Orkestro.Core.Model.Look.VpnPanelColor("custom", "#ABCDEF", "standard", "", false));
        Assert.Null(Orkestro.Core.Model.Look.VpnPanelColor("custom", "nonsense", "standard", "", false));
        // The dark theme: dark, for white text; white, grey and a light custom colour: Windows' own.
        Assert.True(Orkestro.Core.Model.Look.WantsLightText(Orkestro.Core.Model.Look.VpnPanelColor("green", "", "standard", "", true)!));
        Assert.Null(Orkestro.Core.Model.Look.VpnPanelColor("gray", "", "standard", "", true));
        Assert.Null(Orkestro.Core.Model.Look.VpnPanelColor("custom", "#abcdef", "standard", "", true));
    }

    [Fact]
    public void Switching_off_other_companies_vpns_is_off_out_of_the_box()
    {
        Assert.False(new Orkestro.Core.Model.AppSettings(new System.Text.Json.Nodes.JsonObject()).VpnSwitchOthers);
    }

    [Fact]
    public void A_folder_inside_another_can_say_no_vpn()
    {
        var file = Orkestro.Core.Vault.VaultFile.CreateNew(Orkestro.Core.Vault.VaultCrypto.NewKey());
        var company = Orkestro.Core.Model.Node.NewFolder("Ромашка", null, 0);
        company.Set("vpn", "Ромашка VPN");
        var local = Orkestro.Core.Model.Node.NewFolder("Склад", company.Id, 0);
        local.Set("vpnMode", "none");
        var deeper = Orkestro.Core.Model.Node.NewFolder("Касса", local.Id, 0);
        var other = Orkestro.Core.Model.Node.NewFolder("Филиал", local.Id, 1);
        other.Set("vpn", "Филиал VPN");
        var inLocal = Orkestro.Core.Model.Node.NewConnection(Orkestro.Core.Model.NodeKind.Rdp, "Сервер 1", local.Id, 0);
        var inDeeper = Orkestro.Core.Model.Node.NewConnection(Orkestro.Core.Model.NodeKind.Ssh, "Сервер 2", deeper.Id, 0);
        var inOther = Orkestro.Core.Model.Node.NewConnection(Orkestro.Core.Model.NodeKind.Rdp, "Сервер 3", other.Id, 0);
        var own = Orkestro.Core.Model.Node.NewConnection(Orkestro.Core.Model.NodeKind.Rdp, "Сервер 4", local.Id, 1);
        own.Set("vpnMode", "custom");
        own.Set("vpn", "Свой VPN");
        foreach (var n in new[] { company, local, deeper, other, inLocal, inDeeper, inOther, own }) file.AddNode(n);

        Assert.Null(Orkestro.Core.Vpn.VpnPlan.Resolve(file, inLocal));
        Assert.Null(Orkestro.Core.Vpn.VpnPlan.Resolve(file, inDeeper));
        Assert.Equal("Филиал VPN", Orkestro.Core.Vpn.VpnPlan.Resolve(file, inOther));
        Assert.Equal("Свой VPN", Orkestro.Core.Vpn.VpnPlan.Resolve(file, own));
        Assert.Equal("Ромашка VPN", Orkestro.Core.Vpn.VpnPlan.FolderVpn(file, company.Id));
        Assert.Null(Orkestro.Core.Vpn.VpnPlan.FolderVpn(file, deeper.Id));

        // Kept when the file is written and read again.
        var back = Orkestro.Core.Vault.VaultFile.Parse(file.Serialize());
        Assert.Equal("none", back.Find(local.Id)!.Get("vpnMode"));
        Assert.Null(Orkestro.Core.Vpn.VpnPlan.Resolve(back, back.Find(inDeeper.Id)!));
    }
}

public class AccentTests
{
    [Fact]
    public void Accent_choices_and_shades()
    {
        Assert.Null(Orkestro.Core.Model.Look.AccentHex("system", ""));
        Assert.Equal("#007aff", Orkestro.Core.Model.Look.AccentHex("blue", ""));
        Assert.Equal("#123456", Orkestro.Core.Model.Look.AccentHex("custom", "#123456"));
        Assert.Equal("#ffffff", Orkestro.Core.Model.Look.Shade("#000000", 1));
        Assert.Equal("#000000", Orkestro.Core.Model.Look.Shade("#808080", -1));
    }
}

public class WindowsVpnTests
{
    /// <summary>The sizes of ras.h on 64-bit Windows (4-byte packing).</summary>
    [Fact]
    public void Structures_have_the_sizes_of_ras_h()
    {
        if (IntPtr.Size != 8) return;
        Assert.Equal((1388, 1048, 2112, 608), Orkestro.Core.Vpn.WindowsVpn.Sizes);
    }

    /// <summary>On Windows itself: it takes our sizes, and refuses the size version 0.17 passed (632).</summary>
    [Fact]
    public void Windows_takes_the_structures()
    {
        if (!OperatingSystem.IsWindows() || IntPtr.Size != 8) return;
        Assert.Equal(632, Orkestro.Core.Vpn.WindowsVpn.Probe(1392).Connections);
        var (connections, entries, dial) = Orkestro.Core.Vpn.WindowsVpn.Probe();
        Assert.Equal(0, connections);
        Assert.NotEqual(632, entries);
        Assert.NotEqual(632, dial);
    }
}
