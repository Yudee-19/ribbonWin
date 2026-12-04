namespace RibbonWin.Core;

/// <summary>
/// Finds where a column past a shared edge of <c>monitor</c> can wait out of sight: a rect that covers no monitor
/// and is strictly nearer its own monitor than any other, so MonitorFromWindow (NEAREST) keeps it on its own
/// monitor and the window never takes a neighbor's DPI (and never counts as moved there).
/// </summary>
/// <remarks>
/// Windows measures the window's outer rect, which is the visible rect plus an invisible resize border
/// (about 7 px at 100 % DPI on the left, right and bottom). A candidate is accepted only if the distance from the
/// visible rect to its own monitor (Manhattan, an upper bound for any metric; the border only brings it closer) is
/// smaller than the distance from the visible rect grown by <c>frame</c> on every side to each other monitor
/// (Chebyshev, a lower bound for any metric). That holds for Euclidean distance (what Windows uses) and is
/// conservative for the others.
/// </remarks>
public sealed class Parking
{
    /// <summary>Invisible-border allowance: 7 px at 100 % DPI, rounded up.</summary>
    public const int DefaultFrameAllowance = 8;

    private readonly Rect _monitor;
    private readonly Rect[] _others;
    private readonly int _gap;
    private readonly int _frame;

    /// <param name="monitor">Bounds of the column's own monitor.</param>
    /// <param name="all">Bounds of every monitor (the own one may be included).</param>
    public Parking(Rect monitor, IEnumerable<Rect> all, int gap, int frame)
    {
        _monitor = monitor;
        _others = all.Where(r => r != monitor).ToArray();
        _gap = gap;
        _frame = frame;
    }

    /// <summary>
    /// The parked rect for a column of this size, or null if no candidate is safe (the caller falls back to the
    /// sliver). Preferred: the far side of the own monitor (right-aligned when <paramref name="pastLeftEdge"/>,
    /// as the shared edge is on the left; else left-aligned), inset by the gap in <paramref name="workArea"/>,
    /// then flush to the monitor bound, then centered; for each, just below the monitor (gap, then 1 px), then
    /// just above it (for a monitor with another stacked below it).
    /// </summary>
    public Rect? Find(bool pastLeftEdge, int width, int height, Rect workArea)
    {
        int[] xs = pastLeftEdge
            ? [workArea.Right - _gap - width, _monitor.Right - width, Centered(width)]
            : [workArea.X + _gap, _monitor.X, Centered(width)];
        int[] ys = [_monitor.Bottom + _gap, _monitor.Bottom + 1, _monitor.Y - _gap - height, _monitor.Y - 1 - height];

        foreach (int x in xs)
            foreach (int y in ys)
            {
                var r = new Rect(x, y, width, height);
                if (IsSafe(r)) return r;
            }
        return null;
    }

    /// <summary>True if <paramref name="r"/> covers no monitor and its own monitor is strictly nearest (see remarks).</summary>
    public bool IsSafe(Rect r)
    {
        if (Geometry.Intersects(r, _monitor)) return false;
        long own = AxisGap(r.X, r.Right, _monitor.X, _monitor.Right) + AxisGap(r.Y, r.Bottom, _monitor.Y, _monitor.Bottom);
        var grown = new Rect(r.X - _frame, r.Y - _frame, r.Width + 2 * _frame, r.Height + 2 * _frame);
        foreach (var o in _others)
        {
            if (Geometry.Intersects(r, o)) return false;
            long other = Math.Max(AxisGap(grown.X, grown.Right, o.X, o.Right), AxisGap(grown.Y, grown.Bottom, o.Y, o.Bottom));
            if (other <= own) return false;
        }
        return true;
    }

    private int Centered(int width) => _monitor.X + (_monitor.Width - width) / 2;

    /// <summary>Distance between two intervals on one axis; 0 if they overlap or touch.</summary>
    private static long AxisGap(int a1, int a2, int b1, int b2) => Math.Max(0L, Math.Max((long)b1 - a2, (long)a1 - b2));
}
