namespace RibbonWin.Core;

public readonly record struct Rect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
}

public static class Geometry
{
    /// <summary>
    /// Converts a screen rect to the workspace coordinates GetWindowPlacement/SetWindowPlacement use:
    /// screen minus the offset of the monitor's work area from the monitor's origin.
    /// </summary>
    public static Rect ScreenToWorkspace(Rect screen, Rect monitorBounds, Rect workArea) =>
        screen with { X = screen.X - (workArea.X - monitorBounds.X), Y = screen.Y - (workArea.Y - monitorBounds.Y) };

    /// <summary>True if the rects overlap by at least one pixel (touching edges don't count).</summary>
    public static bool Intersects(Rect a, Rect b) =>
        a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;

    /// <summary>The size of <paramref name="r"/>, shrunk to fit <paramref name="area"/> if needed, centered in it.</summary>
    public static Rect CenterIn(Rect r, Rect area)
    {
        int w = Math.Min(r.Width, area.Width);
        int h = Math.Min(r.Height, area.Height);
        return new Rect(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h);
    }

    /// <summary>
    /// Visible rect to outer rect: adds the invisible resize borders, measured as GetWindowRect
    /// (<paramref name="windowRect"/>) minus the DWM extended frame bounds (<paramref name="frameBounds"/>).
    /// If any border is larger than <paramref name="maxMargin"/> the measurement is not trusted (a minimized
    /// window reports its -32000 icon rect) and <paramref name="visible"/> is returned as is.
    /// </summary>
    public static Rect AddFrameMargins(Rect visible, Rect windowRect, Rect frameBounds, int maxMargin = int.MaxValue)
    {
        long left = (long)frameBounds.X - windowRect.X;
        long top = (long)frameBounds.Y - windowRect.Y;
        long right = (long)windowRect.Right - frameBounds.Right;
        long bottom = (long)windowRect.Bottom - frameBounds.Bottom;
        if (Math.Abs(left) > maxMargin || Math.Abs(top) > maxMargin
            || Math.Abs(right) > maxMargin || Math.Abs(bottom) > maxMargin)
            return visible;
        return new Rect(visible.X - (int)left, visible.Y - (int)top,
            visible.Width + (int)(left + right), visible.Height + (int)(top + bottom));
    }

    /// <summary>True if no single monitor holds at least half of <paramref name="r"/> (empty rects: false).</summary>
    public static bool IsMostlyOffScreen(Rect r, IEnumerable<Rect> monitors)
    {
        long area = (long)r.Width * r.Height;
        if (area <= 0) return false;
        foreach (var b in monitors)
        {
            long w = Math.Max(0, Math.Min(r.Right, b.Right) - Math.Max(r.X, b.X));
            long h = Math.Max(0, Math.Min(r.Bottom, b.Bottom) - Math.Max(r.Y, b.Y));
            if (w * h * 2 >= area) return false;
        }
        return true;
    }
}
