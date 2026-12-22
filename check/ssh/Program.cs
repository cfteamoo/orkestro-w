using System.Diagnostics;
using System.Text;
using Orkestro.Services;
using Orkestro.Sessions;

int Shells() { using var p = Process.Start(new ProcessStartInfo("pgrep", "-u tester -c bash") { RedirectStandardOutput = true })!; var s = p.StandardOutput.ReadToEnd(); p.WaitForExit(); return int.Parse(s.Trim()); }
SshConnection New(StringBuilder text) { var c = new SshConnection(); c.Data += b => { lock (text) text.Append(Encoding.UTF8.GetString(b)); }; return c; }
Task Connect(SshConnection c) => c.ConnectAsync("127.0.0.1", 2222, "tester", "Made-Up-1", 80, 24, _ => true);
var bad = 0;
void Check(string what, bool ok) { Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}"); if (!ok) bad++; }

var text = new StringBuilder();
var one = New(text);
var w = Stopwatch.StartNew();
await Connect(one);
var took = w.ElapsedMilliseconds;
one.Write("echo $((6*7))-here\r");
for (var i = 0; i < 50 && !text.ToString().Contains("42-here"); i++) await Task.Delay(100);
Check($"connected in {took} ms, the shell answers", text.ToString().Contains("42-here"));
Check($"one shell on the server ({Shells()})", Shells() == 1);
w.Restart();
one.Dispose();
Check($"closing holds the caller {w.Elapsed.TotalMilliseconds:0.0} ms", w.ElapsedMilliseconds < 50);
Afterwork.Finish(TimeSpan.FromSeconds(3));
Console.WriteLine($"     the goodbye itself took {w.ElapsedMilliseconds} ms");
await Task.Delay(1000);
Check($"no shell left ({Shells()})", Shells() == 0);

var warm = New(new StringBuilder()); w.Restart(); await Connect(warm); took = w.ElapsedMilliseconds; warm.Dispose(); Console.WriteLine($"     now connected in {took} ms");
// Closed at every moment of connecting.
var closed = 0; var before = 0;
foreach (var at in Enumerable.Range(0, 32).Select(i => (int)(took * i / 28.0)))
{
    var c = New(new StringBuilder());
    var t = Connect(c);
    await Task.Delay(at);
    if (!t.IsCompleted) before++;
    c.Dispose();
    try { await t; } catch (ConnectionClosedException) { closed++; } catch (Exception e) { Console.WriteLine($"     at {at} ms: {e.GetType().Name}: {e.Message}"); }
}
Afterwork.Finish(TimeSpan.FromSeconds(10));
await Task.Delay(1500);
Check($"closed while connecting {before} times of 32 ({closed} said so): no shell left ({Shells()})", closed > 0 && Shells() == 0);
return bad;

namespace Orkestro.Services
{
    public static class Log { public static void Info(string m) => Console.WriteLine("log: " + m); public static void Error(string m, Exception? e = null) => Console.WriteLine($"log error: {m}: {e}"); }
}
