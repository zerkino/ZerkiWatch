# tools/smoke-toast.ps1 - the alert notice of ZerkiWatch, used like a person would, on the CI runner (Windows PowerShell 5.1).
# The program is started three times in demo mode with --toast (an example alert two seconds after the start):
#   look   - the notice appears at the bottom right, is photographed, and goes away by itself after a few seconds
#   hover  - while the mouse stays on it, it stays; once the mouse is gone, it goes
#   click  - a left click opens the main window, and the notice goes away
#   right  - a right click only closes the notice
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
$script:fail = 0
function Check([bool]$ok, [string]$text) {
    if ($ok) { Write-Host ('ok    ' + $text) } else { Write-Host ('FAIL  ' + $text); $script:fail++ }
}
$title = 'ZerkiWatch - alert'
$wd = Split-Path -Parent $Exe

function Start-Toast() {
    if (Test-Path $log) { Remove-Item $log -Force }
    if (Test-Path $cfgFile) { Remove-Item $cfgFile -Force }
    $script:p = Start-Process -FilePath $Exe -ArgumentList @('--demo', '--toast', '--tray', '--quit-on-close', '--lang', $Lang) -WorkingDirectory $wd -PassThru
}

# waits until the notice is on the screen (or $seconds have passed)
function Wait-Toast([int]$seconds) {
    $until = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $until) {
        $t = Find-ZwWindow $script:p.Id $title
        if ($t -ne $null) { return $t }
        Start-Sleep -Milliseconds 300
    }
    return $null
}

function Stop-Toast() {
    if (-not $script:p.HasExited) {
        $main = Find-ZwWindow $script:p.Id 'ZerkiWatch' $false
        if ($main -ne $null) { Close-ZwWindow $main } else { [void]$script:p.CloseMainWindow() }
        $until = (Get-Date).AddSeconds(5)
        while (((Get-Date) -lt $until) -and (-not $script:p.HasExited)) { Start-Sleep -Milliseconds 250 }
        if (-not $script:p.HasExited) { $script:p.Kill() }
    }
}

function Show-Log() {
    Write-Host '--- app.log ---'
    if (Test-Path $log) { Get-Content $log -Encoding UTF8 | ForEach-Object { Write-Host $_ } } else { Write-Host '(no app.log)' }
    Write-Host '---'
}

# ---- look: appears, is photographed, goes away by itself
Write-Host '=== look ==='
Start-Toast
$t = Wait-Toast 12
Check ($t -ne $null) 'the alert notice appears'
if ($t -ne $null) {
    Write-Host ('notice at ' + $t.Left + ',' + $t.Top + ' size ' + $t.Width + 'x' + $t.Height)
    $screen = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
    Check (($t.Left + $t.Width) -le $screen.Right -and ($t.Top + $t.Height) -le $screen.Bottom) 'it is inside the screen, above the taskbar'
    Check (($screen.Right - ($t.Left + $t.Width)) -lt 40 -and ($screen.Bottom - ($t.Top + $t.Height)) -lt 40) 'it is at the bottom right'
    Start-Sleep -Milliseconds 800
    Write-ZwShot 'toast' $script:p.Id $title 3 10
    Check ((Find-ZwWindow $script:p.Id 'ZerkiWatch') -eq $null) 'it does not bring up the main window by itself'
    $until = (Get-Date).AddSeconds(14)
    while (((Get-Date) -lt $until) -and ((Find-ZwWindow $script:p.Id $title) -ne $null)) { Start-Sleep -Milliseconds 500 }
    Check ((Find-ZwWindow $script:p.Id $title) -eq $null) 'it goes away by itself after a few seconds'
}
Show-Log
Stop-Toast

# ---- hover: stays while the mouse is on it
Write-Host '=== hover ==='
Start-Toast
$t = Wait-Toast 12
Check ($t -ne $null) 'the alert notice appears (hover)'
if ($t -ne $null) {
    [ZwInput]::Glide($t.Left + [int]($t.Width / 2) - 40, $t.Top - 120)
    [ZwInput]::Glide($t.Left + [int]($t.Width / 2), $t.Top + [int]($t.Height / 2))
    Start-Sleep -Seconds 11
    Check ((Find-ZwWindow $script:p.Id $title) -ne $null) 'it stays while the mouse is on it (longer than its few seconds)'
    [ZwInput]::Glide($t.Left + 100, $t.Top - 200)
    $until = (Get-Date).AddSeconds(9)
    while (((Get-Date) -lt $until) -and ((Find-ZwWindow $script:p.Id $title) -ne $null)) { Start-Sleep -Milliseconds 500 }
    Check ((Find-ZwWindow $script:p.Id $title) -eq $null) 'it goes away a few seconds after the mouse has left'
}
Stop-Toast

# ---- click: opens the main window
Write-Host '=== click ==='
Start-Toast
$t = Wait-Toast 12
Check ($t -ne $null) 'the alert notice appears (click)'
if ($t -ne $null) {
    $fg = [ZwInput]::GetForegroundWindow()
    [ZwInput]::Click($t.Left + [int]($t.Width / 2), $t.Top + [int]($t.Height / 2))
    Start-Sleep -Seconds 3
    Check ((Find-ZwWindow $script:p.Id 'ZerkiWatch') -ne $null) 'a click on the notice opens the main window'
    Check ((Find-ZwWindow $script:p.Id $title) -eq $null) 'and the notice goes away'
}
Stop-Toast

# ---- right click: only closes it
Write-Host '=== right click ==='
Start-Toast
$t = Wait-Toast 12
Check ($t -ne $null) 'the alert notice appears (right click)'
if ($t -ne $null) {
    $fg = [ZwInput]::GetForegroundWindow()
    [ZwInput]::RightClick($t.Left + [int]($t.Width / 2), $t.Top + [int]($t.Height / 2))
    Start-Sleep -Seconds 2
    Check ((Find-ZwWindow $script:p.Id $title) -eq $null) 'a right click closes the notice'
    Check ((Find-ZwWindow $script:p.Id 'ZerkiWatch') -eq $null) 'and does not open the main window'
    Check ([ZwInput]::GetForegroundWindow() -eq $fg) 'the focus did not move'
}
Show-Log
Stop-Toast
if (Test-Path $cfgFile) { Remove-Item $cfgFile -Force }
if ($script:fail -gt 0) { Write-Host ('TOAST TEST FAILED: ' + $script:fail); exit 1 }
Write-Host 'TOAST TEST OK'
