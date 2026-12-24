using System;
using System.Collections.Generic;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.Graphics;
using WinRT.Interop;
using ZerkiWatch.Core.Bar;
using ZerkiWatch.Core.Diagnostics;

namespace ZerkiWatch.Bar;

/// <summary>
/// A small window without frame that floats above the others and never takes the focus: the base of the floating bar and of the widget.
/// It is dragged from anywhere (and sticks to the edges of the screen), a click or a double click is told to its owner,
/// Ctrl + wheel changes its size, and it comes back on the screen when a monitor goes away.
/// </summary>
internal abstract class FloatingWindow : Window
{
    private const double SnapDip = 10;
    private const double DragDip = 4;

    private readonly IntPtr _hwnd;
    private readonly Canvas _root = new();
    private readonly ScaleTransform _zoom = new();
    private FrameworkElement? _content;
    private double _contentWidth;
    private double _contentHeight;
    private double _scale = 1.0;
    private bool _top;
    private bool _wanted;
    private bool _suppressed;
    private bool _dockHidden;
    private double _lastDpi = 1.0;
    private bool _pressed;
    private bool _mouse;
    private bool _dragging;
    private int _events;
    private int _ticks;
    private double _pressX;
    private double _pressY;
    private Native.Pt _pressCursor;
    private PointInt32 _pressWindow;
    private long _lastClick;
    private Native.Pt _lastClickAt;
    private int _keepTicks;
    private readonly DispatcherQueueTimer _follow;

    protected FloatingWindow(string title, bool top)
    {
        Title = title;
        _hwnd = WindowNative.GetWindowHandle(this);
        _top = top;

        var presenter = OverlappedPresenter.Create();
        presenter.SetBorderAndTitleBar(false, false);
        presenter.IsResizable = false;
        presenter.IsMaximizable = false;
        presenter.IsMinimizable = false;
        presenter.IsAlwaysOnTop = top;
        AppWindow.SetPresenter(presenter);
        AppWindow.IsShownInSwitchers = false;
        Native.MakeToolWindow(_hwnd);
        Native.SmoothFrame(_hwnd);

        // While a mouse button is held, the system is also asked where the mouse is and whether the button is still down, every 16 ms:
        // a tooltip or a menu that appears in the middle of a drag can take the pointer away from the window (capture lost) without
        // telling that the button went up, and the window would stop in the middle of the move (seen on the test machine).
        _follow = DispatcherQueue.CreateTimer();
        _follow.Interval = TimeSpan.FromMilliseconds(16);
        _follow.IsRepeating = true;
        _follow.Tick += (_, _) => Follow();

        _root.PointerPressed += OnPressed;
        _root.PointerMoved += OnMoved;
        _root.PointerReleased += OnReleased;
        _root.PointerCanceled += OnLostPointer;
        _root.PointerCaptureLost += OnLostPointer;
        _root.RightTapped += OnRightTapped;
        _root.PointerWheelChanged += OnWheel;
        Content = _root;
    }

    /// <summary>A click on the part of the window that works as a button (the mode of the bar).</summary>
    public event Action? ToggleRequested;

    /// <summary>A double click anywhere else: bring up the main window.</summary>
    public event Action? OpenRequested;

    /// <summary>A right click, with the position of the mouse on the screen.</summary>
    public event Action<int, int>? MenuRequested;

    /// <summary>The window was dragged somewhere.</summary>
    public event Action? Moved;

    /// <summary>The size was changed with Ctrl + wheel.</summary>
    public event Action? ScaleChanged;

    /// <summary>The window appeared or went away.</summary>
    public event Action? ShownChanged;

    public bool IsShown { get; private set; }

    /// <summary>Where the window is on the screen, in pixels.</summary>
    public PointInt32 Position => AppWindow.Position;

    public double Scale
    {
        get => _scale;
        set
        {
            value = BarSettings.ClampScale(value);
            if (Math.Abs(value - _scale) < 0.0001) return;
            _scale = value;
            _zoom.ScaleX = value;
            _zoom.ScaleY = value;
            OnScaled(value);
            ResizeToContent(true);
        }
    }

    public bool Top
    {
        get => _top;
        set
        {
            _top = value;
            if (AppWindow.Presenter is OverlappedPresenter presenter) presenter.IsAlwaysOnTop = value;
            if (IsShown) Native.Raise(_hwnd, value || ForceTop);
        }
    }

    /// <summary>The window may be pulled somewhere else with the mouse (not when it is built into the taskbar).</summary>
    protected virtual bool CanMove => true;

    /// <summary>The size may be changed with Ctrl + wheel (not when the taskbar decides it).</summary>
    protected virtual bool CanResize => true;

