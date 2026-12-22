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
Check 'the settings button is in Russian' ($null -ne (Root).FindFirst([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::NameProperty), ([string]::Join('', [char[]](0x041D,0x0430,0x0441,0x0442,0x0440,0x043E,0x0439,0x043A,0x0438)))))) 
[IO.File]::WriteAllText($vault, 'damaged')
Stop-App
[IO.File]::WriteAllText($vault, ([IO.File]::ReadAllText($b[0].FullName)))

Write-Host '--- 4: a network backup folder that does not answer'
[IO.File]::WriteAllText("$env:APPDATA\Orkestro\WinUI\backup-folder", '\\192.0.2.1\backups\Orkestro')
$w = [Diagnostics.Stopwatch]::StartNew(); try { [IO.Directory]::CreateDirectory('\\192.0.2.1\backups\Orkestro') | Out-Null } catch { }; Write-Host "     Windows itself waits $([int]$w.Elapsed.TotalSeconds) s for it"
Run-App | Out-Null; Write-Host "     window after $startMs ms"; Shot '6-no-network'
Check 'the window is there at once' ($startMs -lt 8000)
Start-Sleep 6
Check 'the default folder is used' (Select-String $log -Pattern 'does not answer' -Quiet)
Get-Content $log | Write-Host
Stop-App
exit $script:bad
