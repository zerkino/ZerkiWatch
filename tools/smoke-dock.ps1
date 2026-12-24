# tools/smoke-dock.ps1 - the floating bar built into the taskbar, used like a person would, on the CI runner (Windows PowerShell 5.1).
#   docked   - config.txt says Dock=1: the bar sits in the taskbar, left of the notification area, as high as the taskbar (less a margin),
#              and neither the mouse (drag) nor Ctrl + wheel change it
#   settings - the switch "Integrate into the taskbar" of the Settings tab (found by its name, through UI Automation, the interface a screen reader uses):
#              off, the bar is free again (its normal size comes back, the size box can be used); on, it goes back into the taskbar
# The position of the taskbar is read from Windows itself (the window Shell_TrayWnd and its notification area), not guessed.
# Prints ok / FAIL lines and screenshots (lines "ZWSHOT <name> <n> <data>"). Exit 1 when one check fails.
param(
    [Parameter(Mandatory = $true)][string]$Exe
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'zw-common.ps1')
. (Join-Path $PSScriptRoot 'zw-input.ps1')
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class ZwTaskbar {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    // left, top, right, bottom of the taskbar, then the left edge of its notification area (-1 when Windows does not tell); null without a taskbar
    public static int[] Info() {
        IntPtr bar = FindWindow("Shell_TrayWnd", null);
        if (bar == IntPtr.Zero) return null;
        RECT r;
        if (!GetWindowRect(bar, out r)) return null;
        int notify = -1;
        RECT t;
        IntPtr tray = FindWindowEx(bar, IntPtr.Zero, "TrayNotifyWnd", null);
        if (tray != IntPtr.Zero && GetWindowRect(tray, out t)) notify = t.Left;
        return new int[] { r.Left, r.Top, r.Right, r.Bottom, notify };
    }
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

function Start-App([string[]]$argv) {
    if (Test-Path $log) { Remove-Item $log -Force }
    New-Item -ItemType Directory -Force -Path $cfg | Out-Null
    Set-Content -Path $cfgFile -Value 'Dock=1' -Encoding ASCII
    $script:p = Start-Process -FilePath $Exe -ArgumentList $argv -WorkingDirectory $wd -PassThru
}

function Log-Count([string]$pattern) {
    $n = 0
    if (Test-Path $log) {
        try { $n = @(Get-Content $log -Encoding UTF8 | Where-Object { $_ -match $pattern }).Count }
        catch { $n = 0 }
    }
    return [int]$n
}

# true when the log has at least $count lines like this one within $seconds
function Wait-Log([string]$pattern, [int]$seconds, [int]$count = 1) {
    $until = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $until) {
        if ((Log-Count $pattern) -ge $count) { return $true }
        Start-Sleep -Milliseconds 300
    }
    return $false
}

function Show-Log() {
    Write-Host '--- app.log ---'
    if (Test-Path $log) { Get-Content $log -Encoding UTF8 | ForEach-Object { Write-Host $_ } } else { Write-Host '(no app.log)' }
    Write-Host '---'
}

function Bar() { return (Find-ZwWindow $script:p.Id 'ZerkiWatch - bar') }

function Wait-Bar([int]$seconds) {
    $until = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $until) {
        $b = Bar
        if ($b -ne $null) { return $b }
        Start-Sleep -Milliseconds 300
    }
    return $null
}

function Describe($bar, $tb) {
    Write-Host ('bar at ' + $bar.Left + ',' + $bar.Top + ' size ' + $bar.Width + 'x' + $bar.Height)
    Write-Host ('taskbar ' + $tb[0] + ',' + $tb[1] + ' to ' + $tb[2] + ',' + $tb[3] + ', notification area from x=' + $tb[4])
}

