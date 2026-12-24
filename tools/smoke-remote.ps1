# tools/smoke-remote.ps1 - the iPhone remote of the published ZerkiWatch.exe (C# / WinUI 3) seen from a real browser, on the CI runner
# (Windows PowerShell 5.1, Node and Edge are on the runner; playwright-core is installed here, it brings no browser of its own):
#   1. starts the application (demo = invented numbers, nothing is cut, a certificate authority and a password of its own;
#      real = the real files and the real firewall, only reading: the runner must stay online)
#   2. waits until the port answers, reads the password (demo: 123456, real: the file the application wrote)
#   3. tools/remote-browser-test.js drives Edge on an iPhone-sized screen (screenshots as "ZWSHOT" lines, like the other scripts)
#   4. a screenshot of the iPhone tab of the application itself (the QR codes can be read back from it)
#   5. closes the application like the cross of the window: the port must not answer any more (the remote stops with the program)
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [ValidateSet('demo', 'real')][string]$Mode = 'demo',
    [int]$Port = 8765,
    [string]$ShotName = 'remote'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'zw-common.ps1')
$cfg = Join-Path $env:APPDATA 'ZerkiWatch'
$log = Join-Path $cfg 'app.log'
$cfgFile = Join-Path $cfg 'config.txt'
if (Test-Path $log) { Remove-Item $log -Force }
if (Test-Path $cfgFile) { Remove-Item $cfgFile -Force }

function Test-Port([int]$Number) {
    try {
        $c = New-Object System.Net.Sockets.TcpClient
        $c.Connect('127.0.0.1', $Number)
        $c.Close()
        return $true
    } catch { return $false }
}

if (Test-Port $Port) { Write-Host ('FAIL  something already answers on port ' + $Port); exit 1 }

if ($Mode -eq 'demo') { $argList = @('--demo', '--remote', '--remote-port', "$Port", '--lang', 'fr', '--tab', 'iphone', '--no-bar', '--quit-on-close') }
else { $argList = @('--remote-port', "$Port", '--lang', 'fr', '--tab', 'iphone', '--no-bar', '--no-welcome', '--quit-on-close') }
Write-Host ('Starting ' + $Exe + ' ' + ($argList -join ' '))
$p = Start-Process -FilePath $Exe -ArgumentList $argList -WorkingDirectory (Split-Path -Parent $Exe) -PassThru
$fail = 0

# the port answers (the certificate authority and the first certificate are made at the first start: a few seconds)
$up = $false
$until = (Get-Date).AddSeconds(40)
while (((Get-Date) -lt $until) -and (-not $p.HasExited)) {
    if (Test-Port $Port) { $up = $true; break }
    Start-Sleep -Milliseconds 500
}
if ($up) { Write-Host ('ok    the remote answers on port ' + $Port + ' ' + [int]((Get-Date) - $p.StartTime).TotalSeconds + ' s after the start') }
else { Write-Host ('FAIL  nothing answers on port ' + $Port + ' (application ' + $(if ($p.HasExited) { 'stopped, code ' + $p.ExitCode } else { 'running' }) + ')'); $fail++ }

# the password
$pin = '123456'
if ($Mode -eq 'real') {
    $file = Join-Path $cfg 'password.txt'
    $until = (Get-Date).AddSeconds(15)
    while (((Get-Date) -lt $until) -and (-not (Test-Path $file))) { Start-Sleep -Milliseconds 500 }
    if (Test-Path $file) { $pin = (Get-Content $file -Raw -Encoding UTF8).Trim(); Write-Host ('ok    password.txt written by the application (' + $pin.Length + ' characters)') }
    else { Write-Host 'FAIL  no password.txt'; $fail++ }
}

if ($up) {
    # playwright-core only: the browser is the Edge of the runner
    # (Windows PowerShell 5.1 turns any line a program writes on its error output into an error that stops the script: 'Continue' keeps going, the exit code tells)
    $work = Join-Path $env:RUNNER_TEMP 'zw-browser'
    New-Item -ItemType Directory -Force -Path $work | Out-Null
    $eap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    Push-Location $work
    if (-not (Test-Path (Join-Path $work 'package.json'))) { npm init -y | Out-Null }
    npm install --no-audit --no-fund --loglevel=error playwright-core@1.52.0
    $npmExit = $LASTEXITCODE
    Pop-Location
    if ($npmExit -ne 0) { Write-Host ('FAIL  npm install playwright-core (code ' + $npmExit + ')'); $fail++ }
    $env:NODE_PATH = Join-Path $work 'node_modules'
    node (Join-Path $PSScriptRoot 'remote-browser-test.js') "https://127.0.0.1:$Port" $pin $ShotName $Mode
    $nodeExit = $LASTEXITCODE
    $ErrorActionPreference = $eap
    if ($nodeExit -ne 0) { Write-Host ('FAIL  the browser test failed (code ' + $nodeExit + ')'); $fail++ }
}

if (-not $p.HasExited) {
    Write-ZwWindows $p.Id
    # the tab of the application itself, two seconds later (the remote has been running for a while: address, password, last connection)
    Start-Sleep -Seconds 2
    Write-ZwShot ($ShotName + '-tab') $p.Id 'ZerkiWatch' 1 0
}

Write-Host '--- app.log ---'
if (Test-Path $log) { Get-Content $log -Encoding UTF8 | ForEach-Object { Write-Host $_ } } else { Write-Host '(no app.log)' }
Write-Host '---'

if (-not $p.HasExited) {
    $main = Find-ZwWindow $p.Id 'ZerkiWatch' $false
    if ($main -ne $null) { Close-ZwWindow $main } else { [void]$p.CloseMainWindow() }
    $until = (Get-Date).AddSeconds(8)
    while (((Get-Date) -lt $until) -and (-not $p.HasExited)) { Start-Sleep -Milliseconds 250 }
    if ($p.HasExited) {
        if ($p.ExitCode -eq 0) { Write-Host 'ok    the application ended by itself after the close request (exit code 0)' }
        else { Write-Host ('FAIL  the application did not end cleanly after the close request (exit code ' + $p.ExitCode + ')'); $fail++ }
    }
    else { Write-Host 'FAIL  the application is still running after the close request'; $fail++; $p.Kill() }
    if (Test-Path $log) { Write-Host '--- app.log (after the close request, last lines) ---'; Get-Content $log -Tail 12 -Encoding UTF8 | ForEach-Object { Write-Host $_ } }
}
if ($up) {
    Start-Sleep -Seconds 1
    if (Test-Port $Port) { Write-Host ('FAIL  port ' + $Port + ' still answers after the application ended'); $fail++ }
    else { Write-Host ('ok    port ' + $Port + ' does not answer any more: the remote stopped with the program') }
}
if (Test-Path $cfgFile) { Remove-Item $cfgFile -Force }
if ($fail -gt 0) { Write-Host ('SMOKE REMOTE FAILED: ' + $fail); exit 1 }
Write-Host 'SMOKE REMOTE OK'
