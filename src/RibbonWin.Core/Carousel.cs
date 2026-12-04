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
    /// screen center at the target, or -1 for an empty strip.
    /// </summary>
    public static (double Offset, int FocusIndex) SettleTarget(IReadOnlyList<int> columnStarts,
        IReadOnlyList<int> columnXs, IReadOnlyList<int> columnWidths, int workWidth, double offset, double velocityPxPerSec, int maxScroll)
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
        double center = workWidth / 2.0;
        int focus = 0;
        double best = double.MaxValue;
        for (int i = 0; i < n; i++)
        {
            double c = columnXs[i] + columnWidths[i] / 2.0 - target;
            double d = Math.Abs(c - center);
            if (d < best) { best = d; focus = i; }
        }
        return (target, focus);
    }

    /// <summary>Ease-out cubic.</summary>
    public static double Ease(double t)
    {
        t = Math.Clamp(t, 0, 1);
        double u = 1 - t;
        return 1 - u * u * u;
    }
}
