$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing, System.Windows.Forms
$exe = "$env:LOCALAPPDATA\Programs\Orkestro\Orkestro.exe"
$log = "$env:LOCALAPPDATA\Orkestro\WinUI\orkestro.log"
$docs = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'Orkestro'
$vault = Join-Path $docs 'Connections.orkestro'
New-Item -ItemType Directory -Force shots | Out-Null
$script:bad = 0
function Check($what, $ok) { if ($ok) { Write-Host "ok   $what" } else { Write-Host "FAIL $what"; $script:bad++ } }
function Shot($name) {
  $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
  $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
  [System.Drawing.Graphics]::FromImage($bmp).CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size)
  $bmp.Save((Join-Path (Resolve-Path shots) "$name.png"))
}
function Run-App {
  Remove-Item $log -ErrorAction SilentlyContinue
  $w = [Diagnostics.Stopwatch]::StartNew()
  $p = Start-Process $exe -PassThru
  while ($w.Elapsed.TotalSeconds -lt 60 -and -not ((Test-Path $log) -and (Select-String $log -Pattern 'window shown' -Quiet))) { Start-Sleep -Milliseconds 50 }
  $script:startMs = $w.ElapsedMilliseconds
  Start-Sleep -Seconds 3
  $p
}
function Stop-App { Get-Process Orkestro -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 1 }
function Root { $p = Get-Process Orkestro | Select-Object -First 1; [System.Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle) }
function Find($name, $seconds = 10) {
  $c = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::NameProperty), $name
  for ($i = 0; $i -lt $seconds * 4; $i++) {
    $all = (Root).FindAll([System.Windows.Automation.TreeScope]::Descendants, $c)
    foreach ($e in $all) { if ($e.Current.ControlType -eq [System.Windows.Automation.ControlType]::Button -and -not $e.Current.IsOffscreen) { return $e } }
    Start-Sleep -Milliseconds 250
  }
  $null
}
function Click($name) { $e = Find $name; if ($null -eq $e) { Shot "missing-$([guid]::NewGuid().ToString('N').Substring(0,4))"; throw "no button '$name'" }; $e.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 1200 }

function Seen($part, $seconds = 8) {
  for ($i = 0; $i -lt $seconds * 2; $i++) {
    foreach ($e in (Root).FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)) { if ($e.Current.Name -like "*$part*") { return $true } }
    Start-Sleep -Milliseconds 500
  }
  $false
}
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class Mouse {
  [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] static extern void mouse_event(uint f, uint x, uint y, uint d, IntPtr e);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  public static void Right(int x, int y) { SetCursorPos(x, y); System.Threading.Thread.Sleep(150); mouse_event(8,0,0,0,IntPtr.Zero); mouse_event(16,0,0,0,IntPtr.Zero); }
  public static void Move(int x, int y) { SetCursorPos(x, y); }
  [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
  static void To(int x, int y) { mouse_event(0x8001, (uint)(x * 65536L / GetSystemMetrics(0) + 1), (uint)(y * 65536L / GetSystemMetrics(1) + 1), 0, IntPtr.Zero); System.Threading.Thread.Sleep(25); }
  public static void Drag(int x, int y, int x2, int y2) { To(x, y); System.Threading.Thread.Sleep(300); mouse_event(2,0,0,0,IntPtr.Zero); System.Threading.Thread.Sleep(250); for (int i = 1; i <= 40; i++) To(x + (x2 - x) * i / 40, y + (y2 - y) * i / 40); System.Threading.Thread.Sleep(700); To(x2 + 1, y2); System.Threading.Thread.Sleep(300); mouse_event(4,0,0,0,IntPtr.Zero); }
  public static void Click(int x, int y, int n) { SetCursorPos(x, y); System.Threading.Thread.Sleep(150); for (int i = 0; i < n; i++) { mouse_event(2,0,0,0,IntPtr.Zero); mouse_event(4,0,0,0,IntPtr.Zero); System.Threading.Thread.Sleep(60); } }
}
"@
function DoubleClick($name, $times = 2) {
  [Mouse]::SetForegroundWindow((Get-Process Orkestro | Select-Object -First 1).MainWindowHandle) | Out-Null; Start-Sleep -Milliseconds 300
  $c = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::NameProperty), $name
  $e = $null
  for ($i = 0; $i -lt 40 -and $null -eq $e; $i++) { $e = (Root).FindFirst([System.Windows.Automation.TreeScope]::Descendants, $c); if ($null -eq $e) { Start-Sleep -Milliseconds 250 } }
  if ($null -eq $e) { Shot "missing-$name"; throw "not there: $name" }
  $r = $e.Current.BoundingRectangle
  [Mouse]::Click([int]($r.X + [Math]::Min($r.Width / 2, 40)), [int]($r.Y + $r.Height / 2), $times); Start-Sleep -Milliseconds 700
}
function Wait-For($what, $seconds, $test) { for ($i = 0; $i -lt $seconds * 5; $i++) { if (& $test) { Check $what $true; return }; Start-Sleep -Milliseconds 200 }; Check $what $false }