# the checks of a bar built into the taskbar
function Check-Docked($bar, $tb, [string]$when) {
    $tbHeight = $tb[3] - $tb[1]
    Check (($bar.Top -ge ($tb[1] - 1)) -and (($bar.Top + $bar.Height) -le ($tb[3] + 1))) ($when + ': the bar is inside the taskbar')
    Check ([Math]::Abs($bar.Height - ($tbHeight - 8)) -le 2) ($when + ': the bar is as high as the taskbar less a margin (' + $bar.Height + ' px in ' + $tbHeight + ' px)')
    if ($tb[4] -gt 0) {
        $gap = $tb[4] - ($bar.Left + $bar.Width)
        Check (($gap -ge 0) -and ($gap -le 30)) ($when + ': the bar ends just before the notification area (gap ' + $gap + ' px)')
    }
}

function Stop-App() {
    if ($script:p.HasExited) { Check $false ('the program stopped by itself, exit code ' + $script:p.ExitCode); return }
    $main = Find-ZwWindow $script:p.Id 'ZerkiWatch' $false
    if ($main -ne $null) { Close-ZwWindow $main } else { [void]$script:p.CloseMainWindow() }
    $until = (Get-Date).AddSeconds(8)
    while (((Get-Date) -lt $until) -and (-not $script:p.HasExited)) { Start-Sleep -Milliseconds 250 }
    if (-not $script:p.HasExited) { Check $false 'the program ends when its window is closed (--quit-on-close)'; $script:p.Kill(); return }
    Check ($script:p.ExitCode -eq 0) ('the program ends cleanly (exit code ' + $script:p.ExitCode + ')')
}

# the element of the window with this name (null when there is none after $seconds); the last one when there are several (the label comes before its switch)
function Wait-Ui($root, [string]$name, [int]$seconds) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
    $until = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $until) {
        try {
            $all = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
            if ($all.Count -gt 0) { return $all[$all.Count - 1] }
        } catch { }
        Start-Sleep -Milliseconds 400
    }
    return $null
}

function Dump-Ui($root) {
    Write-Host '--- accessibility tree (first 150 elements) ---'
    try {
        $all = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
        $n = 0
        foreach ($e in $all) {
            $n++
            if ($n -gt 150) { break }
            Write-Host ('  ' + $e.Current.ControlType.ProgrammaticName + ' [' + $e.Current.Name + '] id=' + $e.Current.AutomationId + ' offscreen=' + $e.Current.IsOffscreen)
        }
        Write-Host ('  (' + $all.Count + ' elements)')
    } catch { Write-Host ('  the tree cannot be read: ' + $_) }
    Write-Host '---'
}

function Set-Switch($element, [bool]$on) {
    $toggle = $element.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
    $isOn = ($toggle.Current.ToggleState -eq [System.Windows.Automation.ToggleState]::On)
    if ($isOn -ne $on) { $toggle.Toggle() }
}

$tb = [ZwTaskbar]::Info()
if ($tb -eq $null) {
    Write-Host 'FAIL  Windows does not tell where the taskbar is'
    exit 1
}
Write-Host ('taskbar ' + $tb[0] + ',' + $tb[1] + ' to ' + $tb[2] + ',' + $tb[3] + ', notification area from x=' + $tb[4])

# ---- docked: Dock=1 in the file, the main window stays hidden (tray)
Write-Host '=== docked ==='
Start-App @('--demo', '--bar', '--tray', '--quit-on-close', '--lang', 'en')
Check (Wait-Log 'bar: built into the taskbar' 30) 'the program says that the bar is built into the taskbar'
$bar = Wait-Bar 15
Check ($bar -ne $null) 'the bar is on the screen'
if ($bar -ne $null) {
    Start-Sleep -Seconds 2
    $bar = Bar
    Describe $bar $tb
    Check-Docked $bar $tb 'at the start'
    Write-ZwShot 'dock' $script:p.Id 'ZerkiWatch - bar' 2 30

    # a person tries to pull it away, and to make it bigger
    $x0 = $bar.Left; $y0 = $bar.Top; $w0 = $bar.Width; $h0 = $bar.Height
    $gx = $bar.Left + $bar.Width - 60
    $gy = $bar.Top + [int]($bar.Height / 2)
    [ZwInput]::Drag([int]$gx, [int]$gy, -300, -200)
    Start-Sleep -Milliseconds 800
    $after = Bar
    Check (($after -ne $null) -and ($after.Left -eq $x0) -and ($after.Top -eq $y0)) 'dragged with the mouse, the bar does not move'
    Check ((Log-Count 'drag of ZerkiWatch - bar') -eq 0) 'and the program does not take it for a drag that moved the bar'
    [ZwInput]::CtrlWheel([int]$gx, [int]$gy, 3)
    Start-Sleep -Milliseconds 800
    $after = Bar
    Check (($after -ne $null) -and ($after.Width -eq $w0) -and ($after.Height -eq $h0)) 'Ctrl + wheel does not change the size of the bar'
    Check ((Log-Count 'floating window shown: ZerkiWatch - bar') -eq 1) 'the bar was shown once, in the taskbar (it never jumped)'
}
Show-Log
Stop-App

