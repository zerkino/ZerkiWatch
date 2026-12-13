using System;
using System.Runtime.InteropServices;

namespace ZerkiWatch.Bar;

/// <summary>The few Windows calls that the floating windows need (plain calls, no extra library).</summary>
internal static class Native
{
    private const int GwlStyle = -16;
    private const int GwlExStyle = -20;
    private const long WsCaption = 0x00C00000L;
    private const long WsThickFrame = 0x00040000L;
    private const long WsExDlgModalFrame = 0x00000001L;
    private const long WsExToolWindow = 0x00000080L;
    private const long WsExWindowEdge = 0x00000100L;
    private const long WsExClientEdge = 0x00000200L;
    private const long WsExStaticEdge = 0x00020000L;
    private const long WsExNoActivate = 0x08000000L;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpFrameChanged = 0x0020;
    private const int SwHide = 0;
    private const int SwShowNoActivate = 4;
    private const int DwmWindowCornerPreference = 33;
    private const int DwmBorderColor = 34;
    private static readonly IntPtr HwndTopmost = new(-1);
    private static readonly IntPtr HwndNoTopmost = new(-2);

    [StructLayout(LayoutKind.Sequential)]
    public struct Pt
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hwnd, int command);

    [DllImport("user32.dll")]
    public static extern bool GetCursorPos(out Pt point);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string className, string? title);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string? title);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    public static extern uint GetDoubleClickTime();

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int ellipseWidth, int ellipseHeight);

    [DllImport("user32.dll")]
    private static extern int SetWindowRgn(IntPtr hwnd, IntPtr region, bool redraw);

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);

    public static bool IsWindows11 => Environment.OSVersion.Version.Build >= 22000;

    /// <summary>Zoom of the screen where the window is (1 = 100 %, 1.5 = 150 %).</summary>
    public static double Dpi(IntPtr hwnd)
    {
        uint dpi = GetDpiForWindow(hwnd);
        return dpi == 0 ? 1.0 : dpi / 96.0;
    }

    /// <summary>
    /// No button in the taskbar, no place in Alt+Tab, and a click on the window never takes the focus away from the program in use.
    /// No frame of any kind either (some Windows setups would draw a raised edge around a window that has lost its title bar).
    /// </summary>
    public static void MakeToolWindow(IntPtr hwnd)
    {
        long ex = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64();
        ex |= WsExToolWindow | WsExNoActivate;
        ex &= ~(WsExDlgModalFrame | WsExWindowEdge | WsExClientEdge | WsExStaticEdge);
        SetWindowLongPtr(hwnd, GwlExStyle, new IntPtr(ex));
        long style = GetWindowLongPtr(hwnd, GwlStyle).ToInt64();
        style &= ~(WsCaption | WsThickFrame);
        SetWindowLongPtr(hwnd, GwlStyle, new IntPtr(style));
        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoZOrder | SwpNoActivate | SwpFrameChanged);
    }

    /// <summary>Left edge of the notification area of the taskbar (icons and clock) on the main screen, in pixels; null when Windows does not tell.</summary>
    public static int? TrayLeft()
    {
        try
        {
            IntPtr taskbar = FindWindow("Shell_TrayWnd", null);
            if (taskbar == IntPtr.Zero) return null;
            IntPtr tray = FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
            if (tray == IntPtr.Zero) return null;
            return GetWindowRect(tray, out Rect r) ? r.Left : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Windows 11: rounded corners drawn by the system and no frame line. Older Windows ignore the request (see RoundRegion).</summary>
    public static void SmoothFrame(IntPtr hwnd)
    {
        try
        {
            int round = 2;   // DWMWCP_ROUND
            DwmSetWindowAttribute(hwnd, DwmWindowCornerPreference, ref round, sizeof(int));
            int none = unchecked((int)0xFFFFFFFE);   // DWMWA_COLOR_NONE
            DwmSetWindowAttribute(hwnd, DwmBorderColor, ref none, sizeof(int));
        }
        catch (Exception)
        {
            // an old Windows without these options: the window simply keeps its square corners
        }
    }

    /// <summary>Windows 10: cuts the corners of the window itself (Windows 11 does it better by itself).</summary>
    public static void RoundRegion(IntPtr hwnd, int width, int height, int radius)
    {
        if (IsWindows11) return;
        try
        {
            IntPtr region = CreateRoundRectRgn(0, 0, width + 1, height + 1, radius * 2, radius * 2);
            SetWindowRgn(hwnd, region, true);   // the window owns the region from now on
        }
        catch (Exception)
        {
            // keeps its square corners
        }
    }

    public static void ShowNoActivate(IntPtr hwnd) => ShowWindow(hwnd, SwShowNoActivate);

    public static void Hide(IntPtr hwnd) => ShowWindow(hwnd, SwHide);

    /// <summary>Above all the other windows (or back to the normal level) without taking the focus.</summary>
    public static void Raise(IntPtr hwnd, bool top)
    {
        SetWindowPos(hwnd, top ? HwndTopmost : HwndNoTopmost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
    }

    /// <summary>A game, a film or a presentation uses the whole screen: the bar must not hide a part of it.</summary>
    public static bool FullScreenAppRunning()
    {
        try
        {
            if (SHQueryUserNotificationState(out int state) != 0) return false;
            return state == 2 || state == 3 || state == 4;   // busy (full screen), Direct3D full screen, presentation mode
        }
        catch (Exception)
        {
            return false;
        }
    }
}
