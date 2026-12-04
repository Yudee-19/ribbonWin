namespace RibbonWin.Core;

/// <summary>Pure math for gesture-driven strip scrolling.</summary>
public static class Carousel
{
    public const double FlickVelocity = 1200;

    public static double Clamp(double offset, int maxScroll) =>
        double.IsNaN(offset) ? 0 : Math.Clamp(offset, 0, Math.Max(0, maxScroll));

    /// <summary>
    /// Where a released scroll settles: the column start nearest <paramref name="offset"/> (<paramref name="columnXs"/> are the true strip-space x's), one more column along the
    /// motion on a flick (positive velocity grows the offset). FocusIndex is the column whose center is nearest the
    /// screen center at the target among the columns fully visible there (with <paramref name="gap"/> on both sides,
    /// so focusing it doesn't make the normal layout scroll); if none is, among all columns. -1 for an empty strip.
    /// </summary>
    public static (double Offset, int FocusIndex) SettleTarget(IReadOnlyList<int> columnStarts,
        IReadOnlyList<int> columnXs, IReadOnlyList<int> columnWidths, int workWidth, double offset, double velocityPxPerSec, int maxScroll,
        int gap = 0)
    {
        int n = columnStarts.Count;
        if (n == 0) return (0, -1);

        int nearest = 0;
        for (int i = 1; i < n; i++)
            if (Math.Abs(columnStarts[i] - offset) < Math.Abs(columnStarts[nearest] - offset)) nearest = i;

        int idx = nearest;
        if (Math.Abs(velocityPxPerSec) > FlickVelocity)
        {
            // Step to the next distinct start in the direction of motion (starts may repeat when clamped).
            int dir = velocityPxPerSec > 0 ? 1 : -1;
            int cur = columnStarts[nearest];
            int j = nearest + dir;
            while (j >= 0 && j < n && columnStarts[j] == cur) j += dir;
            if (j >= 0 && j < n) idx = j;
        }

        double target = Clamp(columnStarts[idx], maxScroll);
        int focus = NearestCenter(columnXs, columnWidths, workWidth, target, gap, fullyVisibleOnly: true);
        if (focus < 0) focus = NearestCenter(columnXs, columnWidths, workWidth, target, gap, fullyVisibleOnly: false);
        return (target, focus);
    }

    /// <summary>
    /// The column whose center is nearest the screen center at <paramref name="target"/>; with
    /// <paramref name="fullyVisibleOnly"/>, only among columns fully on screen including their gaps (what
    /// <see cref="Layout.Compute"/> keeps without scrolling), else -1. Ties go to the lower index.
    /// </summary>
    private static int NearestCenter(IReadOnlyList<int> xs, IReadOnlyList<int> widths, int workWidth, double target,
        int gap, bool fullyVisibleOnly)
    {
        double center = workWidth / 2.0;
        int focus = -1;
        double best = double.MaxValue;
        for (int i = 0; i < xs.Count; i++)
        {
            if (fullyVisibleOnly && (xs[i] - gap < target || xs[i] + widths[i] + gap > target + workWidth)) continue;
            double d = Math.Abs(xs[i] + widths[i] / 2.0 - target - center);
            if (d < best) { best = d; focus = i; }
        }
        return focus;
    }

    /// <summary>Ease-out cubic.</summary>
    public static double Ease(double t)
    {
        t = Math.Clamp(t, 0, 1);
        double u = 1 - t;
        return 1 - u * u * u;
    }
}
