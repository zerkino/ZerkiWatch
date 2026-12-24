# tools/smoke-hotkey.ps1 - the keyboard shortcut of ZerkiWatch, used like a person would, on the CI runner (Windows PowerShell 5.1).
# The program is started in demo mode (a fake firewall: nothing is really cut) and the keys are pressed with the same system call as a real keyboard (keybd_event):
#   usual  - Ctrl+Alt+N cuts Internet, a second press restores it
#   other  - with HotkeyCombo=CtrlShiftF9 in config.txt, Ctrl+Alt+N does nothing and Ctrl+Shift+F9 cuts
#   off    - with Hotkey=0 in config.txt nothing is registered and nothing happens
#   taken  - another program (this script) already holds Ctrl+Alt+N: the program says so (log + screenshot of the Settings tab) and does not cut anything
# What the program did is read in its log (app.log). Prints ok / FAIL lines and a screenshot (lines "ZWSHOT <name> <n> <data>"). Exit 1 when one check fails.
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [string]$Lang = 'fr'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'zw-common.ps1')
. (Join-Path $PSScriptRoot 'zw-input.ps1')
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class ZwHotkey {
    [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool UnregisterHotKey(IntPtr hwnd, int id);
}
'@

$cfg = Join-Path $env:APPDATA 'ZerkiWatch'
$log = Join-Path $cfg 'app.log'
$cfgFile = Join-Path $cfg 'config.txt'
$script:fail = 0
function Check([bool]$ok, [string]$text) {
    if ($ok) { Write-Host ('ok    ' + $text) } else { Write-Host ('FAIL  ' + $text); $script:fail++ }
}
$wd = Split-Path -Parent $Exe

# keys of the modifiers and of the shortcuts: Ctrl, Alt, Shift; N, F9
$ctrlAlt = [byte[]]@(0x11, 0x12)
$ctrlShift = [byte[]]@(0x11, 0x10)
$keyN = [byte]0x4E
$keyF9 = [byte]0x78

function Start-App([string]$config, [string[]]$extra) {
    if (Test-Path $log) { Remove-Item $log -Force }
    if (Test-Path $cfgFile) { Remove-Item $cfgFile -Force }
    if ($config -ne '') {
        New-Item -ItemType Directory -Force -Path $cfg | Out-Null
        [IO.File]::WriteAllText($cfgFile, (($config -split ';') -join "`r`n") + "`r`n")
    }
    $argv = @('--demo', '--no-bar', '--quit-on-close', '--lang', $Lang) + $extra
    $script:p = Start-Process -FilePath $Exe -ArgumentList $argv -WorkingDirectory $wd -PassThru
}

# how many lines of the log of the program match
function Log-Count([string]$pattern) {
    $n = 0
    if (Test-Path $log) {
        try { $n = @(Get-Content $log -Encoding UTF8 | Where-Object { $_ -match $pattern }).Count }
        catch { $n = 0 }
    }
    return [int]$n
}

# waits until the log has a line that matches (or $seconds have passed)
function Wait-Log([string]$pattern, [int]$seconds) {
    $until = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $until) {
        if ((Log-Count $pattern) -ge 1) { return $true }
        Start-Sleep -Milliseconds 300
    }
    return $false
}

function Show-Log() {
    Write-Host '--- app.log ---'
    if (Test-Path $log) { Get-Content $log -Encoding UTF8 | ForEach-Object { Write-Host $_ } } else { Write-Host '(no app.log)' }
    Write-Host '---'
}

# like the cross of the main window (it may be hidden near the clock); the exit code must be 0
function Stop-App() {
    if ($script:p.HasExited) { Check $false ('the program stopped by itself, exit code ' + $script:p.ExitCode); return }
    $main = Find-ZwWindow $script:p.Id 'ZerkiWatch' $false
    if ($main -ne $null) { Close-ZwWindow $main } else { [void]$script:p.CloseMainWindow() }
    $until = (Get-Date).AddSeconds(8)
    while (((Get-Date) -lt $until) -and (-not $script:p.HasExited)) { Start-Sleep -Milliseconds 250 }
    if (-not $script:p.HasExited) { Check $false 'the program ends when its window is closed (--quit-on-close)'; $script:p.Kill(); return }
    Check ($script:p.ExitCode -eq 0) ('the program ends cleanly (exit code ' + $script:p.ExitCode + ')')
}

