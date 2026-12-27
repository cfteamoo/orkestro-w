# The desktop of a made-up server: red tiles with text for tester, green ones for tester2.
if ($env:USERNAME -notlike 'tester*') { exit }
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
function Colour { try { (Get-Content C:\colour.txt -ErrorAction Stop).Trim() } catch { 'red' } }
$script:shown = ''
$f = New-Object System.Windows.Forms.Form; $f.FormBorderStyle = 'None'; $f.TopMost = $true; $f.StartPosition = 'Manual'; $f.ShowInTaskbar = $false
$draw = {
  $script:shown = Colour; $green = $script:shown -eq 'green'
  $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds; $f.Bounds = $b
  $m = New-Object System.Drawing.Bitmap $b.Width, $b.Height; $g = [System.Drawing.Graphics]::FromImage($m); $r = New-Object Random ($(if ($green) { 7 } else { 3 }))
  for ($y = 0; $y -lt $b.Height; $y += 32) { for ($x = 0; $x -lt $b.Width; $x += 48) {
    $v = $r.Next(130, 256); $c = if ($green) { [System.Drawing.Color]::FromArgb(0, $v, 0) } else { [System.Drawing.Color]::FromArgb($v, 0, 0) }
    $s = New-Object System.Drawing.SolidBrush $c; $g.FillRectangle($s, $x, $y, 48, 32)
    $t = if ($green) { [System.Drawing.Brushes]::DarkGreen } else { [System.Drawing.Brushes]::DarkRed }
    $g.DrawString([string]$r.Next(10000, 99999), $f.Font, $t, $x + 4, $y + 8) } }
  $f.BackgroundImage = $m }
$timer = New-Object System.Windows.Forms.Timer; $timer.Interval = 250; $timer.Add_Tick({ if ((Colour) -ne $script:shown) { . $draw } }); $timer.Start()
$f.Add_Shown($draw); [Microsoft.Win32.SystemEvents]::add_DisplaySettingsChanged($draw)
[System.Windows.Forms.Application]::Run($f)
