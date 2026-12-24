# tools/smoke-bar.ps1 - uses the floating bar of ZerkiWatch like a person would, on the CI runner (Windows PowerShell 5.1):
# hover (tooltip), right-click (menu), click on INTERNET, drag with snapping to the edge, Ctrl + wheel, double click.
# The mouse and the keyboard are driven with the same calls as a real mouse (SetCursorPos, mouse_event), the application runs in demo mode.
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
function Bar() { return (Find-ZwWindow $p.Id 'ZerkiWatch - bar') }

$wd = Split-Path -Parent $Exe
$p = Start-Process -FilePath $Exe -ArgumentList @('--demo', '--bar', '--tray', '--quit-on-close', '--lang', $Lang) -WorkingDirectory $wd -PassThru
Start-Sleep -Seconds 8
$bar = Bar
if ($bar -eq $null) {
    Write-Host 'FAIL  the bar is not on the screen'
    Write-ZwWindows $p.Id
    if (-not $p.HasExited) { $p.Kill() }
    exit 1
}
Write-Host ('bar at ' + $bar.Left + ',' + $bar.Top + ' size ' + $bar.Width + 'x' + $bar.Height)
$y = $bar.Top + [int]($bar.Height / 2)
$xMode = $bar.Left + 40
$xDl = $bar.Left + 200
$xGauge = $bar.Left + 520

