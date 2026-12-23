using System.Diagnostics;
using System.Text;
using Orkestro.Services;
using Orkestro.Sessions;

var bad = 0;
void Check(string what, bool ok) { Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}"); if (!ok) bad++; }
var site = Directory.CreateTempSubdirectory("site").FullName;
File.WriteAllText(Path.Combine(site, "one.txt"), "1"); Directory.CreateDirectory(Path.Combine(site, "sub"));
Process? server = null;
async Task Start(int idle) { server = Process.Start("python3", ["check/ftp/server.py", site, idle.ToString()]); await Task.Delay(1500); }
async Task Kill() { server!.Kill(); await server.WaitForExitAsync(); await Task.Delay(300); }
var none = CancellationToken.None;
async Task<string> Try(Func<Task> work) { try { await work(); return "ok"; } catch (Exception e) { var k = FileBackends.Explain(e); return k.Length > 0 ? k : $"{e.GetType().Name}: {e.Message}"; } }
Task<IFileBackend> Connect() => FileBackends.ConnectAsync(new FileServer("127.0.0.1", 2121, "none", "tester", "Made-Up-1", 2), _ => true, null, none);
Task Up(IFileBackend f, string name, string text) => f.UploadAsync(new MemoryStream(Encoding.UTF8.GetBytes(text)), "/" + name, _ => { }, none);
string Site(string n) => File.Exists(Path.Combine(site, n)) ? File.ReadAllText(Path.Combine(site, n)) : "-";

await Start(3);
var f = await Connect();
Check("the folder is listed", (await f.ListAsync("/", none)).Count == 2);
await Up(f, "a.txt", "first");
foreach (var ask in new[] { 1, 30 })
{
    FtpFiles.AskAfter = TimeSpan.FromSeconds(ask);
    var how = ask == 1 ? "asked first" : "not asked first";
    await Task.Delay(6000); // the server ended both connections (421)
    Check($"idle, ended by the server, {how}: listing", await Try(() => f.ListAsync("/", none)) == "ok");
    await Task.Delay(6000);
    var r = await Try(() => Up(f, "a.txt", "after idle " + ask)); Check($"idle, ended by the server, {how}: upload ({r}, {Site("a.txt")})", ask == 30 || (r == "ok" && Site("a.txt") == "after idle 1"));
    await Task.Delay(6000);
    r = await Try(() => f.CreateFolderAsync("/new" + ask, none)); Check($"idle, ended by the server, {how}: a new folder ({r})", ask == 30 || r == "ok");
}
await Kill(); await Start(300);
FtpFiles.AskAfter = TimeSpan.FromSeconds(30);
Check($"the server started again: listing ({await Try(() => f.ListAsync("/", none))})", await Try(() => f.ListAsync("/", none)) == "ok");
await Up(f, "b.txt", "b");
await Kill();
var gone = await Try(() => f.ListAsync("/", none));
Check($"the server is gone: listing says {gone}", gone is "Tabs_Refused" or "Tabs_Reset");
Check("and it is not connected (the tab offers Reconnect)", !f.IsConnected);
gone = await Try(() => Up(f, "b.txt", "bb"));
Check($"the server is gone: upload says {gone}", gone is "Tabs_Refused" or "Tabs_Reset");
gone = await Try(() => f.DownloadAsync("/b.txt", new MemoryStream(), _ => { }, none));
Check($"the server is gone: download says {gone}", gone is "Tabs_Refused" or "Tabs_Reset");
await Start(300);
Check($"back again: upload ({await Try(() => Up(f, "b.txt", "bbb"))}, {Site("b.txt")})", Site("b.txt") == "bbb");
gone = await Try(() => f.DownloadAsync("/none.txt", new MemoryStream(), _ => { }, none)); Check($"a wrong name is still said as it is: {gone}", gone.Contains("none.txt"));
f.Dispose(); await Kill();
return bad;

namespace Orkestro.Services
{
    public static class Log { public static void Info(string m) => Console.WriteLine("log: " + m); public static void Error(string m, Exception? e = null) => Console.WriteLine($"log error: {m}: {e}"); }
}
