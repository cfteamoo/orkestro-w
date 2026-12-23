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
function Tail($n = 12) { Get-Content $log -Tail $n | ForEach-Object { Write-Host "       $_" } }
function Count($p) { @(Select-String $log -Pattern $p).Count }
function Refusals { @(Get-WinEvent -FilterHashtable @{ LogName = 'Security'; Id = 4625; StartTime = $script:since } -ErrorAction SilentlyContinue).Count }
function Cut { New-Item -Force 'C:\cut' | Out-Null }
function Whole { Remove-Item 'C:\cut' -Force -ErrorAction SilentlyContinue }
function Icon($name) { $r = At $name; if ($null -eq $r) { throw "no row $name" }; @([int]($r.X - 16), [int]($r.Y + $r.Height / 2)) }
function Editing($name) { $e = Find 'Сохранить' 3; $null -ne $e }
Try-Step 'start' { Run-App | Out-Null; Stop-App; Seed new; Seed password; Seed flood; Run-App | Out-Null; Front; [Win]::ShowWindow((Handle), 3) | Out-Null; Start-Sleep 1; Get-Content $log -TotalCount 1 }
if ($which -eq 'copy') {
function Copy-Button { $r = At 'Адрес'; [Mouse]::Click([int]($r.X + 516), [int]($r.Y + $r.Height / 2), 1); Start-Sleep -Milliseconds 700 }
foreach ($t in @(@('Консоль', '127.0.0.1'), @('Файлы', '127.0.0.1'), @('Сервер 1', '127.0.0.2'))) { Try-Step "copy $($t[0])" {
  [System.Windows.Forms.Clipboard]::SetText('before'); $p = Icon $t[0]; [Mouse]::Click($p[0], $p[1], 2); Start-Sleep 1; Shot "70-$($t[1])-$($t[0].Length)"
  Copy-Button; Shot "71-copied-$($t[0].Length)"; $got = [System.Windows.Forms.Clipboard]::GetText(); Check "the address is copied ($got)" ($got -eq $t[1])
  if ($t[0] -eq 'Сервер 1') {
    $r = At 'Адрес'; [Mouse]::Click([int]($r.X + 280), [int]($r.Y + $r.Height / 2), 1); Keys '^a'; Keys 'new.example.test'; Shot '72-typed'; Copy-Button; $got = [System.Windows.Forms.Clipboard]::GetText(); Check "what is typed, not saved ($got)" ($got -eq 'new.example.test')
    [Mouse]::Click([int]($r.X + 280), [int]($r.Y + $r.Height / 2), 1); Keys '^a'; Keys '{DEL}'; [System.Windows.Forms.Clipboard]::SetText('before'); Copy-Button; Shot '73-empty'; Check 'an empty field copies nothing' ([System.Windows.Forms.Clipboard]::GetText() -eq 'before') }
  Do-Click 'Вход'; $r = At 'Пользователь'; if ($null -ne $r) { [Mouse]::Click([int]($r.X + 330), [int]($r.Y + $r.Height / 2), 1); Keys 'x'; Shot "74-user-$($t[0].Length)" }
  Keys '{ESC}' } }
Try-Step 'the menu' { [System.Windows.Forms.Clipboard]::SetText('before'); Do-Right 'Файлы'; Do-Click-Menu 'Скопировать адрес'; $got = [System.Windows.Forms.Clipboard]::GetText(); Check "the menu's copy keeps the port ($got)" ($got -eq '127.0.0.1:2121') }
} elseif ($which -eq 'icon') {
Try-Step 'icon' {
  $p = Icon 'Консоль'; [Mouse]::Move($p[0], $p[1]); Start-Sleep 1; Shot '80-not-selected'
  [Mouse]::Click($p[0], $p[1], 1); Start-Sleep 1; Check 'one click on the icon of another row only selects' (-not (Editing)); Shot '81-info'
  $q = Icon 'Файлы'; [Mouse]::Click($q[0], $q[1], 1); Start-Sleep 1
  $p = Icon 'Консоль'; [Mouse]::Click($p[0], $p[1], 1); Start-Sleep -Milliseconds 1200; [Mouse]::Click($p[0], $p[1], 1); Start-Sleep 1
  Check 'a click on the selected row''s icon opens Edit' (Editing); Shot '82-edit'; Keys '{ESC}'
  $q = Icon 'Файлы'; [Mouse]::Click($q[0], $q[1], 2); Start-Sleep 1; Check 'a double click on another row''s icon opens Edit' (Editing); Keys '{ESC}'
  $q = Icon 'Лаборатория'; [Mouse]::Click($q[0], $q[1], 2); Start-Sleep 1; Check 'a folder''s too' (Editing); Shot '83-folder'; Keys '{ESC}'
  Check 'nothing was connected' (-not (Log-Has 'ssh view|connected')) }
Try-Step 'back to the tab' {
  Do-Click 'Поток' 2; Wait-For 'the name connects as before' 60 { Log-Has 'ssh connected' }; Start-Sleep 2
  $q = Icon 'Файлы'; [Mouse]::Click($q[0], $q[1], 2); Start-Sleep 1; Shot '84a-edit'; Check 'Edit over a session' (Editing); Shot '84b-edit'; Keys '{ESC}'; Start-Sleep 1; Shot '84-back'
  $l = (Get-Content 'C:\ssh.log').Count; Keys 'k{ENTER}'; Start-Sleep -Milliseconds 500; Check 'typed text goes to the session again' ((Get-Content 'C:\ssh.log').Count -gt $l)
  Do-Click 'Консоль' 2; Wait-For 'a second tab' 60 { (Count 'ssh connected') -ge 2 }; Start-Sleep 2
  $n = Count 'tab press|tab selected'; $p = Icon 'Поток'; [Mouse]::Click($p[0], $p[1], 1); Start-Sleep 1; Shot '85-icon-of-a-connected-one'
  [Mouse]::Click($p[0], $p[1], 1); Start-Sleep 1; Shot '85a-edit'; Check 'its second click opens Edit' (Editing); Keys '{ESC}'; Start-Sleep 1; Shot '86-back-again'
  Do-Click 'Поток'; Start-Sleep 1; Shot '87-name-goes-to-its-tab' }
} else {
Start-Process python -ArgumentList 'check\line.py' -WindowStyle Hidden; for ($i = 0; $i -lt 40 -and -not (Test-Path 'C:\line.ready'); $i++) { Start-Sleep -Milliseconds 500 }; Write-Host "     line tool: $(Test-Path 'C:\line.ready')"
Try-Step 'connect' { Do-Click 'Сервер 1' 2; Wait-For 'connected' 60 { Log-Has 'rdp window' }; Start-Sleep 15; Shot '90-rdp'; Tail 6 }
Try-Step 'a silent line' {
  if ($which -ne 'route') { Start-Sleep 150 }; Cut; $w = [Diagnostics.Stopwatch]::StartNew(); Wait-For 'the cut line is noticed' 400 { Log-Has 'rdp reconnect' }; Write-Host "     after $([int]$w.Elapsed.TotalSeconds) s"; Start-Sleep 3; Shot '91-returning'; Whole
  Wait-For 'brought back by itself' 90 { Log-Has 'rdp reconnect: connected' }; Start-Sleep 5; Shot '92-back'; Tail 14 }
if ($which -eq 'route') {
Try-Step 'no network' {
  $gw = Get-NetRoute -DestinationPrefix '0.0.0.0/0' | Select-Object -First 1; Cut; Start-Sleep 3
  Get-NetRoute -DestinationPrefix '0.0.0.0/0' | Format-Table | Out-String | Write-Host
  # The way out comes back by itself whatever happens here: without it the runner is lost.
  Start-Process powershell -WindowStyle Hidden -ArgumentList '-Command', "Start-Sleep 100; route add 0.0.0.0 mask 0.0.0.0 $($gw.NextHop) if $($gw.InterfaceIndex); ipconfig /renew"
  route delete 0.0.0.0 | Write-Host
  Wait-For 'noticed' 90 { (Count 'rdp reconnect: the session dropped') -ge 2 }; Whole
  Wait-For 'the tab waits for a network' 90 { Log-Has 'waits for a network' }; Start-Sleep 3; Shot '93-waits'; $n = Count 'rdp reconnect: attempt'; Start-Sleep 12; Check 'no attempts meanwhile' ((Count 'rdp reconnect: attempt') -eq $n)
  Check 'still waiting' ((Count 'rdp reconnect: connected') -eq 1)
  Wait-For 'the network is back: connected by itself' 120 { (Count 'rdp reconnect: connected') -ge 2 }; Start-Sleep 5; Shot '94-back'; Tail 12 }
}
}
Get-Content 'C:\line.txt' -ErrorAction SilentlyContinue | ForEach-Object { Write-Host "       line $_" }
Whole
Select-String $log -Pattern '\[error\]|unhandled' | ForEach-Object { Write-Host "       $($_.Line)"; $script:bad++ }
Stop-App
Write-Host "$script:bad failed"
exit $script:bad
