# tools/smoke-theme.ps1 - the colors of the program (themes), used like a person would, on the CI runner (Windows PowerShell 5.1).
#   restart - config.txt says Theme=dark: the program starts dark and opens on the Settings tab. In the box "Theme" (found by its name, through UI Automation,
#             the interface a screen reader uses) "Midnight blue" is chosen: the program saves the choice, starts itself again (the new one waits for the old one
#             to end, so the "one at a time" lock is free), the old one ends cleanly, the new one is blue, opens on the Settings tab again, and is the only one left
#   saved   - the words of config.txt: light (the light theme), pink (not a theme: dark, like the PowerShell version), auto (what Windows asks for)
# Real mode (not --demo), because the restart goes through the "one at a time" lock of the real program.
# Prints ok / FAIL lines and screenshots (lines "ZWSHOT <name> <n> <data>"). Exit 1 when one check fails.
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
$common = @('--lang', 'en', '--no-bar', '--no-widget', '--no-remote', '--no-welcome', '--quit-on-close')

function Start-App([string[]]$config, [string[]]$extra) {
    if (Test-Path $log) { Remove-Item $log -Force }
    New-Item -ItemType Directory -Force -Path $cfg | Out-Null
    Set-Content -Path $cfgFile -Value $config -Encoding ASCII
    $argv = $common + $extra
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

# the groups of the first log line that matches (null when there is none)
function Log-Match([string]$pattern) {
    if (Test-Path $log) {
        try {
            foreach ($line in (Get-Content $log -Encoding UTF8)) {
                if ($line -match $pattern) { return $Matches }
            }
        } catch { }
    }
    return $null
}

function Show-Log() {
    Write-Host '--- app.log ---'
    if (Test-Path $log) { Get-Content $log -Encoding UTF8 | ForEach-Object { Write-Host $_ } } else { Write-Host '(no app.log)' }
    Write-Host '---'
}

function Wait-Main([int]$id, [int]$seconds) {
    $until = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $until) {
        $w = Find-ZwWindow $id 'ZerkiWatch'
        if ($w -ne $null) { return $w }
        Start-Sleep -Milliseconds 300
    }
    return $null
}

# closes the main window of the process and checks that the program ends by itself (--quit-on-close).
# $ownChild is false for a program that was started by another one (the restart): Windows does not give its exit code to a process that did not start it
function Stop-App($proc, [string]$what, [bool]$ownChild = $true) {
    if ($proc.HasExited) { Check $false ($what + ': the program stopped by itself'); return }
    $main = Find-ZwWindow $proc.Id 'ZerkiWatch' $false
    if ($main -ne $null) { Close-ZwWindow $main } else { [void]$proc.CloseMainWindow() }
    $until = (Get-Date).AddSeconds(10)
    while (((Get-Date) -lt $until) -and (-not $proc.HasExited)) { Start-Sleep -Milliseconds 250 }
    if (-not $proc.HasExited) { Check $false ($what + ': the program ends when its window is closed (--quit-on-close)'); $proc.Kill(); return }
    if ($ownChild) { Check ($proc.ExitCode -eq 0) ($what + ': the program ends cleanly (exit code ' + $proc.ExitCode + ')') }
    else { Check $true ($what + ': the program ends when its window is closed (--quit-on-close)') }
}

# the log must not hold any error line
function Check-NoError([string]$what) {
    $errors = @()
    if (Test-Path $log) { $errors = @(Select-String -Path $log -Pattern ' ERROR ' -SimpleMatch) }
    Check ($errors.Count -eq 0) ($what + ': no error in the log')
}

# the element of the window with this name (null when there is none after $seconds); the last one when there are several (the label comes before its box)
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

# among the elements with this name (the entry of the list AND the text inside it), the one that can be selected: its pattern, or null after $seconds
function Find-Entry($scope, [string]$item, [int]$seconds) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $item)
    $until = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $until) {
        try {
            $all = $scope.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
            for ($i = $all.Count - 1; $i -ge 0; $i--) {
                $pattern = $null
                if ($all[$i].TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern, [ref]$pattern)) { return $pattern }
            }
        } catch { }
        Start-Sleep -Milliseconds 300
    }
    return $null
}

