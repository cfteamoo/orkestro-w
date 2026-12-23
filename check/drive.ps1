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
Start-Process python -ArgumentList 'check\ftp.py', $site -WindowStyle Hidden
function Seed { & dotnet run --project check/seed/seed.csproj -c Release -- @args }

Remove-Item $docs, "$env:APPDATA\Orkestro" -Recurse -Force -ErrorAction SilentlyContinue
Try-Step 'first start' { Run-App | Out-Null; Write-Host "     window after $startMs ms"; Shot '01-empty'; Stop-App; Seed new }
Try-Step 'start with connections' {
  Run-App | Out-Null; Write-Host "     window after $startMs ms, $([int]((Get-Process Orkestro).WorkingSet64 / 1MB)) MB"
  Front; Do-Click 'Консоль'; Away; Shot '02-tree' }
Try-Step 'menus' {
  Front; $r = (Root).Current.BoundingRectangle; [Mouse]::Click([int]($r.X + 21), [int]($r.Y + 16), 1); Start-Sleep 1; Shot '03-menu'; Keys '{ESC}'
  Do-Right 'Сервер 1'; Shot '04-menu-rdp'; Keys '{ESC}'
  Do-Right 'Офис'; Shot '05-menu-folder'; Keys '{ESC}' }
Try-Step 'settings' {
  Front; Keys '^{,}'; Start-Sleep 1
  $i = 0
  foreach ($s in 'Общие', 'Внешний вид', 'RDP', 'SSH', 'FTP/SFTP', 'VPN', 'Безопасность', 'Бэкапы', 'О программе') { $i++; Do-Click $s; Away; Shot "06-settings-$i" }
  Do-Click 'Внешний вид'; $r = At 'Внешний вид'; $w = (Root).Current.BoundingRectangle; [Mouse]::Move([int]($w.X + $w.Width / 2), [int]($w.Y + $w.Height / 2)); 1..12 | ForEach-Object { [Wheel]::Down() }; Start-Sleep 1; Shot '07-appearance-end'
  Keys '{ESC}'; Start-Sleep -Milliseconds 500 }
Try-Step 'editor' {
  foreach ($n in 'Сервер 1', 'Консоль', 'Файлы', 'Офис') { Front; Do-Right $n; Do-Click-Menu 'Редактировать…'; Start-Sleep 1; Away; Shot "08-edit-$n"; Keys '{ESC}'; Start-Sleep -Milliseconds 500 } }
Try-Step 'files' { Front; Do-Click 'Файлы' 2; Start-Sleep 3; Check 'files are listed' ($null -ne (At 'server.conf')); Do-Click 'server.conf'; Away; Shot '09-files'; Do-Right 'server.conf'; Shot '10-files-menu'; Keys '{ESC}' }
Try-Step 'terminal' { Front; Do-Click 'Консоль' 2; Wait-For 'ssh connected' 60 { Log-Has 'ssh connected' }; Start-Sleep 2; Away; Shot '11-ssh'; Keys 'echo typed-here{ENTER}'; Start-Sleep 2; Shot '12-ssh-typed' }
Try-Step 'rdp, a wrong password' { Front; Do-Click 'Сервер 1' 2; Wait-For 'the end says a wrong password' 60 { Log-Has 'rdp end: WrongPassword' }; Start-Sleep 1; Shot '13-rdp-wrong' }
Try-Step 'rdp, the password corrected' {
  Seed password; Start-Sleep 3; Front; Do-Click 'Сервер 1' 2; Start-Sleep 25; Shot '14-rdp'
  Check 'connected with the new password, nothing typed' (Log-Has 'rdp.*(connected|login)') 
  Get-Content $log | Select-String 'rdp' | Select-Object -Last 14 | ForEach-Object { Write-Host "       $_" } }
Try-Step 'over the session' { Front; Keys '^{,}'; Start-Sleep 2; Away; Shot '15-settings-over-rdp'; Keys '{ESC}'; Start-Sleep 2; Shot '16-rdp-back'
  Do-Click 'Консоль' 2; Start-Sleep 2; Shot '17-ssh-tab'; Do-Click 'Сервер 1' 2; Start-Sleep 2; Shot '18-rdp-tab' }
