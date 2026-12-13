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

    /// <summary>First place of the widget: top right of the screen, under the top edge.</summary>
    public static PxPoint DefaultWidgetPosition(int width, PxRect work, int margin, int top)
    {
        int x = work.Right - width - margin;
        if (x < work.X) x = work.X + margin;
        return new PxPoint(x, work.Y + top);
    }
}
