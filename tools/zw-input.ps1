# tools/zw-input.ps1 - drives the mouse and the keyboard like a person, for the smoke tests of the floating windows
# (dot-sourced, Windows PowerShell 5.1 on the CI runner). The cursor goes there AND the system receives a real mouse movement,
# the clicks, the wheel and the keys are the same calls as a real mouse and keyboard (SetCursorPos, mouse_event, keybd_event).
Add-Type @'
using System;
using System.Runtime.InteropServices;
using System.Threading;
public static class ZwInput {
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out Pt p);
    [StructLayout(LayoutKind.Sequential)] public struct Pt { public int X, Y; }
    public const uint EvMove = 0x0001, EvAbsolute = 0x8000, LEFTDOWN = 0x0002, LEFTUP = 0x0004, RIGHTDOWN = 0x0008, RIGHTUP = 0x0010, WHEEL = 0x0800;

    // The cursor goes there AND the system receives a real mouse movement (applications that read pointer input, like WinUI, only see the second).
    public static void MoveTo(int x, int y) {
        SetCursorPos(x, y);
        int w = GetSystemMetrics(0), h = GetSystemMetrics(1);
        uint ax = (uint)Math.Round(x * 65535.0 / (w - 1));
        uint ay = (uint)Math.Round(y * 65535.0 / (h - 1));
        mouse_event(EvMove | EvAbsolute, ax, ay, 0, UIntPtr.Zero);
    }

    public static void Move(int x, int y) { MoveTo(x, y); Thread.Sleep(120); }

    // Moves the pointer like a hand does: many small steps, slow at both ends (a jump gives the application one single movement, which a person never produces).
    public static void Glide(int x, int y) {
        Pt from; GetCursorPos(out from);
        int steps = 24;
        for (int i = 1; i <= steps; i++) {
            double t = (double)i / steps;
            double e = t * t * (3 - 2 * t);
            MoveTo((int)Math.Round(from.X + (x - from.X) * e), (int)Math.Round(from.Y + (y - from.Y) * e));
            Thread.Sleep(15);
        }
        Thread.Sleep(150);
    }

    public static void Click(int x, int y) {
        MoveTo(x, y); Thread.Sleep(150);
        mouse_event(LEFTDOWN, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(80);
        mouse_event(LEFTUP, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(150);
    }

    public static void DoubleClick(int x, int y) {
        Click(x, y); Thread.Sleep(60); Click(x, y);
    }

    public static void RightClick(int x, int y) {
        MoveTo(x, y); Thread.Sleep(150);
        mouse_event(RIGHTDOWN, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(80);
        mouse_event(RIGHTUP, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(150);
    }

    public static void Drag(int x, int y, int dx, int dy) {
        MoveTo(x, y); Thread.Sleep(200);
        mouse_event(LEFTDOWN, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(200);
        int steps = 14;
        for (int i = 1; i <= steps; i++) { MoveTo(x + dx * i / steps, y + dy * i / steps); Thread.Sleep(40); }
        Thread.Sleep(200);
        mouse_event(LEFTUP, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(200);
    }

    // The wheel alone (a positive number of notches scrolls up, a negative one scrolls down).
    // Not called "Wheel": PowerShell finds members without looking at the case and would take the constant WHEEL.
    public static void ScrollBy(int x, int y, int notches) {
        MoveTo(x, y); Thread.Sleep(200);
        for (int i = 0; i < Math.Abs(notches); i++) {
            mouse_event(WHEEL, 0, 0, unchecked((uint)(notches > 0 ? 120 : -120)), UIntPtr.Zero);
            Thread.Sleep(50);
        }
        Thread.Sleep(300);
    }

    public static void CtrlWheel(int x, int y, int notches) {
        MoveTo(x, y); Thread.Sleep(200);
        keybd_event(0x11, 0, 0, UIntPtr.Zero); Thread.Sleep(100);
        for (int i = 0; i < Math.Abs(notches); i++) {
            mouse_event(WHEEL, 0, 0, unchecked((uint)(notches > 0 ? 120 : -120)), UIntPtr.Zero);
            Thread.Sleep(120);
        }
        keybd_event(0x11, 0, 2, UIntPtr.Zero); Thread.Sleep(200);
    }

    public static void Key(byte vk) {
        keybd_event(vk, 0, 0, UIntPtr.Zero); Thread.Sleep(60);
        keybd_event(vk, 0, 2, UIntPtr.Zero); Thread.Sleep(200);
    }

    // A keyboard shortcut: the modifier keys go down, then the key, then everything goes up again, like fingers do (Ctrl = 0x11, Alt = 0x12, Shift = 0x10).
    public static void Chord(byte[] modifiers, byte vk) {
        foreach (byte m in modifiers) { keybd_event(m, 0, 0, UIntPtr.Zero); Thread.Sleep(60); }
        keybd_event(vk, 0, 0, UIntPtr.Zero); Thread.Sleep(80);
        keybd_event(vk, 0, 2, UIntPtr.Zero); Thread.Sleep(60);
        for (int i = modifiers.Length - 1; i >= 0; i--) { keybd_event(modifiers[i], 0, 2, UIntPtr.Zero); Thread.Sleep(60); }
        Thread.Sleep(200);
    }
}
'@
[void][ZwInput]::SetProcessDPIAware()