    /// <summary>Above the other windows even when the user did not ask for it (a bar built into the taskbar would be hidden behind it).</summary>
    protected bool ForceTop { get; set; }

    /// <summary>Size of the content at its normal size (size factor 1), in layout units.</summary>
    protected double ContentWidth => _contentWidth;

    protected double ContentHeight => _contentHeight;

    /// <summary>Zoom of the screen where the window is (1.0 = 100 %).</summary>
    protected double ScreenZoom => Native.Dpi(_hwnd);

    /// <summary>Brings the window above the others now (after <see cref="ForceTop"/> changed).</summary>
    protected void RaiseNow()
    {
        if (IsShown) Native.Raise(_hwnd, _top || ForceTop);
    }

    /// <summary>The window goes away for a reason of its own (the taskbar that holds it hides itself), apart from what the user and the full screen applications decide.</summary>
    protected void SetDockHidden(bool hidden)
    {
        if (_dockHidden == hidden) return;
        _dockHidden = hidden;
        Refresh();
    }

    /// <summary>True when a click at this place (in window units, from the top left corner) must be told as <see cref="ToggleRequested"/>.</summary>
    protected virtual bool InToggleZone(double x, double y) => false;

    /// <summary>First place of the window when none is saved: the screen, its work area (without the taskbar) and the zoom are given.</summary>
    protected abstract PxPoint DefaultPlace(int width, int height, PxRect screen, PxRect work, double dpi);

    /// <summary>The window has just appeared: bring its numbers up to date.</summary>
    protected virtual void OnShown()
    {
    }

    /// <summary>The size factor changed (also called once at the start): Windows cuts the corners of the window at a fixed size on the screen, so the content follows it.</summary>
    protected virtual void OnScaled(double scale)
    {
    }

    /// <summary>Radius of the corners on the screen, in layout units of the screen (not of the content).</summary>
    protected const double CornerDip = 8;

    protected void SetContent(FrameworkElement content, Brush background)
    {
        _content = content;
        _root.Background = background;
        content.RenderTransformOrigin = new Point(0, 0);
        content.RenderTransform = _zoom;
        content.HorizontalAlignment = HorizontalAlignment.Left;
        content.VerticalAlignment = VerticalAlignment.Top;
        _root.Children.Clear();
        _root.Children.Add(content);
        content.SizeChanged += (_, e) =>
        {
            _contentWidth = e.NewSize.Width;
            _contentHeight = e.NewSize.Height;
            ResizeToContent(true);
        };
        Remeasure();
    }

    /// <summary>Measures the content now, even before the window is shown, and gives the window its size.</summary>
    protected void Remeasure()
    {
        if (_content == null) return;
        _content.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        _contentWidth = _content.DesiredSize.Width;
        _contentHeight = _content.DesiredSize.Height;
        ResizeToContent(true);
    }

    private void ResizeToContent(bool keepCenter)
    {
        if (_contentWidth < 1 || _contentHeight < 1) return;
        double dpi = Native.Dpi(_hwnd);
        _lastDpi = dpi;
        int width = (int)Math.Ceiling(_contentWidth * _scale * dpi - 0.02);
        int height = (int)Math.Ceiling(_contentHeight * _scale * dpi - 0.02);
        SizeInt32 size = AppWindow.Size;
        if (size.Width == width && size.Height == height) return;
        PointInt32 at = AppWindow.Position;
        int x = keepCenter ? at.X + (size.Width - width) / 2 : at.X;
        int y = keepCenter ? at.Y + (size.Height - height) / 2 : at.Y;
        AppWindow.MoveAndResize(new RectInt32(x, y, width, height));
        Native.RoundRegion(_hwnd, width, height, (int)Math.Round(CornerDip * dpi));
        if (IsShown) KeepInside();
    }

    /// <summary>After a change of size the window may stick out of its screen: brings it back (the screen itself, not the work area, since the bar may sit in the taskbar).</summary>
    private void KeepInside()
    {
        SizeInt32 size = AppWindow.Size;
        PointInt32 at = AppWindow.Position;
        var rect = new PxRect(at.X, at.Y, size.Width, size.Height);
        PxRect screen = BarGeometry.NearestArea(rect, Screens());
        PxPoint inside = BarGeometry.Clamp(rect, screen);
        if (inside.X != at.X || inside.Y != at.Y) AppWindow.Move(new PointInt32(inside.X, inside.Y));
    }

    /// <summary>Puts the window at a saved place, or at its first place when none is saved or it would be out of sight.</summary>
    public void PlaceAt(int? x, int? y)
    {
        SizeInt32 size = AppWindow.Size;
        if (x is int px && y is int py && BarGeometry.IsReachable(new PxRect(px, py, size.Width, size.Height), Screens()))
        {
            AppWindow.Move(new PointInt32(px, py));
            return;
        }
        PlaceDefault();
    }

