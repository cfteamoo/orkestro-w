using System.Text.Json.Nodes;
using Orkestro.Core.Model;

namespace Orkestro.Core.Tests;

/// <summary>Settings → Appearance → Interface (1.12): "Optimal" (Orkestro Classic's sizes) out of the box, "Like Windows" when chosen.</summary>
public class WindowSizesTests
{
    [Theory]
    [InlineData(null, "classic", true)]
    [InlineData("standard", "standard", false)]
    [InlineData("classic", "classic", true)]
    [InlineData("something-new", "classic", true)]
    public void The_sizes_read_from_the_settings(string? stored, string sizes, bool classic)
    {
        var json = new JsonObject();
        if (stored is not null) json["windowSizes"] = stored;
        var s = new AppSettings(json);
        Assert.Equal(sizes, s.WindowSizes);
        Assert.Equal(classic, s.ClassicSizes);
    }

    [Fact]
    public void The_chosen_sizes_are_kept_in_the_settings()
    {
        var json = new JsonObject();
        var s = new AppSettings(json) { WindowSizes = "standard" };
        Assert.Equal("standard", (string?)json["windowSizes"]);
        s.WindowSizes = "classic";
        Assert.Equal("classic", (string?)json["windowSizes"]);
    }

    /// <summary>The "Classic menus" setting is gone (1.12-beta2), but a file that has its field keeps it.</summary>
    [Fact]
    public void The_old_classic_menus_field_is_kept()
    {
        var json = new JsonObject { ["classicMenu"] = false };
        var s = new AppSettings(json) { WindowSizes = "standard" };
        Assert.False((bool?)json["classicMenu"]);
        Assert.Equal("standard", s.WindowSizes);
    }
}