Try-Step 'tabs' {
  $before = (Select-String $log -Pattern 'tab drag: end').Count
  $tabs = (Root).FindAll([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::ControlTypeProperty), ([System.Windows.Automation.ControlType]::TabItem)))
  $t = @($tabs | ForEach-Object { $_.Current.BoundingRectangle } | Sort-Object X); Write-Host "     $($t.Count) tabs"
  [Mouse]::Drag([int]($t[0].X + 60), [int]($t[0].Y + 16), [int]($t[2].X + $t[2].Width + 14), [int]($t[2].Y + 16)); Start-Sleep 2; Away; Shot '19-tab-dragged'; [Mouse]::Drag([int]($t[2].X + 60), [int]($t[2].Y + 16), [int]($t[0].X + 30), [int]($t[0].Y + 16)); Start-Sleep 2; Away; Shot '19-tab-back'
  Get-Content $log | Select-String 'tab drag' | Select-Object -Last 4 | ForEach-Object { Write-Host "       $_" }
  Check 'a tab dragged after the last one' (Log-Has 'tab now 3 of 3') }
Try-Step 'window' {
  $a = (Root).Current.BoundingRectangle; $edge = (@((Root).FindAll([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::ControlTypeProperty), ([System.Windows.Automation.ControlType]::TabItem))) | ForEach-Object { $_.Current.BoundingRectangle.Right }) | Measure-Object -Maximum).Maximum; [Mouse]::Drag([int]($edge + 22), [int]($a.Y + 15), [int]($edge + 62), [int]($a.Y + 45)); Start-Sleep 1
  $c = (Root).Current.BoundingRectangle; Check "the empty part of the tab bar moves the window ($($c.X - $a.X), $($c.Y - $a.Y))" ($c.X -ne $a.X -and $c.Y -ne $a.Y); Shot '20-moved'
  [Mouse]::Click([int]($c.X + $c.Width - 69), [int]($c.Y + 15), 1); Start-Sleep 2; Shot '21-maximized'; $m = (Root).Current.BoundingRectangle; Check "maximized ($($m.Width)x$($m.Height))" ($m.Width -gt $c.Width)
  [Mouse]::Click([int]($m.X + $m.Width - 69), [int]($m.Y + 20), 1); Start-Sleep 2; Shot '22-restored' }
Try-Step 'tree drag' { $f = At 'Файлы'; $l = At 'Лаборатория'; [Mouse]::Drag((X $f), (Y $f), (X $l), (Y $l)); Start-Sleep 2; Away; Shot '23-tree-dragged'; $w = Seed where 'Файлы'; Write-Host "     $w"; Check 'dropped into the other folder' ("$w" -like '*Лаборатория*') }
Try-Step 'closing' {
  Front; Keys '%{F4}'; Start-Sleep 2; Shot '24-close-question'; Click 'Отмена'
  Do-Click 'Консоль' 2; Start-Sleep 1; Keys '^+w'; Start-Sleep 2; Check 'the ssh tab closed' (Log-Has 'tab closed: SshSessionView'); Shot '25-ssh-closed'
  Check 'nothing unexpected in the log' (-not (Select-String $log -Pattern 'unhandled|xaml resource' -Quiet)) }
Try-Step 'dark' { Stop-App; Seed dark; Copy-Item $log "shots\first.log.txt"; Run-App | Out-Null; Front; Do-Click 'Консоль'; Away; Shot '26-dark'; Keys '^{,}'; Start-Sleep 1; Do-Click 'Внешний вид'; Away; Shot '27-dark-settings'; Keys '{ESC}'; Do-Right 'Консоль'; Shot '28-dark-menu'; Keys '{ESC}' }
Select-String "shots\first.log.txt", $log -Pattern '\[error\]|unhandled|xaml resource' | ForEach-Object { Write-Host "       $($_.Line)" }
Stop-App
Write-Host "$script:bad failed"
exit $script:bad
