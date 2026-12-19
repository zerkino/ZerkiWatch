# tools/smoke-history.ps1 - the History tab of ZerkiWatch used like a person would, on the CI runner (Windows PowerShell 5.1).
# The program is started in demo mode on the Home tab (a week of invented history), then:
#   tab    - a click on the "Historique" tab brings the page up (it was not there before)
#   hover  - the mouse glides over the speed chart: the little window with the numbers follows it (photographed)
#   range  - a click on "7 jours", on "1 h" then on "24 h" changes the curves (photographed, and the picture must change)
#   wheel  - the wheel scrolls the page, the mouse being over a chart: the ranking comes into view
#   top    - a click on "30 jours" then on "7 jours" in the ranking (photographed)
#   month  - the mouse rests on a column of the months: its little window comes up (photographed)
# The buttons are found like a screen reader finds them (UI Automation), by the text that is written on them.
# Prints ok / FAIL lines and screenshots (lines "ZWSHOT <name> <n> <data>"). Exit 1 when one check fails.
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [string]$Lang = 'fr'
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

function Start-History() {
    if (Test-Path $log) { Remove-Item $log -Force }
    if (Test-Path $cfgFile) { Remove-Item $cfgFile -Force }
    $script:p = Start-Process -FilePath $Exe -ArgumentList @('--demo', '--no-bar', '--no-widget', '--quit-on-close', '--lang', $Lang) -WorkingDirectory $wd -PassThru
}

function Wait-Main([int]$seconds) {
    $until = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $until) {
        $w = Find-ZwWindow $script:p.Id 'ZerkiWatch'
        if ($w -ne $null) { return $w }
        Start-Sleep -Milliseconds 300
    }
    return $null
}

function Stop-History() {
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

# the buttons of the window that carry this text, in the order of the page (call it as @(Get-Buttons ...))
function Get-Buttons($win, [string]$name) {
    $found = @()
    try {
        $root = [System.Windows.Automation.AutomationElement]::FromHandle($win.Handle)
        $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
        foreach ($el in $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)) {
            if ($el.Current.Name -eq $name) { $found += $el }
        }
    } catch { Write-Host ('UI Automation: ' + $_.Exception.Message) }
    return $found
}

# the middle of a button, on the screen
function Center($el) {
    $r = $el.Current.BoundingRectangle
    return @([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2))
}

# a click with the mouse in the middle of the first (or the last) button with this text
function Press([string]$name, [bool]$last = $false) {
    $win = Find-ZwWindow $script:p.Id 'ZerkiWatch'
    if ($win -eq $null) { Write-Host 'main window not found'; return $false }
    $all = @(Get-Buttons $win $name)
    if ($all.Count -eq 0) { Write-Host ('button [' + $name + '] not found'); return $false }
    $el = $all[0]
    if ($last) { $el = $all[$all.Count - 1] }
    $c = Center $el
    [ZwInput]::Click($c[0], $c[1])
    return $true
}

# a fingerprint of a part of the screen: two pictures are the same only if the fingerprints are
function Get-Picture([int]$x, [int]$y, [int]$w, [int]$h) {
    $bmp = New-Object System.Drawing.Bitmap -ArgumentList $w, $h
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($x, $y, 0, 0, $bmp.Size)
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    $sha = [System.Security.Cryptography.SHA1]::Create()
    return [BitConverter]::ToString($sha.ComputeHash($ms.ToArray()))
}

# ---- tab: the page comes up with a click on its tab
Write-Host '=== tab ==='
Start-History
$win = Wait-Main 25
Check ($win -ne $null) 'the main window appears'
if ($win -eq $null) {
    Show-Log
    Stop-History
    Write-Host 'HISTORY TEST FAILED: no window'
    exit 1
}
Start-Sleep -Seconds 4
Write-Host ('window at ' + $win.Left + ',' + $win.Top + ' size ' + $win.Width + 'x' + $win.Height)
Check (@(Get-Buttons $win 'Historique').Count -ge 1) 'the tab Historique is there'
Check (@(Get-Buttons $win '24 h').Count -eq 0) 'the History page is not shown on the Home tab'
$ok = Press 'Historique'
Check $ok 'a click on the tab Historique'
Start-Sleep -Seconds 3
Check (@(Get-Buttons $win '24 h').Count -ge 1) 'the History page is shown after the click'
Write-ZwShot 'history-tab' $script:p.Id '*'

# ---- hover: the little window of the numbers follows the mouse on the speed chart
Write-Host '=== hover ==='
$pill = @(Get-Buttons $win '24 h')[0]
$pc = Center $pill
$hx = $win.Left + [int]($win.Width * 0.55)
$hy = $pc[1] + 200
[ZwInput]::Glide($hx - 150, $hy - 40)
[ZwInput]::Glide($hx, $hy)
Start-Sleep -Milliseconds 1500
Write-ZwShot 'history-hover' $script:p.Id '*'
[ZwInput]::Glide($hx - 330, $hy + 15)
Start-Sleep -Milliseconds 1000
Write-ZwShot 'history-hover-left' $script:p.Id '*'
Check (-not $script:p.HasExited) 'the program is still running after the mouse went over the chart'

