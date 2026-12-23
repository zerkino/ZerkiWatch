# tools/smoke-installer.ps1 - tries the installer like a person would, on the CI runner (Windows PowerShell 5.1):
#  1. silent install in a folder of the runner: files, shortcut in the Start menu, entry in "Installed apps"
#  2. install again while the program runs (an update): the installer must close it and replace the files, then start the program ("Launch" box of the last page)
#  3. the installed program starts (invented numbers) and shows its window (screenshot)
#  4. silent uninstall with a test rule of the firewall, a test start-up task and the certificates of the remote present:
#     nothing must be left (files, shortcut, entry, program, rules, task, certificates)
# Prints SMOKE INSTALLER OK, or SMOKE INSTALLER FAILED: n and exits with 1.
param(
    [Parameter(Mandatory = $true)][string]$Setup,
    [string]$Dir = '',
    [string]$AppId = '{1BFA22AC-E561-49B7-8946-655FFB0FEC1B}'
)
$ErrorActionPreference = 'Stop'
if ($Dir -eq '') { $Dir = Join-Path $env:RUNNER_TEMP 'zw-install' }
$script:fail = 0
function Pass([string]$m) { Write-Host ('ok    ' + $m) }
function Fail([string]$m) { Write-Host ('FAIL  ' + $m); $script:fail++ }
function Check([bool]$cond, [string]$good, [string]$bad) { if ($cond) { Pass $good } else { Fail $bad } }

$key = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\' + $AppId + '_is1'
$lnk = Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs\ZerkiWatch 8.lnk'
$exe = Join-Path $Dir 'ZerkiWatch.exe'
$logOne = Join-Path $env:RUNNER_TEMP 'zw-setup-1.log'
$logTwo = Join-Path $env:RUNNER_TEMP 'zw-setup-2.log'
$logUn = Join-Path $env:RUNNER_TEMP 'zw-uninstall.log'

function Run-Setup([string]$log, [string[]]$Extra = @()) {
    $t0 = Get-Date
    $setupArgs = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/SP-', ('/DIR="' + $Dir + '"'), ('/LOG="' + $log + '"')) + $Extra
    # no -Wait: the program that Setup starts at the end ("Launch" box) must not be waited for
    $p = Start-Process -FilePath $Setup -ArgumentList $setupArgs -PassThru
    $null = $p.Handle   # keeps the handle open: without it PowerShell 5.1 cannot give the exit code of a process that has ended
    if (-not $p.WaitForExit(300000)) {
        try { $p.Kill() } catch { }
        return @{ Code = -1; Seconds = 300 }
    }
    return @{ Code = $p.ExitCode; Seconds = [int]((Get-Date) - $t0).TotalSeconds }
}
function Show-Log([string]$log) {
    if (Test-Path $log) { Write-Host ('--- ' + $log + ' (last lines) ---'); Get-Content $log -Tail 25 | ForEach-Object { Write-Host $_ }; Write-Host '---' }
}

Write-Host ('Setup: ' + $Setup + ' (' + [int]((Get-Item $Setup).Length / 1MB) + ' MB), folder: ' + $Dir)

# 1. first install
$r = Run-Setup $logOne
Check ($r.Code -eq 0) ('installed in ' + $r.Seconds + ' s') ('the installer stopped with code ' + $r.Code)
if ($r.Code -ne 0) { Show-Log $logOne }
Check (Test-Path $exe) 'ZerkiWatch.exe is in the folder' 'ZerkiWatch.exe is missing'
Check (@(Get-Process -Name 'ZerkiWatch' -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }).Count -eq 0) 'a silent install does not start the program' 'a silent install started the program (it must not)'
Check (Test-Path (Join-Path $Dir 'unins000.exe')) 'the uninstaller is there' 'the uninstaller is missing'
Check (Test-Path (Join-Path $Dir 'cleanup-app.ps1')) 'the cleaning script is there' 'the cleaning script is missing'
Check (Test-Path (Join-Path $Dir 'LICENSE')) 'the licence is there' 'the licence is missing'
$files = @(Get-ChildItem $Dir -Recurse -File)
Write-Host ('files: ' + $files.Count + ', size: ' + [int](($files | Measure-Object Length -Sum).Sum / 1MB) + ' MB')
Check (@($files | Where-Object { $_.Extension -eq '.pdb' }).Count -eq 0) 'no .pdb file was copied' 'debugging files (.pdb) were copied'
Check (Test-Path $lnk) 'the shortcut is in the Start menu' 'no shortcut in the Start menu'
if (Test-Path $lnk) {
    $target = (New-Object -ComObject WScript.Shell).CreateShortcut($lnk).TargetPath
    Check ($target -eq $exe) ('the shortcut starts ' + $target) ('the shortcut starts the wrong file: ' + $target)
}
Check (Test-Path $key) 'the entry of "Installed apps" exists' 'no entry in "Installed apps"'
if (Test-Path $key) {
    $k = Get-ItemProperty $key
    Write-Host ('entry: ' + $k.DisplayName + ' ' + $k.DisplayVersion + ' by ' + $k.Publisher)
    Check ($k.InstallLocation -like ($Dir + '*')) ('installed in ' + $k.InstallLocation) ('wrong folder in the entry: ' + $k.InstallLocation)
}

