# tools/smoke-hover.ps1 - experiment on the CI runner: which way makes the bar react to the mouse BEFORE the first click (hover, tooltip)?
# Starts ZerkiWatch once per variant (environment variable ZW_BAR_PROBE = 0 .. 6), moves the mouse over the RAM gauge,
# waits, and takes a close-up photo (lines "ZWSHOT hover-<n> ..."). Always exits 0: the photos are to be looked at.
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [int[]]$Variants = @(0, 1, 2, 3, 4, 5, 6)
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'zw-common.ps1')
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class ZwHover {
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
    public static void MoveTo(int x, int y) {
        SetCursorPos(x, y);
        int w = GetSystemMetrics(0), h = GetSystemMetrics(1);
        mouse_event(0x0001 | 0x8000, (uint)Math.Round(x * 65535.0 / (w - 1)), (uint)Math.Round(y * 65535.0 / (h - 1)), 0, UIntPtr.Zero);
    }
}
'@
[void][ZwHover]::SetProcessDPIAware()
$cfg = Join-Path $env:APPDATA 'ZerkiWatch'
$log = Join-Path $cfg 'app.log'
$cfgFile = Join-Path $cfg 'config.txt'
$wd = Split-Path -Parent $Exe
foreach ($v in $Variants) {
    Write-Host ('=== variant ' + $v + ' ===')
    if (Test-Path $log) { Remove-Item $log -Force }
    if (Test-Path $cfgFile) { Remove-Item $cfgFile -Force }
    $env:ZW_BAR_PROBE = [string]$v
    [void][ZwHover]::MoveTo(5, 5)
    $p = Start-Process -FilePath $Exe -ArgumentList @('--demo', '--bar', '--tray', '--quit-on-close', '--lang', 'fr') -WorkingDirectory $wd -PassThru
    Start-Sleep -Seconds 7
    $bar = Find-ZwWindow $p.Id 'ZerkiWatch - bar'
    if ($bar -eq $null) { Write-Host 'FAIL  no bar'; try { $p.Kill() } catch { }; continue }
    $x = $bar.Left + 520
    $y = $bar.Top + [int]($bar.Height / 2)
    [ZwHover]::MoveTo($x - 30, $y)
    Start-Sleep -Milliseconds 200
    [ZwHover]::MoveTo($x, $y + 1)
    Start-Sleep -Seconds 2
    Write-Host ('foreground window: ' + [ZwHover]::GetForegroundWindow())
    Write-ZwShot ('hover-' + $v) $p.Id 'ZerkiWatch - bar' 2 50
    if (Test-Path $log) { Get-Content $log -Encoding UTF8 | Where-Object { $_ -match 'probe|floating window shown' } | ForEach-Object { Write-Host $_ } }
    try { $p.Kill() } catch { }
    [void]$p.WaitForExit(5000)
    [void][ZwHover]::MoveTo(5, 5)
    Start-Sleep -Seconds 1
}
$env:ZW_BAR_PROBE = ''
if (Test-Path $cfgFile) { Remove-Item $cfgFile -Force }
Write-Host 'HOVER PROBE DONE'