# 0. no frame: the whole window must be the client area (a title bar or a border would take pixels of the content)
function ReadLog() {
    try {
        $fs = [System.IO.File]::Open($log, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
        $sr = New-Object System.IO.StreamReader($fs)
        $text = $sr.ReadToEnd()
        $sr.Close()
        return $text
    } catch { return '' }
}
$text = ReadLog
if ($text -match 'floating window state: ZerkiWatch - bar .*?window=(\d+)x(\d+) client=(\d+)x(\d+)') {
    Write-Host ('window ' + $Matches[1] + 'x' + $Matches[2] + ', client ' + $Matches[3] + 'x' + $Matches[4])
    Check (($Matches[1] -eq $Matches[3]) -and ($Matches[2] -eq $Matches[4])) 'no frame around the bar: the window and its client area have the same size'
} else {
    Check $false 'the log tells the size of the window and of its client area'
}
if ($text -match 'floating window state: ZerkiWatch - bar (style=\S+ exstyle=\S+)') { Write-Host ('styles of the bar: ' + $Matches[1]) }

# 1. hover (before any click): the pointer glides onto one part of each kind (RAM gauge, download, mode) like a hand, tooltip and lit part photographed close up
[ZwInput]::Glide($xGauge - 30, $y)
[ZwInput]::Glide($xGauge, $y + 1)
Start-Sleep -Seconds 2
Write-ZwShot 'bar-tip-ram' $p.Id 'ZerkiWatch - bar' 2 60
[ZwInput]::Glide($xDl - 30, $y)
[ZwInput]::Glide($xDl, $y + 1)
Start-Sleep -Seconds 2
Write-ZwShot 'bar-tip-dl' $p.Id 'ZerkiWatch - bar' 2 60
[ZwInput]::Glide($xMode - 20, $y)
[ZwInput]::Glide($xMode, $y + 1)
Start-Sleep -Seconds 2
Write-ZwShot 'bar-tip-mode' $p.Id 'ZerkiWatch - bar' 2 60

# 2. right click: menu (the focus must come back to where it was when the menu is closed)
$fg = [ZwInput]::GetForegroundWindow()
Write-Host ('foreground window before: ' + $fg)
[ZwInput]::RightClick($xGauge, $y)
Start-Sleep -Seconds 2
Write-ZwShot 'bar-menu' $p.Id '*'
[ZwInput]::Key(0x1B)   # Escape closes the menu
Start-Sleep -Seconds 1
Check ($p.HasExited -eq $false) 'the application is still running after the menu'
$fgAfter = [ZwInput]::GetForegroundWindow()
Check ($fgAfter -eq $fg) ('the focus is where it was after the menu (' + $fg + ' then ' + $fgAfter + ')')

# 3. click on INTERNET: cut, then restore
[ZwInput]::Click($xMode, $y)
Start-Sleep -Seconds 3
Write-ZwShot 'bar-local' $p.Id 'ZerkiWatch - bar' 2 8
Check ([ZwInput]::GetForegroundWindow() -eq $fg) 'a click on the bar does not take the focus'
[ZwInput]::Click($xMode, $y)
Start-Sleep -Seconds 3
Write-ZwShot 'bar-internet' $p.Id 'ZerkiWatch - bar' 2 8

# 4. drag up (the bar follows the mouse), then to the left edge (it sticks to it)
$b0 = Bar
[ZwInput]::Drag($xGauge, $y, -20, -200)
Start-Sleep -Seconds 1
$b1 = Bar
Write-Host ('after the first drag: ' + $b1.Left + ',' + $b1.Top)
Check (($b0.Top - $b1.Top) -ge 150) 'the bar follows the mouse when it is dragged'
$dx = -($b1.Left - 6)
[ZwInput]::Drag($b1.Left + 520, $b1.Top + [int]($b1.Height / 2), $dx, 0)
Start-Sleep -Seconds 1
$b2 = Bar
Write-Host ('after the second drag: ' + $b2.Left + ',' + $b2.Top)
Check ($b2.Left -eq 0) 'the bar sticks to the left edge of the screen'
Write-ZwShot 'bar-dragged' $p.Id '*'

# 5. Ctrl + wheel: bigger, then smaller
$w0 = $b2.Width
[ZwInput]::CtrlWheel($b2.Left + 300, $b2.Top + [int]($b2.Height / 2), 4)
Start-Sleep -Seconds 1
$b3 = Bar
Write-Host ('after Ctrl + wheel up: ' + $b3.Width + 'x' + $b3.Height + ' (was ' + $w0 + ')')
Check (($b3.Width -gt ($w0 * 1.12)) -and ($b3.Width -lt ($w0 * 1.3))) 'Ctrl + wheel up makes the bar bigger'
[ZwInput]::CtrlWheel($b3.Left + 300, $b3.Top + [int]($b3.Height / 2), -4)
Start-Sleep -Seconds 1
$b4 = Bar
Write-Host ('after Ctrl + wheel down: ' + $b4.Width + 'x' + $b4.Height)
Check ([Math]::Abs($b4.Width - $w0) -le 4) 'Ctrl + wheel down brings it back'

# 6. double click (not on INTERNET): the main window opens
Check ((Find-ZwWindow $p.Id 'ZerkiWatch') -eq $null) 'the main window is not shown yet'
[ZwInput]::DoubleClick($b4.Left + 200, $b4.Top + [int]($b4.Height / 2))
Start-Sleep -Seconds 3
Check ((Find-ZwWindow $p.Id 'ZerkiWatch') -ne $null) 'a double click on the bar opens the main window'

Write-Host '--- app.log ---'
if (Test-Path $log) { Get-Content $log -Encoding UTF8 | ForEach-Object { Write-Host $_ } } else { Write-Host '(no app.log)' }
Write-Host '---'

if (-not $p.HasExited) {
    $main = Find-ZwWindow $p.Id 'ZerkiWatch' $false
    if ($main -ne $null) { Close-ZwWindow $main } else { [void]$p.CloseMainWindow() }
    $until = (Get-Date).AddSeconds(6)
    while (((Get-Date) -lt $until) -and (-not $p.HasExited)) { Start-Sleep -Milliseconds 250 }
    Check $p.HasExited 'the application ends when its main window is closed (--quit-on-close), bar included'
    if ($p.HasExited) { Check ($p.ExitCode -eq 0) 'and it ends cleanly (exit code 0)' }
    if (-not $p.HasExited) { $p.Kill() }
}
if (Test-Path $cfgFile) { Remove-Item $cfgFile -Force }
if ($script:fail -gt 0) { Write-Host ('BAR TEST FAILED: ' + $script:fail); exit 1 }
Write-Host 'BAR TEST OK'