    public void PlaceDefault()
    {
        SizeInt32 size = AppWindow.Size;
        DisplayArea primary = DisplayArea.Primary;
        RectInt32 outer = primary.OuterBounds;
        RectInt32 work = primary.WorkArea;
        PxPoint p = DefaultPlace(size.Width, size.Height, new PxRect(outer.X, outer.Y, outer.Width, outer.Height), new PxRect(work.X, work.Y, work.Width, work.Height), Native.Dpi(_hwnd));
        AppWindow.Move(new PointInt32(p.X, p.Y));
    }

    /// <summary>The user wants the window on the screen (or not).</summary>
    public void SetWanted(bool wanted)
    {
        _wanted = wanted;
        Refresh();
    }

    /// <summary>The window is hidden for a while (a game uses the whole screen) without the user having asked for it.</summary>
    public void SetSuppressed(bool suppressed)
    {
        _suppressed = suppressed;
        Refresh();
    }

    private void Refresh()
    {
        bool show = _wanted && !_suppressed && !_dockHidden;
        if (show == IsShown) return;
        IsShown = show;
        if (show)
        {
            EnsureOnScreen();
            Native.ShowNoActivate(_hwnd);
            Native.Raise(_hwnd, _top || ForceTop);
            OnShown();
            AppLog.Info("floating window shown: " + Title + " at " + AppWindow.Position.X + "," + AppWindow.Position.Y + " size " + AppWindow.Size.Width + "x" + AppWindow.Size.Height + " zoom " + Native.Dpi(_hwnd).ToString("0.00") + " " + Native.Describe(_hwnd));
        }
        else
        {
            Native.Hide(_hwnd);
        }
        ShownChanged?.Invoke();
    }

    /// <summary>Once a second: stays above the other windows (the taskbar jumps over it when it is clicked) and comes back when its screen has gone.</summary>
    public virtual void Keep()
    {
        if (!IsShown) return;
        if ((_top || ForceTop) && !_pressed && !Ui.Held) Native.Raise(_hwnd, true);   // not over a menu that is open: the menu would end up under the window
        _keepTicks++;
        if (_keepTicks == 3) AppLog.Info("floating window state: " + Title + " " + Native.Describe(_hwnd));
        if (_keepTicks % 5 == 0) EnsureOnScreen();
        // dragged to a screen with another zoom: the pixel size follows
        if (Math.Abs(Native.Dpi(_hwnd) - _lastDpi) > 0.001) ResizeToContent(false);
    }

    private void EnsureOnScreen()
    {
        SizeInt32 size = AppWindow.Size;
        PointInt32 at = AppWindow.Position;
        if (!BarGeometry.IsReachable(new PxRect(at.X, at.Y, size.Width, size.Height), Screens())) PlaceDefault();
    }

    /// <summary>Ends the window for good (the program is closing).</summary>
    public void Shutdown()
    {
        try
        {
            Native.Hide(_hwnd);
            Close();
        }
        catch (Exception ex)
        {
            AppLog.Error("close floating window", ex);
        }
    }

    // The list given by Windows is read by position: walking it with foreach fails in the WinRT projection (InvalidCastException).
    private static List<PxRect> Screens()
    {
        var list = new List<PxRect>();
        IReadOnlyList<DisplayArea> areas = DisplayArea.FindAll();
        for (int i = 0; i < areas.Count; i++)
        {
            RectInt32 r = areas[i].OuterBounds;
            list.Add(new PxRect(r.X, r.Y, r.Width, r.Height));
        }
        return list;
    }

    private static List<PxRect> WorkAreas()
    {
        var list = new List<PxRect>();
        IReadOnlyList<DisplayArea> areas = DisplayArea.FindAll();
        for (int i = 0; i < areas.Count; i++)
        {
            RectInt32 r = areas[i].WorkArea;
            list.Add(new PxRect(r.X, r.Y, r.Width, r.Height));
        }
        return list;
    }

    private void OnPressed(object sender, PointerRoutedEventArgs e)
    {
        PointerPoint point = e.GetCurrentPoint(_root);
        if (!point.Properties.IsLeftButtonPressed) return;
        Native.GetCursorPos(out _pressCursor);
        _pressWindow = AppWindow.Position;
        _pressX = point.Position.X;
        _pressY = point.Position.Y;
        _pressed = true;
        _mouse = e.Pointer.PointerDeviceType == PointerDeviceType.Mouse;
        _dragging = false;
        _events = 0;
        _ticks = 0;
        Ui.Held = true;
        _root.CapturePointer(e.Pointer);
        if (_mouse) _follow.Start();
        e.Handled = true;
    }

