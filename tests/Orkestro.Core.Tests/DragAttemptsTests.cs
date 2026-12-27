using Orkestro.Core.Model;

namespace Orkestro.Core.Tests;

/// <summary>Dragging in the list while it is locked (1.19).</summary>
public class DragAttemptsTests
{
    [Fact]
    public void The_second_attempt_within_half_a_minute_is_told_of()
    {
        var attempts = new DragAttempts();
        Assert.False(attempts.Refused(100));
        Assert.True(attempts.Refused(130));
        // From the beginning again.
        Assert.False(attempts.Refused(131));
        Assert.True(attempts.Refused(140));
    }

    [Fact]
    public void Slips_far_apart_are_not()
    {
        var attempts = new DragAttempts();
        Assert.False(attempts.Refused(0));
        Assert.False(attempts.Refused(31));
        Assert.False(attempts.Refused(62));
    }

    [Fact]
    public void An_icon_opens_the_properties_unless_switched_off()
    {
        var settings = new AppSettings(new System.Text.Json.Nodes.JsonObject());
        Assert.True(settings.IconOpensProperties);
        settings.IconOpensProperties = false;
        Assert.False(settings.IconOpensProperties);
    }
}
