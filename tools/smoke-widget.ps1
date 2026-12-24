# tools/smoke-widget.ps1 - uses the desktop widget of ZerkiWatch like a person would, on the CI runner (Windows PowerShell 5.1):
# click on the dial (cuts, then restores Internet), hover (tooltips), right-click (menu), drag with snapping to the edge,
# Ctrl + wheel, double click on a box (opens the main window).
# The mouse and the keyboard are driven with the same calls as a real mouse (tools/zw-input.ps1), the application runs in demo mode.
# Prints ok / FAIL lines and screenshots (lines "ZWSHOT <name> <n> <data>"). Exit 1 when one check fails.
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [string]$Lang = 'fr'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'zw-common.ps1')
. (Join-Path $PSScriptRoot 'zw-input.ps1')

$cfg = Join-Path $env:APPDATA 'ZerkiWatch'
$log = Join-Path $cfg 'app.log'
$cfgFile = Join-Path $cfg 'config.txt'
if (Test-Path $log) { Remove-Item $log -Force }
if (Test-Path $cfgFile) { Remove-Item $cfgFile -Force }
$script:fail = 0
function Check([bool]$ok, [string]$text) {
    if ($ok) { Write-Host ('ok    ' + $text) } else { Write-Host ('FAIL  ' + $text); $script:fail++ }
}
function Widget() { return (Find-ZwWindow $p.Id 'ZerkiWatch - widget') }
function ReadLog() {
    try {
        $fs = [System.IO.File]::Open($log, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
        $sr = New-Object System.IO.StreamReader($fs)
        $text = $sr.ReadToEnd()
        $sr.Close()
        return $text
    } catch { return '' }
}
function Count([string]$pattern) { return [regex]::Matches((ReadLog), $pattern).Count }

$wd = Split-Path -Parent $Exe
$p = Start-Process -FilePath $Exe -ArgumentList @('--demo', '--widget', '--tray', '--quit-on-close', '--lang', $Lang) -WorkingDirectory $wd -PassThru
Start-Sleep -Seconds 8
$w = Widget
if ($w -eq $null) {
    Write-Host 'FAIL  the widget is not on the screen'
    Write-ZwWindows $p.Id
    if (-not $p.HasExited) { $p.Kill() }
    exit 1
}
Write-Host ('widget at ' + $w.Left + ',' + $w.Top + ' size ' + $w.Width + 'x' + $w.Height)

# where things are, in pixels: the widget is 230 layout units wide, the dial is 132 wide with its center 83 units under the top,
# the four boxes fill what is left (17 units of border and margin all around, 12 units under the dial, 8 between the boxes)
function Spots($win) {
    $f = $win.Width / 230.0
    $h = $win.Height / $f
    $cellH = ($h - 17 - 161 - 8) / 2.0
    return [pscustomobject]@{
        Factor = $f
        DialX = $win.Left + [int](115 * $f); DialY = $win.Top + [int](83 * $f)
        LeftX = $win.Left + [int](64 * $f); RightX = $win.Left + [int](166 * $f)
        TopY = $win.Top + [int]((161 + $cellH / 2) * $f); BottomY = $win.Top + [int]((161 + $cellH + 8 + $cellH / 2) * $f)
    }
}
$s = Spots $w
Write-Host ('dial at ' + $s.DialX + ',' + $s.DialY + ', boxes at x=' + $s.LeftX + '/' + $s.RightX + ' y=' + $s.TopY + '/' + $s.BottomY + ' (factor ' + $s.Factor + ')')

# 0. no frame: the whole window must be the client area
$text = ReadLog
if ($text -match 'floating window state: ZerkiWatch - widget .*?window=(\d+)x(\d+) client=(\d+)x(\d+)') {
    Write-Host ('window ' + $Matches[1] + 'x' + $Matches[2] + ', client ' + $Matches[3] + 'x' + $Matches[4])
    Check (($Matches[1] -eq $Matches[3]) -and ($Matches[2] -eq $Matches[4])) 'no frame around the widget: the window and its client area have the same size'
} else {
    Check $false 'the log tells the size of the window and of its client area'
}

# 1. click on the dial: Internet is cut (LOCAL, all red), a second click restores it
$fg = [ZwInput]::GetForegroundWindow()
Write-Host ('foreground window before: ' + $fg)
$cut0 = Count '(?m)mode: LOCAL \(Internet cut\)\s*$'
[ZwInput]::Click($s.DialX, $s.DialY)
Start-Sleep -Seconds 3
Write-ZwShot 'widget-local' $p.Id 'ZerkiWatch - widget' 2 8
Check ((Count '(?m)mode: LOCAL \(Internet cut\)\s*$') -gt $cut0) 'a click on the dial cuts Internet (the log says LOCAL)'
Check ([ZwInput]::GetForegroundWindow() -eq $fg) 'a click on the widget does not take the focus'
$back0 = Count '(?m)mode: INTERNET\s*$'
[ZwInput]::Click($s.DialX, $s.DialY)
Start-Sleep -Seconds 3
Write-ZwShot 'widget-internet' $p.Id 'ZerkiWatch - widget' 2 8
Check ((Count '(?m)mode: INTERNET\s*$') -gt $back0) 'a second click on the dial restores Internet (the log says INTERNET)'

# 2. hover: the pointer glides from one part to the next like a hand (tooltip + lit box), photographed with some desktop around (the tooltip is a window of its own)
[ZwInput]::Glide($s.DialX - 30, $s.DialY)
[ZwInput]::Glide($s.DialX, $s.DialY + 1)
Start-Sleep -Seconds 2
Write-ZwShot 'widget-tip-dial' $p.Id 'ZerkiWatch - widget' 1 130
[ZwInput]::Glide($s.LeftX - 20, $s.TopY)
[ZwInput]::Glide($s.LeftX, $s.TopY + 1)
Start-Sleep -Seconds 2
Write-ZwShot 'widget-tip-dl' $p.Id 'ZerkiWatch - widget' 1 130
[ZwInput]::Glide($s.LeftX - 20, $s.BottomY)
[ZwInput]::Glide($s.LeftX, $s.BottomY + 1)
Start-Sleep -Seconds 2
Write-ZwShot 'widget-tip-cpu' $p.Id 'ZerkiWatch - widget' 1 130

# 3. right click on a box: menu (the focus must come back to where it was when the menu is closed)
[ZwInput]::RightClick($s.RightX, $s.TopY)
Start-Sleep -Seconds 2
Write-ZwShot 'widget-menu' $p.Id '*'
[ZwInput]::Key(0x1B)   # Escape closes the menu
Start-Sleep -Seconds 1
Check ($p.HasExited -eq $false) 'the application is still running after the menu'
Check ([ZwInput]::GetForegroundWindow() -eq $fg) 'the focus is where it was after the menu'

# 4. drag from the dial (the widget follows the mouse and nothing is cut), then from a box to the left edge (it sticks to it)
$w0 = Widget
$modes = Count '(?m)mode: (LOCAL|INTERNET)'
[ZwInput]::Drag($s.DialX, $s.DialY, -300, 120)
Start-Sleep -Seconds 1
$w1 = Widget
Write-Host ('after the first drag: ' + $w1.Left + ',' + $w1.Top)
Check ((($w0.Left - $w1.Left) -ge 250) -and (($w1.Top - $w0.Top) -ge 90)) 'the widget follows the mouse when it is dragged'
Check ((Count '(?m)mode: (LOCAL|INTERNET)') -eq $modes) 'a drag that starts on the dial does not cut Internet'
$s1 = Spots $w1
[ZwInput]::Drag($s1.LeftX, $s1.BottomY, -($w1.Left - 6), 0)
Start-Sleep -Seconds 1
$w2 = Widget
Write-Host ('after the second drag: ' + $w2.Left + ',' + $w2.Top)
Check ($w2.Left -eq 0) 'the widget sticks to the left edge of the screen'
Write-ZwShot 'widget-dragged' $p.Id '*'

# 5. Ctrl + wheel: bigger, then smaller
$width0 = $w2.Width
$s2 = Spots $w2
[ZwInput]::CtrlWheel($s2.LeftX, $s2.BottomY, 4)
Start-Sleep -Seconds 1
$w3 = Widget
Write-Host ('after Ctrl + wheel up: ' + $w3.Width + 'x' + $w3.Height + ' (was ' + $width0 + ')')
Check (($w3.Width -gt ($width0 * 1.12)) -and ($w3.Width -lt ($width0 * 1.3))) 'Ctrl + wheel up makes the widget bigger'
Write-ZwShot 'widget-bigger' $p.Id 'ZerkiWatch - widget' 1 8
$s3 = Spots $w3
[ZwInput]::CtrlWheel($s3.LeftX, $s3.BottomY, -4)
Start-Sleep -Seconds 1
$w4 = Widget
Write-Host ('after Ctrl + wheel down: ' + $w4.Width + 'x' + $w4.Height)
Check ([Math]::Abs($w4.Width - $width0) -le 4) 'Ctrl + wheel down brings it back'

# 6. double click on a box (not on the dial): the main window opens
Check ((Find-ZwWindow $p.Id 'ZerkiWatch') -eq $null) 'the main window is not shown yet'
$s4 = Spots $w4
[ZwInput]::DoubleClick($s4.RightX, $s4.BottomY)
Start-Sleep -Seconds 3
Check ((Find-ZwWindow $p.Id 'ZerkiWatch') -ne $null) 'a double click on a box of the widget opens the main window'

Write-Host '--- app.log ---'
if (Test-Path $log) { Get-Content $log -Encoding UTF8 | ForEach-Object { Write-Host $_ } } else { Write-Host '(no app.log)' }
Write-Host '---'

if (-not $p.HasExited) {
    $main = Find-ZwWindow $p.Id 'ZerkiWatch' $false
    if ($main -ne $null) { Close-ZwWindow $main } else { [void]$p.CloseMainWindow() }
    $until = (Get-Date).AddSeconds(6)
    while (((Get-Date) -lt $until) -and (-not $p.HasExited)) { Start-Sleep -Milliseconds 250 }
    Check $p.HasExited 'the application ends when its main window is closed (--quit-on-close), widget included'
    if ($p.HasExited) { Check ($p.ExitCode -eq 0) 'and it ends cleanly (exit code 0)' }
    if (-not $p.HasExited) { $p.Kill() }
}
if (Test-Path $cfgFile) { Remove-Item $cfgFile -Force }
if ($script:fail -gt 0) { Write-Host ('WIDGET TEST FAILED: ' + $script:fail); exit 1 }
Write-Host 'WIDGET TEST OK'