# 2. update while the program runs
$eap = $ErrorActionPreference
$ErrorActionPreference = 'Continue'
$running = Start-Process -FilePath $exe -ArgumentList @('--demo', '--lang', 'fr', '--no-bar') -WorkingDirectory $Dir -PassThru
Start-Sleep -Seconds 8
$running.Refresh()
Check (-not $running.HasExited) 'the program runs (it will be in the way of the update)' 'the program did not stay running'
$ErrorActionPreference = $eap
# /LAUNCH=1 stands for the box "Launch ZerkiWatch 8" of the last page (a silent install never starts the program by itself); /APPARGS gives the program the demo mode
$r = Run-Setup $logTwo @('/LAUNCH=1', '/APPARGS="--demo --lang fr --no-bar"')
Check ($r.Code -eq 0) ('updated in ' + $r.Seconds + ' s while the program was running') ('the update stopped with code ' + $r.Code)
if ($r.Code -ne 0) { Show-Log $logTwo }
$running.Refresh()
Check $running.HasExited 'the installer closed the running program' 'the running program was not closed by the update'
if (-not $running.HasExited) { $running.Kill() }
Check (Test-Path $exe) 'ZerkiWatch.exe is still in the folder after the update' 'ZerkiWatch.exe is gone after the update'

# the "Launch" box: the program must be started by the installer itself (the first version of the installer failed here on a real PC: error 740, the program asks for administrator rights).
# The runner has no UAC, so this cannot show error 740 again; it shows that the line of [Run] works and that a silent install without /LAUNCH=1 does not start anything (step 1).
$ErrorActionPreference = 'Continue'
$started = $null
$until = (Get-Date).AddSeconds(25)
while (((Get-Date) -lt $until) -and ($null -eq $started)) {
    $started = @(Get-Process -Name 'ZerkiWatch' -ErrorAction SilentlyContinue | Where-Object { ($_.Id -ne $running.Id) -and ($_.Path -eq $exe) }) | Select-Object -First 1
    if ($null -eq $started) { Start-Sleep -Milliseconds 500 }
}
Check ($null -ne $started) 'the installer started the program at the end (box "Launch")' 'the installer did not start the program at the end (box "Launch")'
if ($null -ne $started) {
    Start-Sleep -Seconds 6
    $started.Refresh()
    Check (-not $started.HasExited) 'the program started by the installer stays running' 'the program started by the installer stopped by itself'
    try { $started.Kill(); [void]$started.WaitForExit(8000) } catch { }
}
$ErrorActionPreference = $eap

# 3. the installed program
$ErrorActionPreference = 'Continue'
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'smoke-app.ps1') -Exe $exe -Wait 10 -ShotName 'installed' -AppArgs '--demo --lang fr --no-bar --quit-on-close'
$appCode = $LASTEXITCODE
$ErrorActionPreference = $eap
Check ($appCode -eq 0) 'the installed program starts and shows its window' 'the installed program did not start properly (see above)'