# the text a box shows (its selected entry), read the way a screen reader does; empty when it cannot be read
function Get-ComboText($combo) {
    try {
        $value = $null
        if ($combo.TryGetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern, [ref]$value)) { return [string]$value.Current.Value }
    } catch { }
    try {
        $selection = $null
        if ($combo.TryGetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern, [ref]$selection)) {
            $items = $selection.Current.GetSelection()
            if ($items.Count -gt 0) { return [string]$items[0].Current.Name }
        }
    } catch { }
    return ''
}

# opens the box and picks the entry with this name, like a person with a screen reader does; false when it did not work
function Choose-Item($root, $combo, [string]$item) {
    $expand = $null
    try {
        $expand = $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
        $expand.Expand()
    } catch {
        Write-Host ('the box cannot be opened through the accessibility interface: ' + $_)
        return $false
    }
    Start-Sleep -Milliseconds 700
    $entry = Find-Entry $root $item 6
    if ($entry -eq $null) {
        # the list of a box may be a window of its own
        $entry = Find-Entry ([System.Windows.Automation.AutomationElement]::RootElement) $item 4
    }
    if ($entry -eq $null) {
        Write-Host ('the entry "' + $item + '" is not in the list, or cannot be selected')
        Dump-Ui $root
        try { $expand.Collapse() } catch { }
        return $false
    }
    try {
        $entry.Select()
        return $true
    } catch {
        Write-Host ('the entry cannot be chosen: ' + $_)
        try { $expand.Collapse() } catch { }
        return $false
    }
}

# ---- restart: choose another theme in the Settings tab
Write-Host '=== restart ==='
Start-App @('Theme=dark', 'Wizard=1') @('--tab', 'settings', '--scroll', '850')
$old = $script:p
Check (Wait-Log 'theme: Dark \(choice: dark\)' 30) 'the program starts with the dark theme'
$main = Wait-Main $old.Id 25
Check ($main -ne $null) 'the main window is on the screen'
if ($main -ne $null) {
    Start-Sleep -Seconds 2
    $root = [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$main.Handle)
    $combo = Wait-Ui $root 'Theme' 15
    Check ($combo -ne $null) 'the box "Theme" is there for a screen reader'
    if ($combo -eq $null) {
        Dump-Ui $root
    } else {
        Write-ZwShot 'theme-dark-settings' $old.Id 'ZerkiWatch' 1 0
        $done = Choose-Item $root $combo 'Midnight blue'
        if (-not $done) {
            Write-Host 'the keyboard is used instead: focus on the box, arrow down (dark -> blue)'
            try { $combo.SetFocus() } catch { Write-Host ('focus: ' + $_) }
            Start-Sleep -Milliseconds 600
            [ZwInput]::Key([byte]0x28)
        }
        Check (Wait-Log 'theme: blue chosen' 15) 'the program says that the theme was chosen'
        Check (Wait-Log 'restart: started process [0-9]+' 20) 'the program starts itself again'
        $m = Log-Match 'restart: started process ([0-9]+)'
        $newId = 0
        if ($m -ne $null) { $newId = [int]$m[1] }
        Check (($newId -gt 0) -and ($newId -ne $old.Id)) ('the new program is another process (' + $old.Id + ' then ' + $newId + ')')
        [void]$old.WaitForExit(25000)
        Check $old.HasExited 'the old program ends'
        if ($old.HasExited) { Check ($old.ExitCode -eq 0) ('the old program ends cleanly (exit code ' + $old.ExitCode + ')') }
        if ($newId -gt 0) {
            Check (Wait-Log 'restart: the previous program is (gone|already gone)' 30) 'the new program waited for the old one to be gone'
            Check (Wait-Log 'theme: Blue \(choice: blue\)' 40) 'the new program starts with the blue theme'
            $new = $null
            try { $new = Get-Process -Id $newId -ErrorAction Stop } catch { }
            Check ($new -ne $null) 'the new program is running'
            Check ((Log-Count 'already running') -eq 0) 'the "one at a time" lock did not turn the new program away'
            $others = @(Get-Process -Name 'ZerkiWatch' -ErrorAction SilentlyContinue)
            Check ($others.Count -eq 1) ('one program is left (' + $others.Count + ')')
            $main2 = Wait-Main $newId 40
            Check ($main2 -ne $null) 'the window of the new program is on the screen'
            if ($main2 -ne $null) {
                Start-Sleep -Seconds 3
                $root2 = [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$main2.Handle)
                $combo2 = Wait-Ui $root2 'Theme' 15
                Check ($combo2 -ne $null) 'it opens on the Settings tab again'
                if ($combo2 -eq $null) { Dump-Ui $root2 }
                $shownText = ''
                if ($combo2 -ne $null) { $shownText = Get-ComboText $combo2 }
                Write-Host ('the box says: "' + $shownText + '"')
                $shown = ($shownText -eq 'Midnight blue')
                if (-not $shown) { $shown = ((Wait-Ui $root2 'Midnight blue' 4) -ne $null) }
                Check $shown 'the box shows the new theme'
                Write-ZwShot 'theme-blue-settings' $newId 'ZerkiWatch' 1 0
            }
            Check ((Get-Content $cfgFile -Encoding ASCII | Where-Object { $_ -match '^Theme=blue' } | Measure-Object).Count -eq 1) 'the choice is kept in config.txt (Theme=blue)'
            if ($new -ne $null) { Stop-App $new 'the new program' $false }
        }
    }
}
Show-Log
Check-NoError 'restart'
if (-not $old.HasExited) { Check $false 'the first program is still running'; $old.Kill() }
foreach ($left in @(Get-Process -Name 'ZerkiWatch' -ErrorAction SilentlyContinue)) { try { $left.Kill() } catch { } }

