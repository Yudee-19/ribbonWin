namespace RibbonWin.Core;

public sealed record LayoutSettings(int Gap, int EdgeSliver);

/// <param name="Parked">
/// Placed out of view past a shared monitor edge (parked, or the sliver fallback there). Moves and rescales such a
/// window makes on its own are never the user's (see <see cref="SnapDetector"/>).
/// </param>
public readonly record struct WindowPlacement(nint Hwnd, Rect Rect, bool Parked = false);

/// <summary>
/// How a strip's monitor meets the others. A shared edge borders another monitor (beside it, at any distance,
/// with some vertical overlap): a column past it would cover that monitor, so it gets no sliver and is parked
/// out of sight where <see cref="Parking"/> finds a spot (on the far side of its own monitor, nearest that monitor,
/// so Windows keeps it there at that monitor's DPI). Free edges keep the sliver.
/// </summary>
/// <param name="Parking">Where parked columns go; null (or no safe spot) falls back to the sliver at that edge.</param>
public sealed record StripEdges(bool LeftShared, bool RightShared, Parking? Parking = null)
{
    /// <summary>No neighbors: every edge keeps the sliver (single monitor).</summary>
    public static readonly StripEdges Free = new(false, false);

    /// <param name="monitor">The strip's monitor bounds.</param>
    /// <param name="all">Bounds of every monitor, including <paramref name="monitor"/>.</param>
    /// <param name="frame">Invisible-border allowance for the parking check (see <see cref="Parking"/>).</param>
    public static StripEdges For(Rect monitor, IReadOnlyCollection<Rect> all, int gap,
        int frame = Parking.DefaultFrameAllowance)
    {
        bool left = false, right = false;
        foreach (var other in all)
        {
            if (other == monitor || other.Y >= monitor.Bottom || monitor.Y >= other.Bottom) continue;
            if (other.X < monitor.X && other.Right < monitor.Right) left = true;
            if (other.X > monitor.X && other.Right > monitor.Right) right = true;
        }
        return new StripEdges(left, right, left || right ? new Parking(monitor, all, gap, frame) : null);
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
        scroll = Math.Clamp(scroll, 0, MaxOf(total, W));
        strip.ScrollOffset = scroll;
        return Place(strip, workArea, s, edges, xs, ws, scroll);
    }

    /// <summary>
    /// Same placement as <see cref="Compute"/> but at a given scroll offset (rounded, clamped to 0..MaxScroll), for
    /// gesture-driven scrolling. Does not touch <c>strip.ScrollOffset</c>.
    /// </summary>
    public static IReadOnlyList<WindowPlacement> ComputeAt(Strip strip, Rect workArea, LayoutSettings s,
        StripEdges? edges, double scrollOffset)
    {
        edges ??= StripEdges.Free;
        if (strip.Columns.Count == 0) return Array.Empty<WindowPlacement>();
        var (xs, ws, total) = Measure(strip, workArea.Width, s.Gap);
        int max = MaxOf(total, workArea.Width);
        double clean = double.IsNaN(scrollOffset) ? 0 : scrollOffset;
        int scroll = (int)Math.Clamp(Math.Round(clean, MidpointRounding.AwayFromZero), 0, max);
        return Place(strip, workArea, s, edges, xs, ws, scroll);
    }

    /// <summary>The largest scroll offset: the strip's end meets the right edge (0 when everything fits).</summary>
    public static int MaxScroll(Strip strip, Rect workArea, LayoutSettings s)
    {
        if (strip.Columns.Count == 0) return 0;
        var (_, _, total) = Measure(strip, workArea.Width, s.Gap);
        return MaxOf(total, workArea.Width);
    }

    /// <summary>Per column, the scroll offset that puts it at the left edge (its x minus the gap), clamped to MaxScroll.</summary>
    public static IReadOnlyList<int> ColumnStarts(Strip strip, Rect workArea, LayoutSettings s)
    {
        if (strip.Columns.Count == 0) return Array.Empty<int>();
        var (xs, _, total) = Measure(strip, workArea.Width, s.Gap);
        int max = MaxOf(total, workArea.Width);
        var starts = new int[xs.Length];
        for (int i = 0; i < xs.Length; i++) starts[i] = Math.Clamp(xs[i] - s.Gap, 0, max);
        return starts;
    }

    /// <summary>The true strip-space x of each column (before any scroll offset).</summary>
    public static IReadOnlyList<int> ColumnXs(Strip strip, Rect workArea, LayoutSettings s) =>
        strip.Columns.Count == 0 ? Array.Empty<int>() : Measure(strip, workArea.Width, s.Gap).xs;

    private static IReadOnlyList<WindowPlacement> Place(Strip strip, Rect workArea, LayoutSettings s,
        StripEdges edges, int[] xs, int[] ws, int scroll)
    {
        var cols = strip.Columns;
        int g = s.Gap;
        var result = new List<WindowPlacement>(cols.Count);
        int height = workArea.Height - 2 * g;
        for (int i = 0; i < cols.Count; i++)
        {
            int screenX = workArea.X + xs[i] - scroll;
            bool pastLeft = edges.LeftShared && screenX < workArea.X;
            bool pastRight = !pastLeft && edges.RightShared && screenX + ws[i] > workArea.Right;
            if ((pastLeft || pastRight) && edges.Parking?.Find(pastLeft, ws[i], height, workArea) is { } parked)
            {
                result.Add(new WindowPlacement(cols[i].Hwnd, parked, Parked: true));
                continue;
            }
            // Free edge, or no safe parking spot: the sliver (never strand a window out of reach).
            int placedX = Math.Min(Math.Max(screenX, workArea.X + s.EdgeSliver - ws[i]), workArea.Right - s.EdgeSliver);
            result.Add(new WindowPlacement(cols[i].Hwnd, new Rect(placedX, workArea.Y + g, ws[i], height),
                Parked: pastLeft || pastRight));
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

    private static int MaxOf(int total, int workWidth) => Math.Max(0, total - workWidth);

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
