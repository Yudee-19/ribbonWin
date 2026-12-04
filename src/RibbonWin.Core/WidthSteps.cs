namespace RibbonWin.Core;

public static class WidthSteps
{
    public static int ColumnPixelWidth(double fraction, int workWidth, int gap) =>
        (int)Math.Round(fraction * (workWidth - gap)) - gap;

    public static double Next(double current, IReadOnlyList<double> steps)
    {
        foreach (var s in steps)
            if (s > current + 1e-6) return s;
        return steps[0];
    }

    public static double Nearest(int pixelWidth, int workWidth, int gap, IReadOnlyList<double> steps)
    {
        var best = steps[0];
        var bestDist = int.MaxValue;
        foreach (var s in steps)
        {
            var d = Math.Abs(ColumnPixelWidth(s, workWidth, gap) - pixelWidth);
            if (d < bestDist) { bestDist = d; best = s; }
        }
        return best;
    }
}
