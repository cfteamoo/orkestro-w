using System.Diagnostics;
using System.Text;
using System.Threading.Channels;
using Orkestro.Services;
using Orkestro.Sessions;

var bad = 0;
void Check(string what, bool ok) { Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}"); if (!ok) bad++; }
static string Sh(string c) { var p = Process.Start(new ProcessStartInfo("bash", ["-c", c]) { RedirectStandardOutput = true })!; var o = p.StandardOutput.ReadToEnd(); p.WaitForExit(); return o.Trim(); }

// 1. A flood, Ctrl+C, the next command.
{
    var t = await Term.Open(10);
    t.C.Write("yes 0123456789012345678901234567890123456789012345678901234567890123456789\r");
    await Task.Delay(4000);
    var (arrived, shown) = (t.Arrived, t.ShownBytes);
    var w = Stopwatch.StartNew();
    t.C.Write("\u0003"); t.C.Write("echo MARK$((40+2))\r");
    var ok = await t.Sees("MARK42", 60);
    Check($"a flood, Ctrl+C, the next command's answer after {w.ElapsedMilliseconds} ms ({(t.ShownBytes - shown) / 1024} KB ran on; {(arrived - shown) / 1024} KB were waiting)", ok && w.ElapsedMilliseconds < 3000);
    t.C.Dispose();
}
// 2. All of a long output is there, and the end of the session after it.
{
    var t = await Term.Open(5);
    t.C.Write("stty -echo; PS1=; clear; echo START; seq 1 1500000; exit\r");
    var end = await t.Ended(90);
    var text = Encoding.ASCII.GetString(t.All.ToArray());
    var lines = text[(text.LastIndexOf("START\r\n") + 7)..].Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
    var right = lines.Take(1500000).Select((l, i) => l == (i + 1).ToString()).All(x => x);
    Check($"1,500,000 lines, each in its place ({lines.Length}), then the end of the session ({end})", right && lines.Length >= 1500000 && end);
    t.C.Dispose();
}
// 3. A long paste that the server writes back.
{
    var t = await Term.Open(5);
    t.C.Write("cat > /tmp/paste.txt\r");
    await Task.Delay(1000);
    var paste = string.Concat(Enumerable.Range(1, 50000).Select(i => $"line {i} of a long paste, 0123456789 0123456789 0123\r"));
    var w = Stopwatch.StartNew();
    t.C.Write(paste);
    var held = w.ElapsedMilliseconds;
    t.C.Write("\u0004");
    t.C.Write("echo DONE$((40+2))\r");
    var ok = await t.Sees("DONE42", 90);
    Check($"a paste of {paste.Length / 1024} KB: the window was held for {held} ms, all there after {w.ElapsedMilliseconds} ms", ok && Sh("sudo wc -l < /tmp/paste.txt") == "50000" && held < 100);
    Sh("sudo rm -f /tmp/paste.txt");
    t.C.Dispose();
}
// 4. A terminal that shows nothing for 45 s (a computer that hangs), then goes on.
{
    var t = await Term.Open(10);
    t.C.Write("yes abcdefghij\r");
    await Task.Delay(1000);
    t.Stopped = true;
    await Task.Delay(45000);
    var waiting = (t.Arrived - t.ShownBytes) / 1024;
    t.Stopped = false;
    t.C.Write("\u0003"); t.C.Write("echo BACK$((40+2))\r");
    Check($"after 45 s without showing anything ({waiting} KB waiting) the session goes on", await t.Sees("BACK42", 60));
    // 5. Closed in the middle of a flood, showing nothing.
    t.C.Write("yes abcdefghij\r");
    await Task.Delay(500);
    t.Stopped = true;
    await Task.Delay(1500);
    var w = Stopwatch.StartNew();
    t.C.Dispose();
    var held = w.ElapsedMilliseconds;
    Afterwork.Finish(TimeSpan.FromSeconds(8));
    var all = w.ElapsedMilliseconds;
    await Task.Delay(1000);
    var left = Sh("pgrep -u tester yes | wc -l");
    Check($"closed in the middle of a flood: the window was held for {held} ms, all over after {all} ms, {left} left on the server", held < 100 && all < 5000 && left == "0");
}
Console.WriteLine($"{bad} failed");
#if OLD
return 0;
#else
return bad;
#endif

/// <summary>The terminal page: takes the output in at so many MB a second, and tells the connection.</summary>
sealed class Term
{
    public SshConnection C = null!;
    public readonly MemoryStream All = new();
    public long Arrived, ShownBytes;
    public volatile bool Stopped;
    private readonly TaskCompletionSource<bool> _ended = new();

    public static async Task<Term> Open(int mbPerSecond)
    {
        var t = new Term { C = new SshConnection() };
        var page = Channel.CreateUnbounded<byte[]>();
        t.C.Data += d => { Interlocked.Add(ref t.Arrived, d.Length); page.Writer.TryWrite(d); };
        t.C.Closed += e => { page.Writer.TryWrite([]); };
        _ = Task.Run(async () =>
        {
            var clock = Stopwatch.StartNew(); double free = 0;
            await foreach (var d in page.Reader.ReadAllAsync())
            {
                if (d.Length == 0) { t._ended.TrySetResult(true); continue; }
                while (t.Stopped) { await Task.Delay(20); free = clock.Elapsed.TotalSeconds; }
                free = Math.Max(free, clock.Elapsed.TotalSeconds) + d.Length / (mbPerSecond * 1048576.0);
                var wait = free - clock.Elapsed.TotalSeconds;
                if (wait > 0.005) await Task.Delay(TimeSpan.FromSeconds(wait));
                lock (t.All) t.All.Write(d);
                Interlocked.Add(ref t.ShownBytes, d.Length);
#if !OLD
                t.C.Output.Shown(d.Length);
#endif
            }
        });
        await t.C.ConnectAsync("127.0.0.1", 22, "tester", "Made-Up-1x", 120, 30, _ => true);
        await Task.Delay(1000);
        return t;
    }

    public async Task<bool> Sees(string text, int seconds)
    {
        for (var i = 0; i < seconds * 50; i++)
        {
            lock (All)
            {
                var n = (int)Math.Min(All.Length, 4000);
                if (Encoding.ASCII.GetString(All.GetBuffer(), (int)All.Length - n, n).Contains(text)) return true;
            }
            await Task.Delay(20);
        }
        return false;
    }

    public async Task<bool> Ended(int seconds) => await Task.WhenAny(_ended.Task, Task.Delay(seconds * 1000)) == _ended.Task;
}

namespace Orkestro.Services
{
    public static class Log
    {
        public static void Info(string m) => Console.WriteLine("     " + m);
        public static void Error(string m, Exception? e = null) => Console.WriteLine($"     {m}: {e}");
    }
}
