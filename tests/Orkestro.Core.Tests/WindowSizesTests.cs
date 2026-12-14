using System.Text.Json.Nodes;
using Orkestro.Core.Model;

namespace Orkestro.Core.Tests;

/// <summary>Settings → Appearance → Sizes in windows (1.12): standard out of the box, Orkestro Classic's when chosen.</summary>
public class WindowSizesTests
{
    [Theory]
    [InlineData(null, "standard", false)]
    [InlineData("standard", "standard", false)]
    [InlineData("classic", "classic", true)]
    [InlineData("something-new", "standard", false)]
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
        var s = new AppSettings(json) { WindowSizes = "classic" };
        Assert.Equal("classic", (string?)json["windowSizes"]);
        s.WindowSizes = "standard";
        Assert.Equal("standard", (string?)json["windowSizes"]);
    }
}
