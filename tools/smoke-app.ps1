# tools/smoke-app.ps1 - starts the published ZerkiWatch.exe (C# / WinUI 3) once on the CI runner (Windows PowerShell 5.1),
# waits, checks that it is still alive and shows the window we look at, prints its own log (app.log), the Windows error events
# of the last minutes and a screenshot as PNG in base64 (lines "ZWSHOT <name> <n> <data>"), so that the result can be read in the job log.
# Exit 1 when the application is not running at the end of the wait, or when the window we look at is not on the screen.
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [int]$Wait = 15,
    [string]$ShotName = 'main',
    [string]$AppArgs = '',          # one string, split on spaces (a powershell -File call cannot pass an array)
    [string]$WindowTitle = 'ZerkiWatch',   # window that is cut out of the screenshot ('*' = the whole screen)
    [int]$Zoom = 1,                 # enlarges the screenshot (small windows such as the bar)
    [int]$Margin = 0,               # pixels of desktop kept around the window
    [string]$Config = ''            # lines for config.txt written before the start, separated by ';' (removed afterwards)
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'zw-common.ps1')
$cfg = Join-Path $env:APPDATA 'ZerkiWatch'
$log = Join-Path $cfg 'app.log'
$cfgFile = Join-Path $cfg 'config.txt'
if (Test-Path $log) { Remove-Item $log -Force }
if (Test-Path $cfgFile) { Remove-Item $cfgFile -Force }
if ($Config -ne '') {
    New-Item -ItemType Directory -Force -Path $cfg | Out-Null
    [IO.File]::WriteAllText($cfgFile, (($Config -split ';') -join "`r`n") + "`r`n")
    Write-Host ('config.txt: ' + $Config)
}
$argList = @($AppArgs -split '\s+' | Where-Object { $_ -ne '' })
# a first start (no config.txt) opens the welcome window: only when a test asks for it, otherwise it would stand in front of everything that is looked at
if (($argList -notcontains '--welcome') -and ($argList -notcontains '--no-welcome')) { $argList += '--no-welcome' }
Write-Host ('Starting ' + $Exe + ' ' + ($argList -join ' '))
$wd = Split-Path -Parent $Exe
if ($argList.Count -gt 0) { $p = Start-Process -FilePath $Exe -ArgumentList $argList -WorkingDirectory $wd -PassThru }
else { $p = Start-Process -FilePath $Exe -WorkingDirectory $wd -PassThru }
$deadline = (Get-Date).AddSeconds($Wait)
while (((Get-Date) -lt $deadline) -and (-not $p.HasExited)) { Start-Sleep -Milliseconds 500 }
$p.Refresh()
$fail = 0
if ($p.HasExited) { Write-Host ('FAIL  the application stopped by itself, exit code ' + $p.ExitCode); $fail++ }
else { Write-Host ('ok    still running after ' + $Wait + ' s (pid ' + $p.Id + ', ' + [int]($p.WorkingSet64 / 1MB) + ' MB)') }
if (-not $p.HasExited) {
    Write-ZwWindows $p.Id
    if ($WindowTitle -ne '*') {
        $shown = Find-ZwWindow $p.Id $WindowTitle
        if ($shown -eq $null) { Write-Host ('FAIL  no window [' + $WindowTitle + '] on the screen'); $fail++ }
        else { Write-Host ('ok    window [' + $WindowTitle + '] is shown at ' + $shown.Left + ',' + $shown.Top + ' size ' + $shown.Width + 'x' + $shown.Height) }
    }
}

# screenshot: whole virtual screen, cut out to the window when it is known
Write-ZwShot $ShotName $p.Id $WindowTitle $Zoom $Margin

Write-Host '--- app.log ---'
if (Test-Path $log) { Get-Content $log -Encoding UTF8 | ForEach-Object { Write-Host $_ } } else { Write-Host '(no app.log)' }
Write-Host '--- Windows events (errors, last 5 minutes) ---'
try {
    $ev = @(Get-WinEvent -FilterHashtable @{ LogName = 'Application'; StartTime = (Get-Date).AddMinutes(-5) } -ErrorAction Stop |
        Where-Object { ($_.LevelDisplayName -eq 'Error') -or ($_.LevelDisplayName -eq 'Warning') } | Select-Object -First 8)
    foreach ($e in $ev) { Write-Host ($e.TimeCreated.ToString('HH:mm:ss') + ' ' + $e.ProviderName + ': ' + (($e.Message -replace '\s+', ' ').Substring(0, [Math]::Min(700, ($e.Message -replace '\s+', ' ').Length))) ) }
    if ($ev.Count -eq 0) { Write-Host '(none)' }
} catch { Write-Host '(none)' }
Write-Host '---'

if (-not $p.HasExited) {
    # like the cross of the main window (the bar and the widget are windows of their own: they must not be the ones that get the request)
    $main = Find-ZwWindow $p.Id 'ZerkiWatch' $false
    if ($main -ne $null) { Close-ZwWindow $main } else { [void]$p.CloseMainWindow() }
    $until = (Get-Date).AddSeconds(5)
    while (((Get-Date) -lt $until) -and (-not $p.HasExited)) { Start-Sleep -Milliseconds 250 }
    $crashed = $false
    if ($p.HasExited) {
        # the exit code counts: a crash while closing (0xC000027B = -1073741189) used to pass unseen
        if ($p.ExitCode -eq 0) { Write-Host 'ok    the application ended by itself after the close request (exit code 0)' }
        else { Write-Host ('FAIL  the application did not end cleanly after the close request (exit code ' + $p.ExitCode + ')'); $fail++; $crashed = $true }
    }
    else { Write-Host 'note  the application is still running after the close request (normal: it stays near the clock); ending it'; $p.Kill() }
    if (Test-Path $log) { Write-Host '--- app.log (last lines) ---'; Get-Content $log -Tail $(if ($crashed) { 25 } else { 5 }) -Encoding UTF8 | ForEach-Object { Write-Host $_ } }
}
if (Test-Path $cfgFile) { Remove-Item $cfgFile -Force }   # the next step starts from a clean state
if ($fail -gt 0) { Write-Host ('SMOKE TEST FAILED: ' + $fail); exit 1 }
Write-Host 'SMOKE TEST OK'
