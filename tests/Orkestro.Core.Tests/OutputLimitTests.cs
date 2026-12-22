using Orkestro.Core.Net;

namespace Orkestro.Core.Tests;

/// <summary>A terminal's output is received no faster than it is shown (1.17).</summary>
public class OutputLimitTests
{
    private const int Chunk = 32 * 1024;

    /// <summary>A server that never stops: how many chunks get in until the receiving thread waits.</summary>
    private static async Task<(Task Receiving, Func<int> Got)> FloodAsync(OutputLimit limit, int chunks)
    {
        var got = 0;
        var receiving = Task.Run(() =>
        {
            for (var i = 0; i < chunks; i++)
            {
                Interlocked.Increment(ref got);
                limit.Arrived(Chunk);
            }
        });
        await SettledAsync(() => Volatile.Read(ref got));
        return (receiving, () => Volatile.Read(ref got));
    }

    /// <summary>Until the number hasn't changed for a while.</summary>
    private static async Task SettledAsync(Func<int> number)
    {
        for (int last = -1, same = 0; same < 10; await Task.Delay(20))
        {
            var now = number();
            same = now == last ? same + 1 : 0;
            last = now;
        }
    }

    [Fact]
    public async Task A_flood_waits_until_what_came_is_shown()
    {
        var limit = new OutputLimit();
        var (receiving, got) = await FloodAsync(limit, 100);
        // The chunk that goes over the limit is the last one.
        Assert.Equal(OutputLimit.WhenVisible / Chunk + 1, got());
        Assert.False(receiving.IsCompleted);

        limit.Shown(3 * Chunk);
        await SettledAsync(got);
        Assert.Equal(OutputLimit.WhenVisible / Chunk + 4, got());

        for (var i = 0; i < 100; i++) limit.Shown(Chunk);
        await receiving.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(100, got());
    }

    [Fact]
    public async Task Ordinary_output_never_waits()
    {
        var limit = new OutputLimit();
        var work = Task.Run(() =>
        {
            for (var i = 0; i < 10_000; i++)
            {
                limit.Arrived(200);
                limit.Shown(200);
            }
        });
        await work.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task The_end_of_the_connection_lets_the_receiving_thread_go()
    {
        var limit = new OutputLimit();
        var (receiving, got) = await FloodAsync(limit, 100);
        limit.Release();
        await receiving.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(100, got());
    }

    [Fact]
    public async Task Minimized_the_program_on_the_server_goes_on_much_longer()
    {
        var limit = new OutputLimit { Visible = false };
        var chunks = (int)(OutputLimit.WhenHidden / Chunk);
        var (receiving, got) = await FloodAsync(limit, chunks);
        await receiving.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(chunks, got());

        // Shown again: the usual limit, once what has gathered is taken in.
        limit.Visible = true;
        var (more, gotMore) = await FloodAsync(limit, 8);
        Assert.Equal(1, gotMore());
        limit.Shown(OutputLimit.WhenHidden);
        await more.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Minimized_while_it_waits_it_goes_on()
    {
        var limit = new OutputLimit();
        var (receiving, _) = await FloodAsync(limit, 50);
        Assert.False(receiving.IsCompleted);
        limit.Visible = false;
        await receiving.WaitAsync(TimeSpan.FromSeconds(10));
    }
}
