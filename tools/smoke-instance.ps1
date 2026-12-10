# tools/smoke-instance.ps1 - one ZerkiWatch at a time, on the CI runner (Windows PowerShell 5.1):
#   1. start ZerkiWatch.exe hidden near the clock ("tray", like the start with Windows does): it must stay alive and show no window
#   2. start it a second time: the second one must end by itself, and the first one must show its window
#   3. screenshot of that window (PNG in base64, lines "ZWSHOT <name> <n> <data>"), then the log of the program
# Exit 1 when one of these does not happen.
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [string]$ShotName = 'instance'
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class ZwWin2 {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
}
'@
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
if ((-not $p1.HasExited) -and ($p1.MainWindowHandle -ne [IntPtr]::Zero)) { Write-Host 'FAIL  a window is visible although the start was hidden'; $fail++ }
elseif (-not $p1.HasExited) { Write-Host 'ok    no window is visible (hidden start)' }

Write-Host 'step 2: second start'
$p2 = Start-Process -FilePath $Exe -ArgumentList @('--lang', 'fr', '--quit-on-close') -WorkingDirectory $wd -PassThru
$until = (Get-Date).AddSeconds(20)
while (((Get-Date) -lt $until) -and (-not $p2.HasExited)) { Start-Sleep -Milliseconds 300 }
if ($p2.HasExited) { Write-Host ('ok    the second start ended by itself (exit code ' + $p2.ExitCode + ')') }
else { Write-Host 'FAIL  the second start is still running'; $fail++; try { $p2.Kill() } catch { } }

Start-Sleep -Seconds 4
$p1.Refresh()
if ($p1.HasExited) { Write-Host ('FAIL  the first start has ended, exit code ' + $p1.ExitCode); $fail++ }
elseif ($p1.MainWindowHandle -eq [IntPtr]::Zero) { Write-Host 'FAIL  the first start did not show its window when the second one asked'; $fail++ }
else { Write-Host ('ok    the first start shows its window now (title [' + $p1.MainWindowTitle + '])') }

# screenshot of the window
try {
    $scr = [System.Windows.Forms.SystemInformation]::VirtualScreen
    $bmp = New-Object System.Drawing.Bitmap -ArgumentList $scr.Width, $scr.Height
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($scr.Left, $scr.Top, 0, 0, $bmp.Size)
    $g.Dispose()
    $out = $bmp
    if ((-not $p1.HasExited) -and ($p1.MainWindowHandle -ne [IntPtr]::Zero)) {
        $r = New-Object ZwWin2+RECT
        if ([ZwWin2]::GetWindowRect($p1.MainWindowHandle, [ref]$r)) {
            $x = [Math]::Max(0, $r.Left - $scr.Left); $y = [Math]::Max(0, $r.Top - $scr.Top)
            $w = [Math]::Min($r.Right - $r.Left, $scr.Width - $x); $h = [Math]::Min($r.Bottom - $r.Top, $scr.Height - $y)
            if (($w -gt 50) -and ($h -gt 50)) { $out = $bmp.Clone((New-Object System.Drawing.Rectangle -ArgumentList $x, $y, $w, $h), $bmp.PixelFormat) }
        }
    }
    $png = Join-Path ([IO.Path]::GetTempPath()) ('zw-' + $ShotName + '.png')
    $out.Save($png, [System.Drawing.Imaging.ImageFormat]::Png)
    $b64 = [Convert]::ToBase64String([IO.File]::ReadAllBytes($png))
    Write-Host ('screenshot ' + $ShotName + ': ' + $out.Width + 'x' + $out.Height)
    $n = 0
    for ($i = 0; $i -lt $b64.Length; $i += 3000) {
        $len = [Math]::Min(3000, $b64.Length - $i)
        Write-Host ('ZWSHOT ' + $ShotName + ' ' + $n + ' ' + $b64.Substring($i, $len))
        $n++
    }
} catch { Write-Host ('screenshot failed: ' + $_.Exception.Message) }

Write-Host '--- app.log ---'
if (Test-Path $log) { Get-Content $log -Encoding UTF8 | ForEach-Object { Write-Host $_ } } else { Write-Host '(no app.log)' }
Write-Host '---'

if (-not $p1.HasExited) {
    [void]$p1.CloseMainWindow()
    $until = (Get-Date).AddSeconds(5)
    while (((Get-Date) -lt $until) -and (-not $p1.HasExited)) { Start-Sleep -Milliseconds 250 }
    if (-not $p1.HasExited) { Write-Host 'note  still running after the close request; ending it'; $p1.Kill() }
}
if ($fail -gt 0) { Write-Host ('INSTANCE TEST FAILED: ' + $fail); exit 1 }
Write-Host 'INSTANCE TEST OK'
