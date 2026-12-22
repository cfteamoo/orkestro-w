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

Write-Host '--- 1: a new installation, for a file and a backup'
$old = "$env:TEMP\Orkestro\Files\old\a"; New-Item -ItemType Directory -Force $old | Out-Null
Set-Content "$old\secret.txt" 'x'; (Get-Item "$old\secret.txt").LastWriteTime = (Get-Date).AddDays(-3)
$new = "$env:TEMP\Orkestro\Files\new\a"; New-Item -ItemType Directory -Force $new | Out-Null; Set-Content "$new\today.txt" 'x'
Run-App | Out-Null; Write-Host "     window after $startMs ms"; Stop-App
Get-ChildItem $docs -Recurse | ForEach-Object { Write-Host "     $($_.FullName.Substring($docs.Length))" }
Check 'a temporary file of 3 days ago is gone, a new one stays' (-not (Test-Path "$old\secret.txt") -and (Test-Path "$new\today.txt"))
Check 'a file and a backup are there' ((Test-Path $vault) -and (Get-ChildItem "$docs\Backups\*.orkestro").Count -ge 1)

Write-Host '--- 2: a damaged file, restored from the list'
$text = [IO.File]::ReadAllText($vault)
[IO.File]::WriteAllText($vault, $text.Substring(0, [int]($text.Length / 2)))
Run-App | Out-Null; Shot '1-error'
Click 'Restore from a backup…'; Shot '2-choose'
Click 'Restore'; Shot '3-restored'
Click 'OK'; Start-Sleep 2; Shot '4-open'
$back = [IO.File]::ReadAllText($vault)
Check 'the file is whole again' ($null -ne ($back | ConvertFrom-Json).sentinel)
$kept = Get-ChildItem "$docs\Connections-damaged-*.orkestro"
Check "the damaged file is kept ($($kept.Name))" ($kept.Count -eq 1)
Check 'open without a password' (Select-String $log -Pattern 'remembered key Opened|remembered key DefaultPassword' -Quiet)
Check 'no errors in the log' (-not (Select-String $log -Pattern '\[error\]' -Quiet))
Get-Content $log | Write-Host
Stop-App

Write-Host '--- 3: the backup is in Russian: the program starts again in Russian'
$b = Get-ChildItem "$docs\Backups\*.orkestro" | Sort-Object Name -Descending
foreach ($f in $b) { $j = [IO.File]::ReadAllText($f.FullName) | ConvertFrom-Json; $j.settings | Add-Member -Force language 'ru'; [IO.File]::WriteAllText($f.FullName, ($j | ConvertTo-Json -Depth 30)) }
[IO.File]::WriteAllText($vault, 'damaged')
Run-App | Out-Null
Click 'Restore from a backup…'; Click 'Restore'; Click 'OK'; Start-Sleep 6
Shot '5-russian'
Check 'started again' ((Select-String $log -Pattern 'start 1.16' | Measure-Object).Count -eq 2)
Check 'the window is in Russian' (Seen 'Подключений пока нет')
[IO.File]::WriteAllText($vault, 'damaged')
Stop-App
[IO.File]::WriteAllText($vault, ([IO.File]::ReadAllText($b[0].FullName)))

Write-Host '--- 4: a network backup folder that does not answer'
[IO.File]::WriteAllText("$env:APPDATA\Orkestro\WinUI\backup-folder", '\\198.51.100.7\backups\Orkestro')
$w = [Diagnostics.Stopwatch]::StartNew(); try { [IO.Directory]::CreateDirectory('\\192.0.2.1\backups\Orkestro') | Out-Null } catch { }; Write-Host "     Windows itself waits $([int]$w.Elapsed.TotalSeconds) s for it"
Run-App | Out-Null; Write-Host "     window after $startMs ms"; Shot '6-no-network'
Check 'the window is there at once' ($startMs -lt 8000)
Start-Sleep 6
Check 'the default folder is used' (Select-String $log -Pattern "doesn't answer" -Quiet)
Get-Content $log | Write-Host
Stop-App

