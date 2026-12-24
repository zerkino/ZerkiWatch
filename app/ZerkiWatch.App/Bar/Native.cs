using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using ZerkiWatch.Core.Bar;

namespace ZerkiWatch.Bar;

/// <summary>The few Windows calls that the floating windows need (plain calls, no extra library).</summary>
internal static class Native
{
    private const int GwlWndProc = -4;
    private const int GwlStyle = -16;
    private const int GwlExStyle = -20;
    private const long WsPopup = 0x80000000L;
    private const long WsCaption = 0x00C00000L;
    private const long WsThickFrame = 0x00040000L;
    private const long WsSysMenu = 0x00080000L;
    private const long WsMinimizeBox = 0x00020000L;
    private const long WsMaximizeBox = 0x00010000L;
    private const uint WmNcDestroy = 0x0082;
    private const uint WmNcCalcSize = 0x0083;
    private const uint WmNcPaint = 0x0085;
    private const uint WmNcActivate = 0x0086;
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
    private static extern bool GetClientRect(IntPtr hwnd, out Rect rect);

    private delegate IntPtr WindowProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", EntryPoint = "CallWindowProcW")]
    private static extern IntPtr CallWindowProc(IntPtr previous, IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", EntryPoint = "DefWindowProcW")]
    private static extern IntPtr DefWindowProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    public static extern uint GetDoubleClickTime();

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    /// <summary>True while the main button of the mouse (the left one, or the right one for a left-handed setup) is held down, as the system sees it.</summary>
    public static bool PrimaryButtonDown()
    {
        const int SmSwapButton = 23;
        const int VkLButton = 0x01;
        const int VkRButton = 0x02;
        int key = GetSystemMetrics(SmSwapButton) != 0 ? VkRButton : VkLButton;
        return (GetAsyncKeyState(key) & 0x8000) != 0;
    }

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

    // The window procedures that were in place before ours, by window (the program lives as long as these windows).
    private static readonly Dictionary<IntPtr, IntPtr> Previous = new();
    private static readonly WindowProc NoFrameProc = NoFrame;

    /// <summary>
    /// No button in the taskbar, no place in Alt+Tab, and a click on the window never takes the focus away from the program in use.
    /// No frame of any kind either: the Windows setup of the robot drew a raised edge of 3 pixels around a window that had lost its title bar
    /// (and took 3 pixels of the content on each side). WinUI gives the window a dialog frame style again and again, so the styles do not
    /// hold: the frame is refused at its root, the window procedure says that the whole window is the client area (see NoFrame).
    /// </summary>
    public static void MakeToolWindow(IntPtr hwnd)
    {
        long ex = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64() & 0xFFFFFFFFL;
        ex |= WsExToolWindow | WsExNoActivate;
        SetWindowLongPtr(hwnd, GwlExStyle, new IntPtr(unchecked((int)(uint)ex)));
        try
        {
            IntPtr mine = Marshal.GetFunctionPointerForDelegate(NoFrameProc);
            IntPtr old = SetWindowLongPtr(hwnd, GwlWndProc, mine);
            if (old != IntPtr.Zero && old != mine)
            {
                lock (Previous) Previous[hwnd] = old;
            }
        }
        catch (Exception)
        {
            // without it the window styles below are the only protection
        }
        StripFrame(hwnd);
    }

    /// <summary>Takes the frame styles away (title bar, sizing border, edges) and tells the window to recompute its frame.</summary>
    private static void StripFrame(IntPtr hwnd)
    {
        long ex = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64() & 0xFFFFFFFFL;
        ex &= ~(WsExDlgModalFrame | WsExWindowEdge | WsExClientEdge | WsExStaticEdge);
        SetWindowLongPtr(hwnd, GwlExStyle, new IntPtr(unchecked((int)(uint)ex)));
        long style = GetWindowLongPtr(hwnd, GwlStyle).ToInt64() & 0xFFFFFFFFL;
        style &= ~(WsCaption | WsThickFrame | WsSysMenu | WsMinimizeBox | WsMaximizeBox);
        style |= WsPopup;
        SetWindowLongPtr(hwnd, GwlStyle, new IntPtr(unchecked((int)(uint)style)));
        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoZOrder | SwpNoActivate | SwpFrameChanged);
    }

    /// <summary>Styles and sizes of the window, for the log ("window" is the whole window, "client" the part that holds the content: they must be the same).</summary>
    public static string Describe(IntPtr hwnd)
    {
        try
        {
            long style = GetWindowLongPtr(hwnd, GwlStyle).ToInt64() & 0xFFFFFFFFL;
            long ex = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64() & 0xFFFFFFFFL;
            GetWindowRect(hwnd, out Rect w);
            GetClientRect(hwnd, out Rect c);
            return "style=0x" + style.ToString("X8") + " exstyle=0x" + ex.ToString("X8")
                + " window=" + (w.Right - w.Left) + "x" + (w.Bottom - w.Top)
                + " client=" + (c.Right - c.Left) + "x" + (c.Bottom - c.Top);
        }
        catch (Exception)
        {
            return "unknown";
        }
    }

    /// <summary>Window procedure placed in front of the one of the window: the whole window is the client area, nothing is drawn around it.</summary>
    private static IntPtr NoFrame(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam)
    {
        IntPtr previous;
        lock (Previous)
        {
            if (!Previous.TryGetValue(hwnd, out previous)) previous = IntPtr.Zero;
        }
        try
        {
            switch (message)
            {
                case WmNcCalcSize:
                    return IntPtr.Zero;   // no border: the client area is the whole window
                case WmNcPaint:
                    return IntPtr.Zero;   // and nothing to draw around it
                case WmNcActivate:
                    lParam = new IntPtr(-1);   // do not repaint the frame when the window is (de)activated
                    break;
                case WmNcDestroy:
                    lock (Previous) Previous.Remove(hwnd);
                    break;
            }
            return previous == IntPtr.Zero ? DefWindowProc(hwnd, message, wParam, lParam) : CallWindowProc(previous, hwnd, message, wParam, lParam);
        }
        catch (Exception)
        {
            return DefWindowProc(hwnd, message, wParam, lParam);
        }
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

    /// <summary>The taskbar of the main screen: its rectangle and the left edge of its notification area (icons and clock), in pixels. Null when Windows does not tell.</summary>
    public static (PxRect Bar, int? NotifyLeft)? Taskbar()
    {
        try
        {
            IntPtr taskbar = FindWindow("Shell_TrayWnd", null);
            if (taskbar == IntPtr.Zero || !GetWindowRect(taskbar, out Rect r)) return null;
            int? notify = null;
            IntPtr tray = FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
            if (tray != IntPtr.Zero && GetWindowRect(tray, out Rect t)) notify = t.Left;
            return (new PxRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top), notify);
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