# ---- settings: the switch of the Settings tab frees the bar and puts it back
Write-Host '=== settings ==='
Start-App @('--demo', '--bar', '--tab', 'settings', '--quit-on-close', '--lang', 'en')
Check (Wait-Log 'bar: built into the taskbar' 30) 'the program says that the bar is built into the taskbar'
$bar = Wait-Bar 15
$main = $null
$until = (Get-Date).AddSeconds(15)
while ((Get-Date) -lt $until -and $main -eq $null) { $main = Find-ZwWindow $script:p.Id 'ZerkiWatch'; if ($main -eq $null) { Start-Sleep -Milliseconds 300 } }
Check ($main -ne $null) 'the main window is on the screen'
if (($bar -ne $null) -and ($main -ne $null)) {
    Start-Sleep -Seconds 2
    $bar = Bar
    $docked = $bar.Height
    Check-Docked $bar $tb 'before'
    $root = [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$main.Handle)
    $dock = Wait-Ui $root 'Integrate into the taskbar' 15
    Check ($dock -ne $null) 'the switch "Integrate into the taskbar" is there for a screen reader'
    $size = Wait-Ui $root 'Bar size' 5
    if ($dock -eq $null) {
        Dump-Ui $root
    } else {
        Write-ZwShot 'dock-settings' $script:p.Id 'ZerkiWatch' 1 0
        if ($size -ne $null) { Check (-not $size.Current.IsEnabled) 'in the taskbar the size box cannot be used (the taskbar decides)' }

        Set-Switch $dock $false
        Check (Wait-Log 'bar: no longer built into the taskbar' 10) 'switched off, the program says that the bar is free again'
        Start-Sleep -Seconds 2
        $free = Bar
        Check ($free -ne $null) 'the bar is still on the screen'
        if ($free -ne $null) {
            Describe $free $tb
            Check ($free.Height -ge ($docked + 3)) ('the bar has its normal size again (' + $free.Height + ' px, it was ' + $docked + ' px in the taskbar)')
        }
        if ($size -ne $null) { Check ($size.Current.IsEnabled) 'the size box can be used again' }
        Write-ZwShot 'dock-free' $script:p.Id 'ZerkiWatch - bar' 2 30

        Set-Switch $dock $true
        Check (Wait-Log 'bar: built into the taskbar' 10 2) 'switched on again, the bar goes back into the taskbar'
        Start-Sleep -Seconds 2
        $back = Bar
        Check ($back -ne $null) 'the bar is on the screen'
        if ($back -ne $null) { Check-Docked $back $tb 'after' }
        Check ((Get-Content $cfgFile -Encoding ASCII | Where-Object { $_ -match '^Dock=1' } | Measure-Object).Count -eq 1) 'the choice is kept in config.txt (Dock=1)'
    }
}
Show-Log
Stop-App

if (Test-Path $cfgFile) { Remove-Item $cfgFile -Force }
if ($script:fail -gt 0) { Write-Host ('DOCK TEST FAILED: ' + $script:fail); exit 1 }
Write-Host 'DOCK TEST OK'