Write-Host '--- 5: files over FTP: editing and closing'
Remove-Item "$env:APPDATA\Orkestro\WinUI\backup-folder"
$site = 'C:\ftpsite'; New-Item -ItemType Directory -Force $site | Out-Null
[IO.File]::WriteAllText("$site\server.conf", 'v1'); [IO.File]::WriteAllBytes("$site\big.bin", (New-Object byte[] 30000000))
function Start-Ftp { $script:ftp = Start-Process python -ArgumentList 'check\ftp.py', $site -PassThru -WindowStyle Hidden; Start-Sleep 2 }
function OnServer { try { [IO.File]::ReadAllText("$site\server.conf") } catch { '' } }
& dotnet run --project check/seed/seed.csproj -c Release
Start-Ftp
Run-App | Out-Null
DoubleClick 'Files test'
Check 'the folder is listed' (Seen 'server.conf')
DoubleClick 'server.conf'; Start-Sleep 3; Shot '7-files'
$local = (Get-ChildItem "$env:TEMP\Orkestro\Files" -Recurse -Filter server.conf | Select-Object -First 1).FullName
Write-Host "     $local"
Check 'the editor runs' ($null -ne (Get-Process notepad -ErrorAction SilentlyContinue))
Start-Sleep 2; Check 'what was downloaded is not sent back' (-not (Select-String $log -Pattern 'an edited file saved' -Quiet))
[IO.File]::WriteAllText($local, 'v2'); Wait-For 'a save reaches the server' 10 { (OnServer) -eq 'v2' }
[IO.File]::WriteAllText($local, 'v3'); Start-Sleep -Milliseconds 850; [IO.File]::WriteAllText($local, 'v4!'); Wait-For 'two quick saves: the last one is there' 10 { (OnServer) -eq 'v4!' }
Start-Sleep 2; Check 'and stays' ((OnServer) -eq 'v4!')
Stop-Process $ftp -Force; Start-Sleep 1
DoubleClick 'server.conf'; Start-Sleep 8; Shot '8-failed'
Check 'a second download that failed leaves the file here' ((Test-Path $local) -and [IO.File]::ReadAllText($local) -eq 'v4!')
Start-Ftp
[IO.File]::WriteAllText($local, 'v5 after it'); Start-Sleep 6
if ((OnServer) -ne 'v5 after it') { Write-Host '     not yet, saved again'; [IO.File]::WriteAllText($local, 'v5 after it.') }
Wait-For 'a save after the failed download reaches the server' 20 { (OnServer) -like 'v5 after it*' }
Shot '9-after'
function Close-Tab { [Mouse]::SetForegroundWindow((Get-Process Orkestro | Select-Object -First 1).MainWindowHandle) | Out-Null; Start-Sleep -Milliseconds 300; [System.Windows.Forms.SendKeys]::SendWait('^+w'); Start-Sleep 2 }
Close-Tab; Shot '10-question-editor'
Check 'closing asks: open in the editor' (Seen 'Открыто в редакторе: server.conf')
Click 'Отмена'
Check 'the tab stays' (Seen 'server.conf')
Get-Process notepad -ErrorAction SilentlyContinue | Stop-Process -Force
Click 'Переподключить'; Start-Sleep 3
DoubleClick 'big.bin'; Start-Sleep 2
Close-Tab; Shot '11-question-transfer'
Check 'closing asks: a transfer under way' (Seen 'Идут передачи: 1')
Click 'Закрыть'; Start-Sleep 4; Shot '12-closed'
Check 'the temporary files went with the tab' ((Get-ChildItem "$env:TEMP\Orkestro\Files" -Recurse -File | Where-Object { $_.Name -ne 'today.txt' } | Measure-Object).Count -eq 0)
Get-Content $log | Select-Object -Last 45 | Write-Host
Stop-App
exit $script:bad