# ---- saved: the words of config.txt
$windowsLight = $false
try {
    $reg = Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize' -ErrorAction Stop
    if ($reg.AppsUseLightTheme -eq 1) { $windowsLight = $true }
} catch { }
Write-Host ('Windows asks the programs for a ' + $(if ($windowsLight) { 'light' } else { 'dark' }) + ' mode')
$autoWord = 'Dark'
if ($windowsLight) { $autoWord = 'Light' }
$cases = @(
    @{ Word = 'light'; Expect = 'Light'; Shot = 'theme-real-light' },
    @{ Word = 'pink'; Expect = 'Dark'; Shot = '' },
    @{ Word = 'auto'; Expect = $autoWord; Shot = '' }
)
foreach ($c in $cases) {
    Write-Host ('=== saved: Theme=' + $c.Word + ' ===')
    Start-App @(('Theme=' + $c.Word), 'Wizard=1') @()
    $pattern = 'theme: ' + $c.Expect + ' \(choice: ' + $(if ($c.Word -eq 'pink') { 'dark' } else { $c.Word }) + '\)'
    Check (Wait-Log $pattern 30) ('Theme=' + $c.Word + ' gives the ' + $c.Expect + ' theme')
    $w = Wait-Main $script:p.Id 25
    Check ($w -ne $null) 'the main window is on the screen'
    if (($w -ne $null) -and ($c.Shot -ne '')) {
        Start-Sleep -Seconds 3
        Write-ZwShot $c.Shot $script:p.Id 'ZerkiWatch' 1 0
    }
    Stop-App $script:p ('Theme=' + $c.Word)
    Check-NoError ('Theme=' + $c.Word)
}
Show-Log

if (Test-Path $cfgFile) { Remove-Item $cfgFile -Force }
if ($script:fail -gt 0) { Write-Host ('THEME TEST FAILED: ' + $script:fail); exit 1 }
Write-Host 'THEME TEST OK'