function At($name, $seconds = 10) {
  $c = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::NameProperty), $name
  for ($i = 0; $i -lt $seconds * 4; $i++) {
    foreach ($e in (Root).FindAll([System.Windows.Automation.TreeScope]::Descendants, $c)) {
      $r = $e.Current.BoundingRectangle
      if (-not $e.Current.IsOffscreen -and $r.Width -gt 0 -and $r.Height -gt 0) { return $r }
    }
    Start-Sleep -Milliseconds 250
  }
  Write-Host "     not there: $name"; $null
}
function Front { [Mouse]::SetForegroundWindow((Get-Process Orkestro | Select-Object -First 1).MainWindowHandle) | Out-Null; Start-Sleep -Milliseconds 300 }
function X($r) { [int]($r.X + [Math]::Min($r.Width / 2, 40)) }
function Y($r) { [int]($r.Y + $r.Height / 2) }
function Do-Click($name, $times = 1) { $r = At $name; if ($null -eq $r) { $script:bad++; Write-Host "FAIL no '$name' to click"; return }; [Mouse]::Click((X $r), (Y $r), $times); Start-Sleep -Milliseconds 900 }
function Do-Right($name) { $r = At $name; if ($null -eq $r) { $script:bad++; Write-Host "FAIL no '$name'"; return }; [Mouse]::Right((X $r), (Y $r)); Start-Sleep -Milliseconds 900 }
function Keys($k) { [System.Windows.Forms.SendKeys]::SendWait($k); Start-Sleep -Milliseconds 700 }
function Away { $w = (Root).Current.BoundingRectangle; [Mouse]::Move([int]($w.X + $w.Width / 2), [int]($w.Y + $w.Height - 30)); Start-Sleep -Milliseconds 700 }
Add-Type 'using System; using System.Runtime.InteropServices; public static class Wheel { [DllImport("user32.dll")] static extern void mouse_event(uint f, uint x, uint y, int d, IntPtr e); public static void Down() { mouse_event(0x800, 0, 0, -360, IntPtr.Zero); System.Threading.Thread.Sleep(60); } }'
function Do-Click-Menu($name) {
  $c = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::NameProperty), $name
  for ($i = 0; $i -lt 20; $i++) {
    foreach ($e in [System.Windows.Automation.AutomationElement]::RootElement.FindAll([System.Windows.Automation.TreeScope]::Descendants, $c)) {
      if ($e.Current.ControlType -eq [System.Windows.Automation.ControlType]::MenuItem) { $r = $e.Current.BoundingRectangle; [Mouse]::Click((X $r), (Y $r), 1); Start-Sleep -Milliseconds 900; return }
    }
    Start-Sleep -Milliseconds 250
  }
  Write-Host "FAIL no menu item '$name'"; $script:bad++
}
function Log-Has($p) { [bool](Select-String $log -Pattern $p -Quiet) }
function Try-Step($name, $block) { Write-Host "--- $name"; try { & $block } catch { Write-Host "FAIL $name threw: $_"; $script:bad++; Shot "threw-$name" } }