# 4. uninstall, with things the program would have added to Windows
$ErrorActionPreference = 'Continue'
New-NetFirewallRule -DisplayName 'ZerkiWatch test (switch)' -Group 'ZerkiWatch-LocalOnly' -Direction Outbound -Action Block -RemoteAddress '192.0.2.77' | Out-Null
New-NetFirewallRule -DisplayName 'ZerkiWatch test (remote)' -Group 'ZerkiWatch-Remote' -Direction Inbound -Action Allow -Protocol TCP -LocalPort 8799 | Out-Null
Register-ScheduledTask -TaskName 'ZerkiWatch' -Action (New-ScheduledTaskAction -Execute $exe) -Trigger (New-ScheduledTaskTrigger -AtLogOn) -RunLevel Highest -Force | Out-Null
$cert = New-SelfSignedCertificate -Subject 'CN=ZerkiWatch Local CA' -CertStoreLocation Cert:\LocalMachine\My
$ErrorActionPreference = $eap
Check (@(Get-NetFirewallRule -Group 'ZerkiWatch-LocalOnly' -ErrorAction SilentlyContinue).Count -gt 0) 'test rule of the switch created' 'could not create the test rule of the switch'
Check ($null -ne (Get-ScheduledTask -TaskName 'ZerkiWatch' -ErrorAction SilentlyContinue)) 'test start-up task created' 'could not create the test start-up task'

$un = Join-Path $Dir 'unins000.exe'
$t0 = Get-Date
$p = Start-Process -FilePath $un -ArgumentList @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', ('/LOG="' + $logUn + '"')) -Wait -PassThru
Check ($p.ExitCode -eq 0) ('uninstalled in ' + [int]((Get-Date) - $t0).TotalSeconds + ' s') ('the uninstaller stopped with code ' + $p.ExitCode)
# the uninstaller works from a copy of itself: give it the time to finish
$until = (Get-Date).AddSeconds(60)
while (((Get-Date) -lt $until) -and ((Test-Path $exe) -or (Test-Path $key) -or (Test-Path $un))) { Start-Sleep -Milliseconds 500 }
Check (-not (Test-Path $exe)) 'ZerkiWatch.exe is gone' 'ZerkiWatch.exe is still there after the uninstall'
$left = @()
if (Test-Path $Dir) { $left = @(Get-ChildItem $Dir -Recurse -File -ErrorAction SilentlyContinue) }
Check ($left.Count -eq 0) 'no file is left in the folder' ('files left in the folder: ' + $left.Count + ' (' + (($left | Select-Object -First 5 | ForEach-Object { $_.Name }) -join ', ') + ')')
Check (-not (Test-Path $lnk)) 'the shortcut is gone' 'the shortcut of the Start menu is still there'
Check (-not (Test-Path $key)) 'the entry of "Installed apps" is gone' 'the entry of "Installed apps" is still there'
Check (@(Get-Process -Name 'ZerkiWatch' -ErrorAction SilentlyContinue).Count -eq 0) 'no ZerkiWatch is left running' 'a ZerkiWatch is still running'
Check (@(Get-NetFirewallRule -Group 'ZerkiWatch-LocalOnly' -ErrorAction SilentlyContinue).Count -eq 0) 'the rules of the switch are removed (Internet is back)' 'a rule of the switch is still there'
Check (@(Get-NetFirewallRule -Group 'ZerkiWatch-Remote' -ErrorAction SilentlyContinue).Count -eq 0) 'the rule of the iPhone remote is removed' 'the rule of the iPhone remote is still there'
Check ($null -eq (Get-ScheduledTask -TaskName 'ZerkiWatch' -ErrorAction SilentlyContinue)) 'the start-up task is removed' 'the start-up task is still there'
Check (@(Get-ChildItem Cert:\LocalMachine\My | Where-Object { $_.Subject -like 'CN=ZerkiWatch*' }).Count -eq 0) 'the certificates are removed' 'a ZerkiWatch certificate is still in the store'
if ($script:fail -gt 0) { Show-Log $logUn }

# leave the runner as found
Get-ChildItem Cert:\LocalMachine\My | Where-Object { $_.Subject -like 'CN=ZerkiWatch*' } | Remove-Item -ErrorAction SilentlyContinue
Get-NetFirewallRule -DisplayName 'ZerkiWatch test*' -ErrorAction SilentlyContinue | Remove-NetFirewallRule -ErrorAction SilentlyContinue
Unregister-ScheduledTask -TaskName 'ZerkiWatch' -Confirm:$false -ErrorAction SilentlyContinue

if ($script:fail -gt 0) { Write-Host ('SMOKE INSTALLER FAILED: ' + $script:fail); exit 1 }
Write-Host 'SMOKE INSTALLER OK'
