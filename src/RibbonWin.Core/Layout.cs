namespace RibbonWin.Core;

public sealed record LayoutSettings(int Gap, int EdgeSliver);

public readonly record struct WindowPlacement(nint Hwnd, Rect Rect);

public static class Layout
{
    public static IReadOnlyList<WindowPlacement> Compute(Strip strip, Rect workArea, LayoutSettings s)
    {
        var cols = strip.Columns;
        if (cols.Count == 0) return Array.Empty<WindowPlacement>();

        int W = workArea.Width, g = s.Gap;
        var (xs, ws, total) = Measure(strip, W, g);

        int scroll = strip.ScrollOffset;
        int f = strip.FocusIndex;
        if (f >= 0)
        {
            if (ws[f] + 2 * g > W || xs[f] - g < scroll) scroll = xs[f] - g;
            else if (xs[f] + ws[f] + g > scroll + W) scroll = xs[f] + ws[f] + g - W;
        }
        scroll = Math.Clamp(scroll, 0, Math.Max(0, total - W));
        strip.ScrollOffset = scroll;

        var result = new List<WindowPlacement>(cols.Count);
        for (int i = 0; i < cols.Count; i++)
        {
            int screenX = workArea.X + xs[i] - scroll;
            int placedX = Math.Min(Math.Max(screenX, workArea.X + s.EdgeSliver - ws[i]), workArea.Right - s.EdgeSliver);
            result.Add(new WindowPlacement(cols[i].Hwnd,
                new Rect(placedX, workArea.Y + g, ws[i], workArea.Height - 2 * g)));
        }
        return result;
    }

    public static int DropIndex(Strip strip, Rect workArea, LayoutSettings s, int dropCenterScreenX)
    {
        var cols = strip.Columns;
        if (cols.Count == 0) return 0;

        var (xs, ws, _) = Measure(strip, workArea.Width, s.Gap);
        int stripX = dropCenterScreenX - workArea.X + strip.ScrollOffset;
        for (int i = 0; i < cols.Count; i++)
            if (stripX < xs[i] + ws[i] + s.Gap / 2) return i;
        return cols.Count - 1;
    }

    private static (int[] xs, int[] ws, int total) Measure(Strip strip, int workWidth, int gap)
    {
        var cols = strip.Columns;
        var xs = new int[cols.Count];
        var ws = new int[cols.Count];
        int x = gap;
        for (int i = 0; i < cols.Count; i++)
        {
            ws[i] = WidthSteps.ColumnPixelWidth(cols[i].Width, workWidth, gap);
            xs[i] = x;
            x += ws[i] + gap;
        }
        return (xs, ws, x);
    }
}
