# tools/smoke-welcome.ps1 - the welcome window of a first start, used like a person would, on the CI runner (Windows PowerShell 5.1).
# The program is started in demo mode with --welcome (the window of a first start). The buttons are pressed through the accessibility interface of Windows
# (UI Automation, the one a screen reader uses), so no pixel position is involved:
#   finish - the switch "Show the bar" is turned on, then Finish: the floating bar appears, and the program says it in its log
#   skip   - Skip: nothing changes (no bar)
# Prints ok / FAIL lines and a screenshot (lines "ZWSHOT <name> <n> <data>"). Exit 1 when one check fails.
param(
    [Parameter(Mandatory = $true)][string]$Exe
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'zw-common.ps1')
. (Join-Path $PSScriptRoot 'zw-input.ps1')
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

$cfg = Join-Path $env:APPDATA 'ZerkiWatch'
$log = Join-Path $cfg 'app.log'
$cfgFile = Join-Path $cfg 'config.txt'
$script:fail = 0
function Check([bool]$ok, [string]$text) {
    if ($ok) { Write-Host ('ok    ' + $text) } else { Write-Host ('FAIL  ' + $text); $script:fail++ }
}
$wd = Split-Path -Parent $Exe

function Start-App() {
    if (Test-Path $log) { Remove-Item $log -Force }
    if (Test-Path $cfgFile) { Remove-Item $cfgFile -Force }
    $script:p = Start-Process -FilePath $Exe -ArgumentList @('--demo', '--welcome', '--no-bar', '--no-widget', '--quit-on-close', '--lang', 'en') -WorkingDirectory $wd -PassThru
}

function Log-Count([string]$pattern) {
    $n = 0
    if (Test-Path $log) {
        try { $n = @(Get-Content $log -Encoding UTF8 | Where-Object { $_ -match $pattern }).Count }
        catch { $n = 0 }
    }
    return [int]$n
}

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

# the element of the window with this name (null when there is none after $seconds).
# The last one when there are several: what the dialog draws lies on top of the window, so after the screens that stay behind it in the tree.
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

# what the accessibility interface shows of the window (only when an element is missing: it tells what to look for instead)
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

function Press($element) {
    $pattern = $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
    $pattern.Invoke()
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

# the window and its accessibility element, once the welcome window is open
function Open-Welcome() {
    Start-App
    Check (Wait-Log 'welcome: shown' 30) 'the welcome window opens by itself'
    $until = (Get-Date).AddSeconds(15)
    $w = $null
    while ((Get-Date) -lt $until -and $w -eq $null) { $w = Find-ZwWindow $script:p.Id 'ZerkiWatch'; if ($w -eq $null) { Start-Sleep -Milliseconds 300 } }
    Check ($w -ne $null) 'the main window is on the screen'
    if ($w -eq $null) { return $null }
    Start-Sleep -Seconds 1
    return [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$w.Handle)
}

# ---- finish: the bar is switched on, then Finish
Write-Host '=== finish ==='
$root = Open-Welcome
if ($root -ne $null) {
    Write-ZwShot 'welcome' $script:p.Id 'ZerkiWatch' 1 0
    $bar = Wait-Ui $root 'Show the bar' 10
    Check ($bar -ne $null) 'the switch "Show the bar" is there for a screen reader'
    $finish = Wait-Ui $root 'Finish' 10
    Check ($finish -ne $null) 'the button Finish is there'
    Check ((Find-ZwWindow $script:p.Id 'ZerkiWatch - bar') -eq $null) 'the floating bar is not on the screen yet'
    if ($bar -ne $null -and $finish -ne $null) {
        $toggle = $bar.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
        if ($toggle.Current.ToggleState -ne [System.Windows.Automation.ToggleState]::On) { $toggle.Toggle() }
        Start-Sleep -Milliseconds 500
        Press $finish
        Check (Wait-Log 'welcome: finished' 10) 'Finish is taken into account'
        $until = (Get-Date).AddSeconds(10)
        while (((Get-Date) -lt $until) -and ((Find-ZwWindow $script:p.Id 'ZerkiWatch - bar') -eq $null)) { Start-Sleep -Milliseconds 300 }
        Check ((Find-ZwWindow $script:p.Id 'ZerkiWatch - bar') -ne $null) 'the floating bar appears, as chosen in the welcome window'
    } else {
        Dump-Ui $root
        # at least the keyboard: Enter is the main button (Finish)
        [ZwInput]::Key([byte]0x0D)
        Check (Wait-Log 'welcome: finished' 10) 'Finish by the keyboard (Enter) is taken into account'
    }
}
Show-Log
Stop-App

# ---- skip: nothing changes
Write-Host '=== skip ==='
$root = Open-Welcome
if ($root -ne $null) {
    $skip = Wait-Ui $root 'Skip' 10
    Check ($skip -ne $null) 'the button Skip is there'
    if ($skip -ne $null) {
        Press $skip
        Check (Wait-Log 'welcome: skipped' 10) 'Skip is taken into account'
        Start-Sleep -Seconds 2
        Check ((Find-ZwWindow $script:p.Id 'ZerkiWatch - bar') -eq $null) 'and nothing was changed (no floating bar)'
        Check ((Log-Count 'welcome: shown') -eq 1) 'the welcome window did not come back'
    } else {
        Dump-Ui $root
        # at least the keyboard: Escape closes the window like the button Skip
        [ZwInput]::Key([byte]0x1B)
        Check (Wait-Log 'welcome: skipped' 10) 'Skip by the keyboard (Escape) is taken into account'
    }
}
Show-Log
Stop-App

if (Test-Path $cfgFile) { Remove-Item $cfgFile -Force }
if ($script:fail -gt 0) { Write-Host ('WELCOME TEST FAILED: ' + $script:fail); exit 1 }
Write-Host 'WELCOME TEST OK'
