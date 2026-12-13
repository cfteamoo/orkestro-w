using Orkestro.Core.Model;

namespace Orkestro.Core.Tests;

public class TabFitTests
{
    private static double Used(double[] titles, double? cap) => titles.Sum(t => cap is { } c ? Math.Min(t, c) : t);

    [Fact]
    public void Titles_that_fit_are_not_cut()
    {
        Assert.Null(TabFit.Cap([40, 160, 45], 300));
        Assert.Null(TabFit.Cap([], 10));
    }

    [Fact]
    public void The_longest_title_is_cut_first()
    {
        var titles = new double[] { 40, 180, 45, 140, 50, 200 };
        var room = titles.Sum() - 10;
        var cap = TabFit.Cap(titles, room)!.Value;
        Assert.Equal(190, cap, 3); // only the 200 one is shorter now
        Assert.Equal(room, Used(titles, cap), 3);
        // 30 short: the 200 and the 180 come down to one width, 175.
        Assert.Equal(175, TabFit.Cap(titles, titles.Sum() - 30)!.Value, 3);
    }

    [Fact]
    public void Long_titles_come_down_to_one_width_short_ones_stay_whole()
    {
        var titles = new double[] { 40, 180, 45, 140, 50, 200 };
        var cap = TabFit.Cap(titles, 400)!.Value;
        Assert.Equal((400 - 40 - 45 - 50) / 3.0, cap, 3);
        Assert.True(cap > 50);
        Assert.Equal(400, Used(titles, cap), 3);
    }

    [Fact]
    public void At_the_end_all_are_of_one_width_and_then_none()
    {
        var titles = new double[] { 40, 180, 45, 140, 50, 200 };
        Assert.Equal(20, TabFit.Cap(titles, 120)!.Value, 3);
        Assert.Equal(0, TabFit.Cap(titles, 0));
        Assert.Equal(0, TabFit.Cap(titles, -50));
    }
}