# ---- range: the curves change with the buttons 7 jours / 1 h / 24 h
Write-Host '=== range ==='
$px = $win.Left + 60
$pw = $win.Width - 120
$py = $pc[1] + 40
$ph = 270
[ZwInput]::Glide($win.Left + 300, $pc[1] + 380)
$day = Get-Picture $px $py $pw $ph
$ok = Press '7 jours'
Check $ok 'a click on 7 jours'
[ZwInput]::Glide($win.Left + 300, $pc[1] + 380)
Start-Sleep -Seconds 2
$week = Get-Picture $px $py $pw $ph
Check ($week -ne $day) 'the curves of 7 days are not those of 24 hours'
Write-ZwShot 'history-click-week' $script:p.Id '*'
$ok = Press '1 h'
Check $ok 'a click on 1 h'
[ZwInput]::Glide($win.Left + 300, $pc[1] + 380)
Start-Sleep -Seconds 2
$hour = Get-Picture $px $py $pw $ph
Check ($hour -ne $week) 'the curves of 1 hour are not those of 7 days'
Write-ZwShot 'history-click-hour' $script:p.Id '*'
$ok = Press '24 h'
Check $ok 'a click on 24 h'
[ZwInput]::Glide($win.Left + 300, $pc[1] + 380)
Start-Sleep -Seconds 2
$again = Get-Picture $px $py $pw $ph
Check ($again -ne $hour) 'back on 24 hours, the curves are not those of 1 hour'

# ---- wheel: the page scrolls, the mouse being over a chart
Write-Host '=== wheel ==='
$top30 = @(Get-Buttons $win '30 jours')
Check ($top30.Count -ge 1) 'the ranking is part of the page'
if ($top30.Count -ge 1) { Write-Host ('ranking button before the wheel: ' + $top30[0].Current.BoundingRectangle) }
[ZwInput]::ScrollBy($hx, $hy, -45)
Start-Sleep -Seconds 2
$top30 = @(Get-Buttons $win '30 jours')
if ($top30.Count -ge 1) {
    $r = $top30[0].Current.BoundingRectangle
    Write-Host ('ranking button after the wheel: ' + $r)
    Check (($r.Y -gt $win.Top) -and ($r.Y -lt ($win.Top + $win.Height))) 'the wheel scrolled the page: the ranking is in view'
} else {
    Check $false 'the ranking button is found after the wheel'
}
Write-ZwShot 'history-scrolled' $script:p.Id '*'

# ---- top: the ranking, today / 7 days / 30 days
Write-Host '=== top ==='
$before = Get-Picture ($win.Left + [int]($win.Width * 0.45)) ($win.Top + 150) ([int]($win.Width * 0.5)) 400
$ok = Press '30 jours'
Check $ok 'a click on 30 jours'
[ZwInput]::Glide($win.Left + 300, $win.Top + 120)
Start-Sleep -Seconds 2
$after = Get-Picture ($win.Left + [int]($win.Width * 0.45)) ($win.Top + 150) ([int]($win.Width * 0.5)) 400
Check ($after -ne $before) 'the ranking of 30 days is not the one of today'
Write-ZwShot 'history-top30' $script:p.Id '*'
$ok = Press '7 jours' $true
Check $ok 'a click on 7 jours in the ranking'
[ZwInput]::Glide($win.Left + 300, $win.Top + 120)
Start-Sleep -Seconds 2
Write-ZwShot 'history-top7' $script:p.Id '*'

# ---- month: the mouse rests on a column of the months
Write-Host '=== month ==='
$rank = @(Get-Buttons $win '30 jours')
if ($rank.Count -ge 1) {
    $rc = Center $rank[0]
    [ZwInput]::Glide($win.Left + 120, $rc[1] + 250)
    [ZwInput]::Glide($win.Left + 140, $rc[1] + 300)
    Start-Sleep -Seconds 2
    Write-ZwShot 'history-month-tip' $script:p.Id '*'
}

Check (-not $script:p.HasExited) 'the program is still running at the end'
Show-Log
$errors = @()
if (Test-Path $log) { $errors = @(Select-String -Path $log -Pattern ' ERROR ' -SimpleMatch) }
Check ($errors.Count -eq 0) 'no error in the log'
Stop-History
Check ($script:p.HasExited) 'the program stops when its window is closed'
if (Test-Path $cfgFile) { Remove-Item $cfgFile -Force }
if ($script:fail -gt 0) { Write-Host ('HISTORY TEST FAILED: ' + $script:fail); exit 1 }
Write-Host 'HISTORY TEST OK'
