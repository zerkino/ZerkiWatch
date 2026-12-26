using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using ZerkiWatch.Core.Diagnostics;

namespace ZerkiWatch.Tray;

/// <summary>One line of the menu near the clock (a separator, a plain line, a checked line or a sub-menu).</summary>
internal sealed class TrayMenuItem
{
    public int Id { get; init; }

    public string Text { get; init; } = "";

    public bool Checked { get; init; }

    public bool Enabled { get; init; } = true;

    public bool Separator { get; init; }

    public List<TrayMenuItem>? Children { get; init; }

    public static TrayMenuItem Line() => new() { Separator = true };
}

/// <summary>
/// The icon near the clock (notification area): green when Internet is on, red when it is cut, a tooltip, balloons and the right-click menu.
/// Plain Windows calls (Shell_NotifyIcon and a hidden window that receives the mouse messages): no extra library.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private const int WmApp = 0x8000;
    private const int TrayMessage = WmApp + 1;
    private const int WmLButtonDblClk = 0x0203;
    private const int WmRButtonUp = 0x0205;
    private const int WmHotkey = 0x0312;
    private const uint ModNoRepeat = 0x4000;   // a key held down presses the shortcut once, not twenty times
    private const int HotkeyId = 1;
    private const int WmNull = 0;
    private const int NimAdd = 0, NimModify = 1, NimDelete = 2;
    private const int NifMessage = 0x1, NifIcon = 0x2, NifTip = 0x4, NifInfo = 0x10;
    private const int NiifInfo = 0x1, NiifWarning = 0x2;
    private const uint MfString = 0x0, MfGrayed = 0x1, MfChecked = 0x8, MfPopup = 0x10, MfSeparator = 0x800;
    private const uint TpmRightButton = 0x2, TpmBottomAlign = 0x20, TpmReturnCmd = 0x100;

    private delegate IntPtr WndProcDelegate(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public int cbSize;
        public IntPtr hWnd;
        public int uID;
        public int uFlags;
        public int uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public int dwState;
        public int dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public int uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public int dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WndClassEx
    {
        public int cbSize;
        public int style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIcon(int message, ref NotifyIconData data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ushort RegisterClassEx(ref WndClassEx wc);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool UnregisterClass(string className, IntPtr instance);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(int exStyle, string className, string windowName, int style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern IntPtr DefWindowProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? name);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string name);

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool AppendMenu(IntPtr menu, uint flags, UIntPtr id, string? text);

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(IntPtr menu);

    [DllImport("user32.dll")]
    private static extern int TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr hwnd, IntPtr reserved);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Point point);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hwnd, int id);

    [DllImport("uxtheme.dll", EntryPoint = "#135")]
    private static extern int SetPreferredAppMode(int mode);

    [DllImport("uxtheme.dll", EntryPoint = "#136")]
    private static extern void FlushMenuThemes();

    private readonly string _className = "ZerkiWatchTray" + Guid.NewGuid().ToString("N");
    private readonly WndProcDelegate _wndProc;
    private readonly uint _taskbarCreated;
    private IntPtr _hwnd;
    private IntPtr _icon;
    private bool _added;
    private bool _local;
    private bool _hotkeyOn;
    private string _tip = "ZerkiWatch";

    /// <param name="lightMenus">The menu is drawn in the light style of Windows (light theme of the program); otherwise in the dark one.</param>
    public TrayIcon(bool lightMenus = false)
    {
        _wndProc = WndProc;
        _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
        try
        {
            // menu in the style of the rest of the application: 2 = always dark, 3 = always light (Windows 10 1903 and later, ignored before)
            SetPreferredAppMode(lightMenus ? 3 : 2);
            FlushMenuThemes();
        }
        catch { }

        IntPtr instance = GetModuleHandle(null);
        var wc = new WndClassEx
        {
            cbSize = Marshal.SizeOf<WndClassEx>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
            hInstance = instance,
            lpszClassName = _className,
        };
        if (RegisterClassEx(ref wc) == 0)
        {
            AppLog.Info("tray: window class not registered (" + Marshal.GetLastWin32Error() + ")");
            return;
        }
        _hwnd = CreateWindowEx(0, _className, "ZerkiWatch tray", 0, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero);   // hidden, but a normal window: it must be able to take the focus for the menu
        if (_hwnd == IntPtr.Zero)
        {
            AppLog.Info("tray: window not created (" + Marshal.GetLastWin32Error() + ")");
            return;
        }
        AddIcon();
    }

    /// <summary>The icon was double-clicked (open the window).</summary>
    public event Action? DoubleClicked;

    /// <summary>Right click: gives the lines of the menu to show.</summary>
    public Func<List<TrayMenuItem>>? MenuProvider { get; set; }

    /// <summary>A line of the menu was chosen (its Id).</summary>
    public event Action<int>? CommandChosen;

    /// <summary>The keyboard shortcut was pressed (from any program).</summary>
    public event Action? HotkeyPressed;

    public bool Visible => _added;

    /// <summary>
    /// Sets the keyboard shortcut that works from anywhere in Windows (the hidden window of the icon receives it). Replaces the previous one.
    /// False when another program already uses this combination (or when there is no window).
    /// </summary>
    public bool SetHotkey(uint modifiers, uint vk)
    {
        ClearHotkey();
        if (_hwnd == IntPtr.Zero) return false;
        _hotkeyOn = RegisterHotKey(_hwnd, HotkeyId, modifiers | ModNoRepeat, vk);
        if (!_hotkeyOn) AppLog.Info("tray: shortcut not registered (" + Marshal.GetLastWin32Error() + ")");
        return _hotkeyOn;
    }

    public void ClearHotkey()
    {
        if (_hotkeyOn && _hwnd != IntPtr.Zero) UnregisterHotKey(_hwnd, HotkeyId);
        _hotkeyOn = false;
    }

    private NotifyIconData Data(int flags)
    {
        return new NotifyIconData
        {
            cbSize = Marshal.SizeOf<NotifyIconData>(),
            hWnd = _hwnd,
            uID = 1,
            uFlags = flags,
            uCallbackMessage = TrayMessage,
            hIcon = _icon,
            szTip = _tip,
            szInfo = "",
            szInfoTitle = "",
        };
    }

    private void AddIcon()
    {
        ReplaceIcon();
        NotifyIconData d = Data(NifMessage | NifIcon | NifTip);
        _added = Shell_NotifyIcon(NimAdd, ref d);
        AppLog.Info("tray: icon " + (_added ? "added" : "NOT added"));
    }

    private void ReplaceIcon()
    {
        IntPtr old = _icon;
        try { _icon = CreateStateIcon(_local); }
        catch (Exception ex)
        {
            AppLog.Error("tray icon drawing", ex);
            _icon = old;
            return;
        }
        if (old != IntPtr.Zero && old != _icon) DestroyIcon(old);
    }

    /// <summary>Green icon (Internet on) or red icon (Internet cut) and the tooltip.</summary>
    public void SetState(bool local, string tooltip)
    {
        _tip = tooltip.Length > 127 ? tooltip.Substring(0, 127) : tooltip;
        bool changed = local != _local || _icon == IntPtr.Zero;
        _local = local;
        if (_hwnd == IntPtr.Zero || !_added) return;
        if (changed) ReplaceIcon();
        NotifyIconData d = Data(NifIcon | NifTip);
        Shell_NotifyIcon(NimModify, ref d);
    }

    /// <summary>A balloon (a Windows notification) from the icon.</summary>
    public void Balloon(string title, string text, bool warning)
    {
        if (_hwnd == IntPtr.Zero || !_added) return;
        NotifyIconData d = Data(NifInfo);
        d.szInfoTitle = title.Length > 63 ? title.Substring(0, 63) : title;
        d.szInfo = text.Length > 255 ? text.Substring(0, 255) : text;
        d.dwInfoFlags = warning ? NiifWarning : NiifInfo;
        Shell_NotifyIcon(NimModify, ref d);
    }

    private IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (msg == TrayMessage)
            {
                int mouse = (int)(lParam.ToInt64() & 0xFFFF);
                if (mouse == WmLButtonDblClk) DoubleClicked?.Invoke();
                else if (mouse == WmRButtonUp) ShowMenu();
                return IntPtr.Zero;
            }
            if (msg == WmHotkey && wParam.ToInt64() == HotkeyId)
            {
                HotkeyPressed?.Invoke();
                return IntPtr.Zero;
            }
            if (msg == _taskbarCreated && _taskbarCreated != 0)
            {
                _added = false;
                AddIcon();   // Explorer restarted: put the icon back
                return IntPtr.Zero;
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("tray message", ex);
        }
        return DefWindowProc(hwnd, msg, wParam, lParam);
    }

    private void ShowMenu()
    {
        List<TrayMenuItem>? items = MenuProvider?.Invoke();
        if (items == null || items.Count == 0) return;
        GetCursorPos(out Point pt);
        Track(items, pt.X, pt.Y, true, false);
    }

    /// <summary>
    /// The same kind of menu somewhere else (right click on the floating bar). The line chosen comes back through <see cref="CommandChosen"/>.
    /// <paramref name="above"/>: the menu opens upwards from the point (for a bar low on the screen), else downwards.
    /// </summary>
    public void ShowMenuAt(List<TrayMenuItem> items, int x, int y, bool above)
    {
        if (items.Count == 0 || _hwnd == IntPtr.Zero) return;
        Track(items, x, y, above, true);
    }

    /// <param name="giveFocusBack">The floating bar never takes the focus: once the menu is closed, the program the person was typing in gets it back.</param>
    private void Track(List<TrayMenuItem> items, int x, int y, bool above, bool giveFocusBack)
    {
        IntPtr root = Build(items);
        ZerkiWatch.Bar.Ui.Held = true;   // while a menu is open the floating windows do not climb back over it and no tooltip opens
        try
        {
            IntPtr before = giveFocusBack ? GetForegroundWindow() : IntPtr.Zero;
            SetForegroundWindow(_hwnd);   // without this the menu does not close when the user clicks elsewhere
            uint flags = TpmRightButton | TpmReturnCmd | (above ? TpmBottomAlign : 0);
            int cmd = TrackPopupMenuEx(root, flags, x, y, _hwnd, IntPtr.Zero);
            PostMessage(_hwnd, WmNull, IntPtr.Zero, IntPtr.Zero);
            if (before != IntPtr.Zero && before != _hwnd && IsWindow(before)) SetForegroundWindow(before);
            if (cmd > 0) CommandChosen?.Invoke(cmd);
        }
        finally
        {
            ZerkiWatch.Bar.Ui.Held = false;
            DestroyMenu(root);   // also destroys the sub-menus
        }
    }

    private static IntPtr Build(List<TrayMenuItem> items)
    {
        IntPtr menu = CreatePopupMenu();
        foreach (TrayMenuItem item in items)
        {
            if (item.Separator)
            {
                AppendMenu(menu, MfSeparator, UIntPtr.Zero, null);
                continue;
            }
            uint flags = MfString | (item.Checked ? MfChecked : 0) | (item.Enabled ? 0 : MfGrayed);
            if (item.Children != null)
            {
                IntPtr sub = Build(item.Children);
                AppendMenu(menu, flags | MfPopup, (UIntPtr)(ulong)sub.ToInt64(), item.Text);
            }
            else
            {
                AppendMenu(menu, flags, (UIntPtr)(uint)item.Id, item.Text);
            }
        }
        return menu;
    }

    /// <summary>A round icon in the colors of the application with a power symbol.</summary>
    private static IntPtr CreateStateIcon(bool local)
    {
        int size = Math.Max(16, GetSystemMetrics(49));   // SM_CXSMICON
        using var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            Color fill = local ? Color.FromArgb(255, 99, 88) : Color.FromArgb(74, 222, 128);
            using (var brush = new SolidBrush(fill)) g.FillEllipse(brush, 0.5f, 0.5f, size - 1f, size - 1f);
            float cx = size / 2f;
            float cy = size / 2f + size * 0.04f;
            float r = size * 0.24f;
            using var pen = new Pen(Color.FromArgb(17, 18, 22), Math.Max(1.6f, size / 9f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(pen, cx - r, cy - r, 2 * r, 2 * r, -60f, 300f);
            g.DrawLine(pen, cx, cy - r * 1.3f, cx, cy - r * 0.15f);
        }
        return bmp.GetHicon();
    }

    public void Dispose()
    {
        ClearHotkey();
        if (_added && _hwnd != IntPtr.Zero)
        {
            NotifyIconData d = Data(0);
            Shell_NotifyIcon(NimDelete, ref d);
            _added = false;
        }
        if (_hwnd != IntPtr.Zero)
        {
            DestroyWindow(_hwnd);
            _hwnd = IntPtr.Zero;
            UnregisterClass(_className, GetModuleHandle(null));
        }
        if (_icon != IntPtr.Zero)
        {
            DestroyIcon(_icon);
            _icon = IntPtr.Zero;
        }
    }
}
