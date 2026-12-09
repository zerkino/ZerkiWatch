# tools/smoke-app.ps1 - starts the published ZerkiWatch.exe (C# / WinUI 3) once on the CI runner (Windows PowerShell 5.1),
# waits, checks that it is still alive, prints its own log (app.log), the Windows error events of the last minutes
# and a screenshot of its window as PNG in base64 (lines "ZWSHOT <n> <data>"), so that the result can be read in the job log.
# Exit 1 when the application is not running at the end of the wait.
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [int]$Wait = 15,
    [string]$ShotName = 'main',
    [string]$AppArgs = ''   # one string, split on spaces (a powershell -File call cannot pass an array)
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class ZwWin {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
}
'@
$cfg = Join-Path $env:APPDATA 'ZerkiWatch'
$log = Join-Path $cfg 'app.log'
if (Test-Path $log) { Remove-Item $log -Force }
$argList = @($AppArgs -split '\s+' | Where-Object { $_ -ne '' })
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
Write-Host ('window title: [' + $p.MainWindowTitle + ']  handle: ' + $p.MainWindowHandle)
if ((-not $p.HasExited) -and ($p.MainWindowHandle -eq [IntPtr]::Zero)) { Write-Host 'FAIL  no main window'; $fail++ }

# screenshot: whole virtual screen, cropped to the window when its rectangle is known
try {
    $scr = [System.Windows.Forms.SystemInformation]::VirtualScreen
    Write-Host ('screen: ' + $scr.Width + 'x' + $scr.Height)
    $bmp = New-Object System.Drawing.Bitmap -ArgumentList $scr.Width, $scr.Height
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($scr.Left, $scr.Top, 0, 0, $bmp.Size)
    $g.Dispose()
    $out = $bmp
    if ((-not $p.HasExited) -and ($p.MainWindowHandle -ne [IntPtr]::Zero)) {
        $r = New-Object ZwWin+RECT
        if ([ZwWin]::GetWindowRect($p.MainWindowHandle, [ref]$r)) {
            $x = [Math]::Max(0, $r.Left - $scr.Left); $y = [Math]::Max(0, $r.Top - $scr.Top)
            $w = [Math]::Min($r.Right - $r.Left, $scr.Width - $x); $h = [Math]::Min($r.Bottom - $r.Top, $scr.Height - $y)
            Write-Host ('window rectangle: ' + $x + ',' + $y + ' ' + $w + 'x' + $h)
            if (($w -gt 50) -and ($h -gt 50)) { $out = $bmp.Clone((New-Object System.Drawing.Rectangle -ArgumentList $x, $y, $w, $h), $bmp.PixelFormat) }
        }
    }
    $png = Join-Path $env:RUNNER_TEMP ('zw-' + $ShotName + '.png')
    if (-not $env:RUNNER_TEMP) { $png = Join-Path ([IO.Path]::GetTempPath()) ('zw-' + $ShotName + '.png') }
    $out.Save($png, [System.Drawing.Imaging.ImageFormat]::Png)
    $b64 = [Convert]::ToBase64String([IO.File]::ReadAllBytes($png))
    Write-Host ('screenshot ' + $ShotName + ': ' + $out.Width + 'x' + $out.Height + ', ' + $b64.Length + ' base64 characters')
    $n = 0
    for ($i = 0; $i -lt $b64.Length; $i += 3000) {
        $len = [Math]::Min(3000, $b64.Length - $i)
        Write-Host ('ZWSHOT ' + $ShotName + ' ' + $n + ' ' + $b64.Substring($i, $len))
        $n++
    }
    Write-Host ('ZWSHOT-END ' + $ShotName + ' ' + $n)
} catch { Write-Host ('screenshot failed: ' + $_.Exception.Message) }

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
    [void]$p.CloseMainWindow()
    $until = (Get-Date).AddSeconds(5)
    while (((Get-Date) -lt $until) -and (-not $p.HasExited)) { Start-Sleep -Milliseconds 250 }
    if ($p.HasExited) { Write-Host ('ok    the application ended by itself after the close request (exit code ' + $p.ExitCode + ')') }
    else { Write-Host 'note  the application is still running after the close request (normal: it stays near the clock); ending it'; $p.Kill() }
    if (Test-Path $log) { Write-Host '--- app.log (last lines) ---'; Get-Content $log -Tail 5 -Encoding UTF8 | ForEach-Object { Write-Host $_ } }
}
if ($fail -gt 0) { Write-Host ('SMOKE TEST FAILED: ' + $fail); exit 1 }
Write-Host 'SMOKE TEST OK'
