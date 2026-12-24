namespace ZerkiWatch.Core.Bar;

public readonly record struct PxPoint(int X, int Y);

/// <summary>A rectangle in screen pixels.</summary>
public readonly record struct PxRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;

    public int Bottom => Y + Height;

    /// <summary>The common part of two rectangles (width and height 0 when they do not touch).</summary>
    public PxRect Intersect(PxRect other)
    {
        int l = Math.Max(X, other.X);
        int t = Math.Max(Y, other.Y);
        int r = Math.Min(Right, other.Right);
        int b = Math.Min(Bottom, other.Bottom);
        return r > l && b > t ? new PxRect(l, t, r - l, b - t) : new PxRect(l, t, 0, 0);
    }
}

/// <summary>What <see cref="BarGeometry.Dock"/> works out: the size factor of the bar, where it goes, and whether it is shown at all.</summary>
public readonly record struct DockPlan(double Scale, PxPoint Position, bool Visible);

/// <summary>Where the floating bar and the widget may sit on the screens: pure calculations, so that they can be tested.</summary>
public static class BarGeometry
{
    /// <summary>The window shows enough of itself (60 x 20 pixels) on at least one screen: otherwise it would be lost after a change of screens.</summary>
    public static bool IsReachable(PxRect window, IEnumerable<PxRect> screens, int minWidth = 60, int minHeight = 20)
    {
        foreach (PxRect screen in screens)
        {
            PxRect common = window.Intersect(screen);
            if (common.Width >= minWidth && common.Height >= minHeight) return true;
        }
        return false;
    }

    /// <summary>The area (work area of a screen) that holds most of the window; the first one when it is outside all of them.</summary>
    public static PxRect NearestArea(PxRect window, IReadOnlyList<PxRect> areas)
    {
        if (areas.Count == 0) return window;
        PxRect best = areas[0];
        long bestSize = -1;
        foreach (PxRect area in areas)
        {
            PxRect common = window.Intersect(area);
            long size = (long)common.Width * common.Height;
            if (size > bestSize)
            {
                bestSize = size;
                best = area;
            }
        }
        return best;
    }

    /// <summary>While it is dragged, the window sticks to the edges of the area when it comes within <paramref name="threshold"/> pixels of them.</summary>
    public static PxPoint Snap(PxRect window, PxRect area, int threshold)
    {
        int x = window.X;
        int y = window.Y;
        if (Math.Abs(window.X - area.X) <= threshold) x = area.X;
        else if (Math.Abs(window.Right - area.Right) <= threshold) x = area.Right - window.Width;
        if (Math.Abs(window.Y - area.Y) <= threshold) y = area.Y;
        else if (Math.Abs(window.Bottom - area.Bottom) <= threshold) y = area.Bottom - window.Height;
        return new PxPoint(x, y);
    }

    /// <summary>Brings the window back inside the area (a window larger than the area starts at its top left corner).</summary>
    public static PxPoint Clamp(PxRect window, PxRect area)
    {
        int x = window.Width >= area.Width ? area.X : Math.Min(Math.Max(window.X, area.X), area.Right - window.Width);
        int y = window.Height >= area.Height ? area.Y : Math.Min(Math.Max(window.Y, area.Y), area.Bottom - window.Height);
        return new PxPoint(x, y);
    }

    /// <summary>
    /// First place of the bar: in the taskbar, left of the clock, when the taskbar is at the bottom and the bar fits in it
    /// (or sticks out of it by a few pixels only: it then rests on the bottom edge of the screen); else just above the bottom edge.
    /// </summary>
    /// <param name="screen">The whole screen.</param>
    /// <param name="work">The screen without the taskbar.</param>
    /// <param name="margin">Space kept around the bar when it is not in the taskbar.</param>
    /// <param name="clockGap">Space left on the right for the clock and the icons.</param>
    public static PxPoint DefaultPosition(int width, int height, PxRect screen, PxRect work, int margin, int clockGap)
    {
        const int StickOut = 12;
        int taskbar = screen.Bottom - work.Bottom;
        int y = taskbar > 0 && height <= taskbar + StickOut
            ? Math.Min(work.Bottom + (taskbar - height) / 2, screen.Bottom - height)
            : work.Bottom - height - margin;
        int x = work.Right - width - clockGap;
        if (x < work.X) x = work.X + margin;
        return new PxPoint(x, y);
    }

    /// <summary>Smallest and largest size factor of a bar built into the taskbar (the taskbar decides, within these limits).</summary>
    public const double DockMinScale = 0.6;

    public const double DockMaxScale = 1.3;

    /// <summary>
    /// The bar built into a horizontal taskbar: as high as the taskbar less a margin above and below (size factor between
    /// <see cref="DockMinScale"/> and <see cref="DockMaxScale"/>), centered in it, against the notification area (icons and clock) on its left.
    /// Null when the taskbar is on a side of the screen: the bar then stays where it is.
    /// A taskbar that hides itself (less than half of it is left on the screen) takes the bar away with it: <see cref="DockPlan.Visible"/> is false.
    /// </summary>
    /// <param name="taskbar">The rectangle of the taskbar.</param>
    /// <param name="screen">The whole screen of that taskbar.</param>
    /// <param name="notifyLeft">Left edge of the notification area; null when Windows does not tell.</param>
    /// <param name="contentWidth">Width of the bar at its normal size (size factor 1), in pixels.</param>
    /// <param name="contentHeight">Height of the bar at its normal size (size factor 1), in pixels.</param>
    /// <param name="margin">Space kept above and below the bar (twice that between the bar and the notification area).</param>
    /// <param name="fallbackGap">Width of the notification area when Windows does not tell where it starts.</param>
    public static DockPlan? Dock(PxRect taskbar, PxRect screen, int? notifyLeft, double contentWidth, double contentHeight, int margin, int fallbackGap)
    {
        if (taskbar.Width <= 0 || taskbar.Height <= 0 || taskbar.Height > taskbar.Width || contentWidth < 1 || contentHeight < 1) return null;
        PxRect shown = taskbar.Intersect(screen);
        if (shown.Height * 2 < taskbar.Height) return new DockPlan(1.0, new PxPoint(taskbar.X, taskbar.Y), false);

        double scale = Math.Min(DockMaxScale, Math.Max(DockMinScale, (taskbar.Height - 2.0 * margin) / contentHeight));
        // the size the window will have (the same rounding as the window itself: a pixel more would cut the bar)
        int width = (int)Math.Ceiling(contentWidth * scale - 0.02);
        int height = (int)Math.Ceiling(contentHeight * scale - 0.02);
        int clockStart = notifyLeft ?? taskbar.Right - fallbackGap;
        int x = clockStart - width - 2 * margin;
        if (x < taskbar.X + margin) x = taskbar.X + margin;
        int y = taskbar.Y + (taskbar.Height - height) / 2;
        return new DockPlan(scale, new PxPoint(x, y), true);
    }

    /// <summary>First place of the widget: top right of the screen, under the top edge.</summary>
    public static PxPoint DefaultWidgetPosition(int width, PxRect work, int margin, int top)
    {
        int x = work.Right - width - margin;
        if (x < work.X) x = work.X + margin;
        return new PxPoint(x, work.Y + top);
    }
}
