namespace RibbonWin.Core;

public sealed record LayoutSettings(int Gap, int EdgeSliver);

public readonly record struct WindowPlacement(nint Hwnd, Rect Rect);

/// <summary>
/// How a strip's monitor meets the others. A shared edge borders another monitor (beside it, at any distance,
/// with some vertical overlap): a column past it would cover that monitor, so it gets no sliver and is parked
/// at <paramref name="ParkY"/>, below the whole virtual screen, horizontally inside its own monitor (so Windows
/// still counts it as on that monitor, at that monitor's DPI). Free edges keep the sliver.
/// </summary>
public sealed record StripEdges(bool LeftShared, bool RightShared, int ParkY)
{
    /// <summary>No neighbors: every edge keeps the sliver (single monitor).</summary>
    public static readonly StripEdges Free = new(false, false, 0);

    /// <param name="monitor">The strip's monitor bounds.</param>
    /// <param name="all">Bounds of every monitor, including <paramref name="monitor"/>.</param>
    public static StripEdges For(Rect monitor, IReadOnlyCollection<Rect> all, int gap)
    {
        bool left = false, right = false;
        int bottom = monitor.Bottom;
        foreach (var other in all)
        {
            bottom = Math.Max(bottom, other.Bottom);
            if (other == monitor || other.Y >= monitor.Bottom || monitor.Y >= other.Bottom) continue;
            if (other.X < monitor.X && other.Right < monitor.Right) left = true;
            if (other.X > monitor.X && other.Right > monitor.Right) right = true;
        }
        return new StripEdges(left, right, bottom + gap);
    }
}

public static class Layout
{
    /// <param name="edges">Which edges border another monitor; null means none (<see cref="StripEdges.Free"/>).</param>
    public static IReadOnlyList<WindowPlacement> Compute(Strip strip, Rect workArea, LayoutSettings s, StripEdges? edges = null)
    {
        edges ??= StripEdges.Free;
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
        int height = workArea.Height - 2 * g;
        for (int i = 0; i < cols.Count; i++)
        {
            int screenX = workArea.X + xs[i] - scroll;
            Rect rect;
            if (edges.LeftShared && screenX < workArea.X)
                rect = new Rect(workArea.X + g, edges.ParkY, ws[i], height);
            else if (edges.RightShared && screenX + ws[i] > workArea.Right)
                rect = new Rect(workArea.Right - g - ws[i], edges.ParkY, ws[i], height);
            else
            {
                int placedX = Math.Min(Math.Max(screenX, workArea.X + s.EdgeSliver - ws[i]), workArea.Right - s.EdgeSliver);
                rect = new Rect(placedX, workArea.Y + g, ws[i], height);
            }
            result.Add(new WindowPlacement(cols[i].Hwnd, rect));
        }
        return result;
    }

    /// <summary>
    /// The placements that still need a move: not already at their rect (so a focus change only moves what
    /// changed), and not for a hung window (moving one would block us until it answers).
    /// </summary>
    public static List<WindowPlacement> NeedingMove(IEnumerable<WindowPlacement> placements,
        Func<nint, Rect> currentBounds, Func<nint, bool> isHung) =>
        placements.Where(p => currentBounds(p.Hwnd) != p.Rect && !isHung(p.Hwnd)).ToList();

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
