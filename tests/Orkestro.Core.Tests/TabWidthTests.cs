using System.Text.Json.Nodes;
using Orkestro.Core.Model;

namespace Orkestro.Core.Tests;

/// <summary>The tabs' width (0.65): "Medium" (180 px) out of the box, "Like Windows" (240 px), "As wide as the title".</summary>
public class TabWidthTests
{
    [Theory]
    [InlineData(null, "medium", 180)]
    [InlineData("medium", "medium", 180)]
    [InlineData("fixed", "fixed", 240)]
    [InlineData("dynamic", "dynamic", 180)]
    [InlineData("something-new", "medium", 180)]
    public void Mode_and_width(string? stored, string mode, double width)
    {
        var json = new JsonObject();
        if (stored is not null) json["tabWidthMode"] = stored;
        var s = new AppSettings(json);
        Assert.Equal(mode, s.TabWidthMode);
        Assert.Equal(width, s.TabFixedWidth);
    }
}
