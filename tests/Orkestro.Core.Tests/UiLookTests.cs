using System.Text.Json.Nodes;
using Orkestro.Core.Model;

namespace Orkestro.Core.Tests;

/// <summary>Settings → Appearance → Look (1.11): Windows 11 out of the box, "Like old Windows" when chosen.</summary>
public class UiLookTests
{
    [Theory]
    [InlineData(null, "windows11", false)]
    [InlineData("windows11", "windows11", false)]
    [InlineData("classic", "classic", true)]
    [InlineData("something-new", "windows11", false)]
    public void The_look_read_from_the_settings(string? stored, string look, bool classic)
    {
        var json = new JsonObject();
        if (stored is not null) json["uiLook"] = stored;
        var s = new AppSettings(json);
        Assert.Equal(look, s.UiLook);
        Assert.Equal(classic, s.ClassicLook);
    }

    [Fact]
    public void The_chosen_look_is_kept_in_the_settings()
    {
        var json = new JsonObject();
        var s = new AppSettings(json);
        s.UiLook = "classic";
        Assert.Equal("classic", (string?)json["uiLook"]);
        s.UiLook = "windows11";
        Assert.Equal("windows11", (string?)json["uiLook"]);
    }
}
