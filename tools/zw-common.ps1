# tools/zw-common.ps1 - shared by the smoke scripts of the C# version (dot-sourced, Windows PowerShell 5.1 on the CI runner):
#   - finds the windows of a process by their title (the program has several: ZerkiWatch, ZerkiWatch - bar, ZerkiWatch - widget),
#     because Process.MainWindowHandle may give any of them
#   - takes a screenshot (whole screen or one window, optionally enlarged) and prints it as text: lines "ZWSHOT <name> <n> <data>"
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class ZwWin {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    public delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int max);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);

    public static List<IntPtr> Windows(int pid) {
        List<IntPtr> list = new List<IntPtr>();
        EnumWindows(delegate(IntPtr h, IntPtr l) {
            uint p;
            GetWindowThreadProcessId(h, out p);
            if ((int)p == pid) list.Add(h);
            return true;
        }, IntPtr.Zero);
        return list;
    }

    public static string Title(IntPtr h) {
        StringBuilder sb = new StringBuilder(256);
        GetWindowText(h, sb, 256);
        return sb.ToString();
    }
}
'@

# the windows of a process that have a title: Handle, Title, Visible, Left, Top, Width, Height
function Get-ZwWindows([int]$Id) {
    $list = @()
    foreach ($h in [ZwWin]::Windows($Id)) {
        $t = [ZwWin]::Title($h)
        if ($t -eq '') { continue }
        $r = New-Object ZwWin+RECT
        [void][ZwWin]::GetWindowRect($h, [ref]$r)
        $list += [pscustomobject]@{
            Handle = $h; Title = $t; Visible = [ZwWin]::IsWindowVisible($h)
            Left = $r.Left; Top = $r.Top; Width = ($r.Right - $r.Left); Height = ($r.Bottom - $r.Top)
        }
    }
    return $list
}

# the window with exactly this title (null when there is none); by default only a window that is shown
function Find-ZwWindow([int]$Id, [string]$Title, [bool]$VisibleOnly = $true) {
    foreach ($w in (Get-ZwWindows $Id)) {
        if ($w.Title -ne $Title) { continue }
        if ($VisibleOnly -and (-not $w.Visible)) { continue }
        return $w
    }
    return $null
}

function Write-ZwWindows([int]$Id) {
    Write-Host 'windows of the program:'
    foreach ($w in (Get-ZwWindows $Id)) {
        Write-Host ('  [' + $w.Title + '] visible=' + $w.Visible + ' at ' + $w.Left + ',' + $w.Top + ' size ' + $w.Width + 'x' + $w.Height)
    }
}

# Screenshot printed as text. $Title = '*' for the whole screen, else the window with that title is cut out
# ($Margin pixels of desktop are kept around it, $Zoom enlarges it without smoothing so that small things can be inspected).
function Write-ZwShot([string]$Name, [int]$Id, [string]$Title = '*', [int]$Zoom = 1, [int]$Margin = 0) {
    try {
        $scr = [System.Windows.Forms.SystemInformation]::VirtualScreen
        Write-Host ('screen: ' + $scr.Width + 'x' + $scr.Height)
        $bmp = New-Object System.Drawing.Bitmap -ArgumentList $scr.Width, $scr.Height
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.CopyFromScreen($scr.Left, $scr.Top, 0, 0, $bmp.Size)
        $g.Dispose()
        $out = $bmp
        if ($Title -ne '*') {
            $win = Find-ZwWindow $Id $Title
            if ($win -ne $null) {
                $x = [Math]::Max(0, $win.Left - $Margin - $scr.Left)
                $y = [Math]::Max(0, $win.Top - $Margin - $scr.Top)
                $w = [Math]::Min($win.Width + 2 * $Margin, $scr.Width - $x)
                $h = [Math]::Min($win.Height + 2 * $Margin, $scr.Height - $y)
                Write-Host ('window [' + $Title + '] rectangle: ' + $x + ',' + $y + ' ' + $w + 'x' + $h)
                if (($w -gt 10) -and ($h -gt 10)) { $out = $bmp.Clone((New-Object System.Drawing.Rectangle -ArgumentList $x, $y, $w, $h), $bmp.PixelFormat) }
            } else {
                Write-Host ('window [' + $Title + '] not found: whole screen')
            }
        }
        if ($Zoom -gt 1) {
            $bw = [int]($out.Width * $Zoom); $bh = [int]($out.Height * $Zoom)
            $big = New-Object System.Drawing.Bitmap -ArgumentList $bw, $bh
            $g2 = [System.Drawing.Graphics]::FromImage($big)
            $g2.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
            $g2.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half
            $g2.DrawImage($out, 0, 0, $bw, $bh)
            $g2.Dispose()
            $out = $big
        }
        $dir = $env:RUNNER_TEMP
        if (-not $dir) { $dir = [IO.Path]::GetTempPath() }
        $png = Join-Path $dir ('zw-' + $Name + '.png')
        $out.Save($png, [System.Drawing.Imaging.ImageFormat]::Png)
        $b64 = [Convert]::ToBase64String([IO.File]::ReadAllBytes($png))
        Write-Host ('screenshot ' + $Name + ': ' + $out.Width + 'x' + $out.Height + ', ' + $b64.Length + ' base64 characters')
        $n = 0
        for ($i = 0; $i -lt $b64.Length; $i += 3000) {
            $len = [Math]::Min(3000, $b64.Length - $i)
            Write-Host ('ZWSHOT ' + $Name + ' ' + $n + ' ' + $b64.Substring($i, $len))
            $n++
        }
        Write-Host ('ZWSHOT-END ' + $Name + ' ' + $n)
    } catch { Write-Host ('screenshot failed: ' + $_.Exception.Message) }
}

# asks a window to close (like the cross of the window)
function Close-ZwWindow($Window) {
    if ($Window -ne $null) { [void][ZwWin]::PostMessage($Window.Handle, 0x10, [IntPtr]::Zero, [IntPtr]::Zero) }
}