# ---- usual: Ctrl+Alt+N cuts, a second press restores
Write-Host '=== usual ==='
Start-App '' @('--tray')
Check (Wait-Log 'shortcut Ctrl\+Alt\+N: ready' 25) 'the program registers Ctrl+Alt+N'
Start-Sleep -Seconds 2
[ZwInput]::Chord($ctrlAlt, $keyN)
Check (Wait-Log 'shortcut Ctrl\+Alt\+N: cut' 10) 'the first press cuts Internet'
Check (Wait-Log 'mode Local' 10) 'and the firewall goes to the local mode'
Start-Sleep -Seconds 3   # the change and the two tests are over (a press while they run is answered "wait")
[ZwInput]::Chord($ctrlAlt, $keyN)
Check (Wait-Log 'shortcut Ctrl\+Alt\+N: restore' 10) 'the second press restores Internet'
Check (Wait-Log 'mode Internet' 10) 'and the firewall comes back'
Show-Log
Stop-App

# ---- other: the combination chosen in config.txt (the same names as the PowerShell version)
Write-Host '=== other combination ==='
Start-App 'HotkeyCombo=CtrlShiftF9' @('--tray')
Check (Wait-Log 'shortcut Ctrl\+Shift\+F9: ready' 25) 'the program registers Ctrl+Shift+F9'
Start-Sleep -Seconds 2
[ZwInput]::Chord($ctrlAlt, $keyN)
Start-Sleep -Seconds 2
Check ((Log-Count 'shortcut .*: (cut|restore)') -eq 0) 'Ctrl+Alt+N does nothing any more'
[ZwInput]::Chord($ctrlShift, $keyF9)
Check (Wait-Log 'shortcut Ctrl\+Shift\+F9: cut' 10) 'Ctrl+Shift+F9 cuts Internet'
Show-Log
Stop-App

# ---- off: Hotkey=0
Write-Host '=== switched off ==='
Start-App 'Hotkey=0' @('--tray')
Check (Wait-Log 'shortcut: off' 25) 'the program registers no shortcut'
Start-Sleep -Seconds 2
[ZwInput]::Chord($ctrlAlt, $keyN)
Start-Sleep -Seconds 2
Check ((Log-Count 'shortcut .*: (cut|restore)') -eq 0) 'pressing Ctrl+Alt+N does nothing'
Show-Log
Stop-App

# ---- taken: another program holds the combination (this script plays that program, with the very same flags)
Write-Host '=== taken by another program ==='
$held = [ZwHotkey]::RegisterHotKey([IntPtr]::Zero, 77, 0x4003, 0x4E)
Check $held 'the test holds Ctrl+Alt+N itself (it plays the other program)'
if ($held) {
    try {
        Start-App '' @('--tab', 'settings', '--scroll', '3000')
        Check (Wait-Log 'shortcut Ctrl\+Alt\+N: NOT registered' 25) 'the program notices that the combination is taken'
        $until = (Get-Date).AddSeconds(15)
        while (((Get-Date) -lt $until) -and ((Find-ZwWindow $script:p.Id 'ZerkiWatch') -eq $null)) { Start-Sleep -Milliseconds 300 }
        Start-Sleep -Seconds 3
        Write-ZwShot 'hotkey-taken' $script:p.Id 'ZerkiWatch' 1 0
        [ZwInput]::Chord($ctrlAlt, $keyN)
        Start-Sleep -Seconds 2
        Check ((Log-Count 'shortcut Ctrl\+Alt\+N: (cut|restore)') -eq 0) 'pressing it does nothing in the program (it is the other program that gets it)'
        Show-Log
        Stop-App
    }
    finally {
        [void][ZwHotkey]::UnregisterHotKey([IntPtr]::Zero, 77)
    }
}

if (Test-Path $cfgFile) { Remove-Item $cfgFile -Force }
if ($script:fail -gt 0) { Write-Host ('HOTKEY TEST FAILED: ' + $script:fail); exit 1 }
Write-Host 'HOTKEY TEST OK'
