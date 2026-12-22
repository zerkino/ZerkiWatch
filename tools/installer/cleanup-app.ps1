# Run by the uninstaller of ZerkiWatch 8 (the C# version): puts Internet back and removes what ZerkiWatch added to Windows.
# What the person recorded (history, settings, log in %APPDATA%\ZerkiWatch) is kept.
# -KeepShared: the PowerShell version is installed too. The certificates are then left alone (both versions use the same ones, the iPhone trusts them).
param([string]$AppDir = '', [switch]$KeepShared)
$ErrorActionPreference = 'SilentlyContinue'
if ($AppDir -ne '') {
    $exe = Join-Path $AppDir 'ZerkiWatch.exe'
    # only the program of this folder: the PowerShell version has a ZerkiWatch.exe too
    Get-Process -Name 'ZerkiWatch' | Where-Object { $_.Path -eq $exe } | Stop-Process -Force
    Start-Sleep -Milliseconds 500
}
# Internet back: the rules of the switch, then the rule of the iPhone remote
foreach ($g in @('ZerkiWatch-LocalOnly', 'ZerkiWatch-Remote')) {
    $r = @(Get-NetFirewallRule -Group $g)
    if ($r.Count -gt 0) { $r | Remove-NetFirewallRule }
}
# start with Windows: only when the task starts the program of this folder
$task = Get-ScheduledTask -TaskName 'ZerkiWatch'
if (($task -ne $null) -and ($AppDir -ne '')) {
    $cmd = ([string]$task.Actions[0].Execute).Trim('"')
    if ($cmd.StartsWith($AppDir, [System.StringComparison]::OrdinalIgnoreCase)) { Unregister-ScheduledTask -TaskName 'ZerkiWatch' -Confirm:$false }
}
if (-not $KeepShared) {
    Get-ChildItem Cert:\LocalMachine\My | Where-Object { ($_.Subject -eq 'CN=ZerkiWatch iPhone remote') -or ($_.Subject -eq 'CN=ZerkiWatch Local CA') } | Remove-Item
}