    private void OnMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_pressed) return;
        _events++;
        if (Drag()) e.Handled = true;
    }

    private void OnReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_pressed) return;
        e.Handled = true;
        End();
    }

    /// <summary>The pointer was taken away or the touch was cancelled. With a mouse the button is watched by <see cref="Follow"/> instead.</summary>
    private void OnLostPointer(object sender, PointerRoutedEventArgs e)
    {
        if (_pressed && !_mouse) EndWithoutClick();
    }

    /// <summary>Every 16 ms while a mouse button is held: follows the mouse, and ends the gesture when the button is up.</summary>
    private void Follow()
    {
        if (!_pressed)
        {
            _follow.Stop();
            return;
        }
        _ticks++;
        if (!Native.PrimaryButtonDown())
        {
            End();   // the release was not told to us, it is over all the same
            return;
        }
        Drag();
    }

    /// <summary>Puts the window where the mouse pulls it (once the mouse has moved by a few pixels). True while it is a drag.</summary>
    private bool Drag()
    {
        Native.GetCursorPos(out Native.Pt now);
        double dpi = Native.Dpi(_hwnd);
        int dx = now.X - _pressCursor.X;
        int dy = now.Y - _pressCursor.Y;
        if (!_dragging)
        {
            if (Math.Abs(dx) < DragDip * dpi && Math.Abs(dy) < DragDip * dpi) return false;
            _dragging = true;
        }
        if (!CanMove) return true;   // built into the taskbar: the gesture counts as a drag (it is not a click), but nothing moves
        SizeInt32 size = AppWindow.Size;
        var wanted = new PxRect(_pressWindow.X + dx, _pressWindow.Y + dy, size.Width, size.Height);
        PxRect area = BarGeometry.NearestArea(wanted, WorkAreas());
        PxPoint snapped = BarGeometry.Snap(wanted, area, (int)Math.Round(SnapDip * dpi));
        PointInt32 here = AppWindow.Position;
        if (here.X != snapped.X || here.Y != snapped.Y) AppWindow.Move(new PointInt32(snapped.X, snapped.Y));
        return true;
    }

    private void EndWithoutClick()
    {
        _pressed = false;
        _dragging = false;
        Ui.Held = false;
        _follow.Stop();
    }

    /// <summary>The button went up: a drag is over (its last place counts, even if the last movements were not told), or it was a click.</summary>
    private void End()
    {
        if (!_pressed) return;
        Drag();
        bool wasDrag = _dragging;
        if (wasDrag && CanMove) AppLog.Info("drag of " + Title + " ended: " + _events + " pointer events, " + _ticks + " ticks, at " + AppWindow.Position.X + "," + AppWindow.Position.Y);
        EndWithoutClick();
        try { _root.ReleasePointerCaptures(); }
        catch (Exception) { }
        if (wasDrag)
        {
            if (CanMove) Moved?.Invoke();
            return;
        }

        // a plain click: the second one of a double click opens the main window (on the button it does nothing, the first one already acted)
        Native.GetCursorPos(out Native.Pt now);
        double dpi = Native.Dpi(_hwnd);
        long ticks = Environment.TickCount64;
        bool second = _lastClick != 0
            && ticks - _lastClick <= Native.GetDoubleClickTime()
            && Math.Abs(now.X - _lastClickAt.X) <= 8 * dpi
            && Math.Abs(now.Y - _lastClickAt.Y) <= 8 * dpi;
        bool onButton = InToggleZone(_pressX, _pressY);
        if (second)
        {
            _lastClick = 0;
            if (!onButton) OpenRequested?.Invoke();
            return;
        }
        _lastClick = ticks;
        _lastClickAt = now;
        if (onButton) ToggleRequested?.Invoke();
    }

    private void OnRightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        e.Handled = true;
        Native.GetCursorPos(out Native.Pt at);
        MenuRequested?.Invoke(at.X, at.Y);
    }

    /// <summary>Ctrl + wheel: bigger or smaller, by steps of 5 %.</summary>
    private void OnWheel(object sender, PointerRoutedEventArgs e)
    {
        if ((e.KeyModifiers & Windows.System.VirtualKeyModifiers.Control) == 0 || !CanResize) return;
        int delta = e.GetCurrentPoint(_root).Properties.MouseWheelDelta;
        if (delta == 0) return;
        e.Handled = true;
        double next = BarSettings.ClampScale(Math.Round((_scale + (delta > 0 ? 0.05 : -0.05)) * 20) / 20);
        if (Math.Abs(next - _scale) < 0.0001) return;
        Scale = next;
        ScaleChanged?.Invoke();
    }
}