try { Set-DisplayResolution -Width 1600 -Height 1000 -Force } catch { try { Set-DisplayResolution -Width 1920 -Height 1080 -Force } catch { Write-Host "     no other resolution: $_" } }
Start-Sleep 2
$b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds; Write-Host "     screen $($b.Width)x$($b.Height)"
(New-Object -ComObject Shell.Application).MinimizeAll()
$site = 'C:\ftpsite'; New-Item -ItemType Directory -Force "$site\logs" | Out-Null
foreach ($n in 'readme.txt', 'server.conf', 'backup.zip') { [IO.File]::WriteAllText("$site\$n", "made up $n") ; (Get-Item "$site\$n").LastWriteTime = '2026-01-15 10:00' }
(Get-Item "$site\logs").LastWriteTime = '2026-01-15 10:00'
Start-Process python -ArgumentList 'check\flood.py', '2222', 'C:\ssh.log' -WindowStyle Hidden
function Seed { & dotnet run --project check/seed/seed.csproj -c Release -- @args }

Add-Type 'using System; using System.Runtime.InteropServices; public static class Win { [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c); [DllImport("user32.dll")] public static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint t, out IntPtr r); }'
function Handle { (Get-Process Orkestro | Select-Object -First 1).MainWindowHandle }
function Answers { $w = [Diagnostics.Stopwatch]::StartNew(); $r = [IntPtr]::Zero; [Win]::SendMessageTimeout((Handle), 0, [IntPtr]::Zero, [IntPtr]::Zero, 0, 20000, [ref]$r) | Out-Null; $w.ElapsedMilliseconds }
Add-Type @"
using System; using System.Text; using System.Runtime.InteropServices;
public static class Kb {
  [StructLayout(LayoutKind.Sequential)] struct R { public int a, b, c, d; }
  [StructLayout(LayoutKind.Sequential)] struct G { public int size, flags; public IntPtr active, focus, capture, menu, move, caret; public R r; }
  [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint t, ref G g);
  [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
  static string C(IntPtr h) { var s = new StringBuilder(200); GetClassName(h, s, 200); return s.ToString(); }
  public static string Info() { var g = new G(); g.size = Marshal.SizeOf(typeof(G)); GetGUIThreadInfo(0, ref g); var f = GetForegroundWindow(); var t = new StringBuilder(200); GetWindowText(f, t, 200); uint p; GetWindowThreadProcessId(g.focus, out p); return "front '" + t + "' (" + C(f) + "), keyboard in " + C(g.focus) + " of process " + p; }
}
"@
function Where-Keys($when) { $e = $null; try { $e = [System.Windows.Automation.AutomationElement]::FocusedElement.Current } catch {}; Write-Host "     $when`: $([Kb]::Info()); element '$($e.Name)' $($e.ClassName) $($e.ControlType.ProgrammaticName)" }
function Into-Terminal { $w = (Root).Current.BoundingRectangle; [Mouse]::Click([int]($w.X + $w.Width * 0.7), [int]($w.Y + $w.Height * 0.6), 1); Start-Sleep -Milliseconds 500 }
function Same($a, $b) { (Get-FileHash "shots\$a.png").Hash -eq (Get-FileHash "shots\$b.png").Hash }
function Srv($p) { [bool](Select-String 'C:\ssh.log' -Pattern $p -Quiet) }
$which = $args[0]
Remove-Item $docs, "$env:APPDATA\Orkestro" -Recurse -Force -ErrorAction SilentlyContinue
Add-Type @"
using System; using System.Collections.Generic; using System.Diagnostics; using System.Runtime.InteropServices; using System.Threading;
// Watches one point of the screen as fast as Windows gives it, and keeps every change of its colour.
public static class Eye {
  [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
  [DllImport("gdi32.dll")] static extern uint GetPixel(IntPtr dc, int x, int y);
  static volatile bool on; static Thread t; public static List<string> Seen = new List<string>(); public static int Looks; public static double Longest;
  public static void Start(int x, int y) { Seen.Clear(); Looks = 0; Longest = 0; on = true; t = new Thread(() => { var dc = GetDC(IntPtr.Zero); var w = Stopwatch.StartNew(); uint last = 0xffffffff; double at = 0;
    while (on) { var c = GetPixel(dc, x, y); var now = w.Elapsed.TotalMilliseconds; if (now - at > Longest) Longest = now - at; at = now; Looks++;
      if (c != last) { Seen.Add(string.Format("{0:0} ms #{1:X2}{2:X2}{3:X2}", now, c & 255, (c >> 8) & 255, (c >> 16) & 255)); last = c; } } }); t.Start(); }
  public static string[] Stop() { on = false; t.Join(); return Seen.ToArray(); }
}
"@
function TabRects {
  $c = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::ControlTypeProperty), ([System.Windows.Automation.ControlType]::TabItem)
  @((Root).FindAll([System.Windows.Automation.TreeScope]::Descendants, $c) | ForEach-Object { $_.Current.BoundingRectangle } | Where-Object { $_.Width -gt 20 } | Sort-Object X)
}
function Connected { (Select-String $log -Pattern 'ssh connected').Count }
Try-Step 'start' { Run-App | Out-Null; Stop-App; Seed new; Seed flood; Seed closing; Run-App | Out-Null }
function Typed($what) { Start-Sleep -Milliseconds 1200; $l = (Get-Content 'C:\ssh.log').Count; Keys 'k{ENTER}'; Start-Sleep -Milliseconds 400; $got = (Get-Content 'C:\ssh.log').Count -gt $l; Check "$what`: typed text arrives ($([Kb]::Info()))" $got }
function Open-One($first) { $was = Connected; if ($first) { Do-Click 'Поток' 2 } else { Do-Right 'Поток'; Do-Click-Menu 'Подключиться (новая сессия)' }; for ($k = 0; $k -lt 100 -and (Connected) -le $was; $k++) { Start-Sleep -Milliseconds 200 } }
Front; [Win]::ShowWindow((Handle), 3) | Out-Null; Start-Sleep 1
Try-Step 'open' { Open-One $true; Typed 'first session'; Open-One $false; Typed 'new session'; Open-One $false; Typed 'one more new session' }
Try-Step 'switch' {
  $r = @(TabRects)[0]; [Mouse]::Click([int]($r.X + 40), [int]($r.Y + $r.Height / 2), 1); Typed 'another tab by a click'
  Into-Terminal; Typed 'after a click in the terminal'
  $r = @(TabRects)[1]; [Mouse]::Click([int]($r.X + 40), [int]($r.Y + $r.Height / 2), 1); Typed 'another tab, the keyboard was in a terminal'
  $r = @(TabRects)[1]; [Mouse]::Click([int]($r.X + 40), [int]($r.Y + $r.Height / 2), 1); Typed 'the same tab clicked again'
  Do-Click 'Поток' 2; Typed 'its server double clicked again'
  Open-One $false; Typed 'new session, the keyboard was in a terminal'
  $r = @(TabRects)[-1]; [Mouse]::Click([int]($r.X + $r.Width - 18), [int]($r.Y + $r.Height / 2), 1); Typed 'after closing a tab' }
Try-Step 'window' {
  [Win]::ShowWindow((Handle), 6) | Out-Null; Start-Sleep 2; [Win]::ShowWindow((Handle), 9) | Out-Null; Typed 'minimized and back'
  Into-Terminal; [Win]::ShowWindow((Handle), 6) | Out-Null; Start-Sleep 2; [Win]::ShowWindow((Handle), 9) | Out-Null; Typed 'minimized with the keyboard in it, and back'
  Start-Process notepad; Start-Sleep 3; Get-Process notepad -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 1; Front; Typed 'another program and back'
  Front; Keys '^{,}'; Start-Sleep 1; Keys '{ESC}'; Typed 'the settings opened and closed' }
Shot '70-end'
Get-Content $log | Where-Object { $_ -match 'focus trace|ssh |tab ' } | ForEach-Object { Write-Host "       $_" }
Select-String $log -Pattern '\[error\]|unhandled' | ForEach-Object { Write-Host "       $($_.Line)"; $script:bad++ }
Stop-App
Write-Host "$script:bad failed"
exit $script:bad
