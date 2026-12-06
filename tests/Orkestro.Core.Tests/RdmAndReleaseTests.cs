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
