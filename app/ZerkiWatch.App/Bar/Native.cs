using System;
using System.Runtime.InteropServices;

namespace ZerkiWatch.Bar;

/// <summary>The few Windows calls that the floating windows need (plain calls, no extra library).</summary>
internal static class Native
{
    private const int GwlExStyle = -20;
    private const long WsExToolWindow = 0x00000080L;
    private const long WsExNoActivate = 0x08000000L;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;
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

    /// <summary>No button in the taskbar, no place in Alt+Tab, and a click on the window never takes the focus away from the program in use.</summary>
    public static void MakeToolWindow(IntPtr hwnd)
    {
        long style = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64();
        style |= WsExToolWindow | WsExNoActivate;
        SetWindowLongPtr(hwnd, GwlExStyle, new IntPtr(style));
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
