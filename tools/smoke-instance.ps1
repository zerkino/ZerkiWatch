# tools/smoke-instance.ps1 - one ZerkiWatch at a time, on the CI runner (Windows PowerShell 5.1):
#   1. start ZerkiWatch.exe hidden near the clock ("tray", like the start with Windows does): it must stay alive and show no main window
#      (the floating bar is part of the normal start: it is on the screen, and a note says so)
#   2. start it a second time: the second one must end by itself, and the first one must show its main window
#   3. screenshot of that window (PNG in base64, lines "ZWSHOT <name> <n> <data>"), then the log of the program
# Exit 1 when one of these does not happen.
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [string]$ShotName = 'instance'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'zw-common.ps1')
$cfg = Join-Path $env:APPDATA 'ZerkiWatch'
$log = Join-Path $cfg 'app.log'
if (Test-Path $log) { Remove-Item $log -Force }
$wd = Split-Path -Parent $Exe
$fail = 0

Write-Host 'step 1: first start, hidden (tray)'
$p1 = Start-Process -FilePath $Exe -ArgumentList @('tray', '--lang', 'fr', '--quit-on-close') -WorkingDirectory $wd -PassThru
Start-Sleep -Seconds 8
$p1.Refresh()
if ($p1.HasExited) { Write-Host ('FAIL  the first start ended by itself, exit code ' + $p1.ExitCode); $fail++ }
else { Write-Host ('ok    first start is running (pid ' + $p1.Id + ')') }
if (-not $p1.HasExited) {
    Write-ZwWindows $p1.Id
    if ((Find-ZwWindow $p1.Id 'ZerkiWatch') -ne $null) { Write-Host 'FAIL  the main window is visible although the start was hidden'; $fail++ }
    else { Write-Host 'ok    no main window is visible (hidden start)' }
    $bar = Find-ZwWindow $p1.Id 'ZerkiWatch - bar'
    if ($bar -ne $null) { Write-Host ('ok    the floating bar is on the screen at ' + $bar.Left + ',' + $bar.Top + ' size ' + $bar.Width + 'x' + $bar.Height) }
    else { Write-Host 'note  the floating bar is not on the screen' }
}

Write-Host 'step 2: second start'
$p2 = Start-Process -FilePath $Exe -ArgumentList @('--lang', 'fr', '--quit-on-close') -WorkingDirectory $wd -PassThru
$until = (Get-Date).AddSeconds(20)
while (((Get-Date) -lt $until) -and (-not $p2.HasExited)) { Start-Sleep -Milliseconds 300 }
if ($p2.HasExited) { Write-Host ('ok    the second start ended by itself (exit code ' + $p2.ExitCode + ')') }
else { Write-Host 'FAIL  the second start is still running'; $fail++; try { $p2.Kill() } catch { } }

Start-Sleep -Seconds 4
$p1.Refresh()
$main = $null
if (-not $p1.HasExited) { $main = Find-ZwWindow $p1.Id 'ZerkiWatch' }
if ($p1.HasExited) { Write-Host ('FAIL  the first start has ended, exit code ' + $p1.ExitCode); $fail++ }
elseif ($main -eq $null) { Write-Host 'FAIL  the first start did not show its window when the second one asked'; $fail++ }
else { Write-Host ('ok    the first start shows its window now (title [' + $main.Title + '])') }

# screenshot of the main window
Write-ZwShot $ShotName $p1.Id 'ZerkiWatch'

Write-Host '--- app.log ---'
if (Test-Path $log) { Get-Content $log -Encoding UTF8 | ForEach-Object { Write-Host $_ } } else { Write-Host '(no app.log)' }
Write-Host '---'

if (-not $p1.HasExited) {
    $mainAny = Find-ZwWindow $p1.Id 'ZerkiWatch' $false
    if ($mainAny -ne $null) { Close-ZwWindow $mainAny } else { [void]$p1.CloseMainWindow() }
    $until = (Get-Date).AddSeconds(5)
    while (((Get-Date) -lt $until) -and (-not $p1.HasExited)) { Start-Sleep -Milliseconds 250 }
    if (-not $p1.HasExited) { Write-Host 'note  still running after the close request; ending it'; $p1.Kill() }
    elseif ($p1.ExitCode -ne 0) { Write-Host ('FAIL  the first start did not end cleanly after the close request (exit code ' + $p1.ExitCode + ')'); $fail++ }
    else { Write-Host 'ok    the first start ended by itself after the close request (exit code 0)' }
    if (Test-Path $log) { Write-Host '--- app.log (after the close request, last lines) ---'; Get-Content $log -Tail 8 -Encoding UTF8 | ForEach-Object { Write-Host $_ } }
}
if ($fail -gt 0) { Write-Host ('INSTANCE TEST FAILED: ' + $fail); exit 1 }
Write-Host 'INSTANCE TEST OK'
