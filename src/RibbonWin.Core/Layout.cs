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
    /// <summary>
    /// Places every window of the strip, scrolling minimally so the focused window's group (stack) is fully in
    /// view. Geometry is per group: its first column's width; a group of k windows splits the height equally.
    /// </summary>
    /// <param name="edges">Which edges border another monitor; null means none (<see cref="StripEdges.Free"/>).</param>
    public static IReadOnlyList<WindowPlacement> Compute(Strip strip, Rect workArea, LayoutSettings s, StripEdges? edges = null)
    {
        edges ??= StripEdges.Free;
        if (strip.Columns.Count == 0) return Array.Empty<WindowPlacement>();

        int W = workArea.Width, g = s.Gap;
        var m = Measure(strip, W, g);

        int scroll = strip.ScrollOffset;
        int f = strip.Focused is { } focused ? strip.GroupIndexOf(focused.Hwnd) : -1;
        if (f >= 0)
        {
            int x = m.Xs[f], w = m.Ws[f];
            if (w + 2 * g > W || x - g < scroll) scroll = x - g;
            else if (x + w + g > scroll + W) scroll = x + w + g - W;
        }
        scroll = Math.Clamp(scroll, 0, MaxOf(m.Total, W));
        strip.ScrollOffset = scroll;
        return Place(strip, workArea, s, edges, m, scroll);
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
        var m = Measure(strip, workArea.Width, s.Gap);
        int max = MaxOf(m.Total, workArea.Width);
        double clean = double.IsNaN(scrollOffset) ? 0 : scrollOffset;
        int scroll = (int)Math.Clamp(Math.Round(clean, MidpointRounding.AwayFromZero), 0, max);
        return Place(strip, workArea, s, edges, m, scroll);
    }

    /// <summary>The largest scroll offset: the strip's end meets the right edge (0 when everything fits).</summary>
    public static int MaxScroll(Strip strip, Rect workArea, LayoutSettings s)
    {
        if (strip.Columns.Count == 0) return 0;
        return MaxOf(Measure(strip, workArea.Width, s.Gap).Total, workArea.Width);
    }

    /// <summary>
    /// Per group (stack), the scroll offset that puts it at the left edge (its x minus the gap), clamped to
    /// MaxScroll. Indexes are group indexes (<see cref="Strip.Groups"/>), as in <see cref="Carousel.SettleTarget"/>.
    /// </summary>
    public static IReadOnlyList<int> ColumnStarts(Strip strip, Rect workArea, LayoutSettings s)
    {
        if (strip.Columns.Count == 0) return Array.Empty<int>();
        var m = Measure(strip, workArea.Width, s.Gap);
        int max = MaxOf(m.Total, workArea.Width);
        var starts = new int[m.Xs.Length];
        for (int i = 0; i < starts.Length; i++) starts[i] = Math.Clamp(m.Xs[i] - s.Gap, 0, max);
        return starts;
    }

    /// <summary>The true strip-space x of each group (before any scroll offset).</summary>
    public static IReadOnlyList<int> ColumnXs(Strip strip, Rect workArea, LayoutSettings s) =>
        strip.Columns.Count == 0 ? Array.Empty<int>() : Measure(strip, workArea.Width, s.Gap).Xs;

    /// <summary>The pixel width of each group.</summary>
    public static IReadOnlyList<int> ColumnWidths(Strip strip, Rect workArea, LayoutSettings s) =>
        strip.Columns.Count == 0 ? Array.Empty<int>() : Measure(strip, workArea.Width, s.Gap).Ws;

    /// <summary>The windows of group <paramref name="groupIndex"/>, top to bottom; empty if out of range.</summary>
    public static IReadOnlyList<Column> GroupOf(Strip strip, int groupIndex)
    {
        var groups = strip.Groups;
        if (groupIndex < 0 || groupIndex >= groups.Count) return Array.Empty<Column>();
        var g = groups[groupIndex];
        return strip.Columns.Skip(g.Start).Take(g.Count).ToArray();
    }

    private static IReadOnlyList<WindowPlacement> Place(Strip strip, Rect workArea, LayoutSettings s,
        StripEdges edges, Measured m, int scroll)
    {
        var cols = strip.Columns;
        int g = s.Gap;
        var result = new List<WindowPlacement>(cols.Count);
        int full = workArea.Height - 2 * g;
        for (int gi = 0; gi < m.Groups.Count; gi++)
        {
            var group = m.Groups[gi];
            int w = m.Ws[gi];
            int screenX = workArea.X + m.Xs[gi] - scroll;
            bool pastLeft = edges.LeftShared && screenX < workArea.X;
            bool pastRight = !pastLeft && edges.RightShared && screenX + w > workArea.Right;
            // Free edge, or no safe parking spot: the sliver (never strand a window out of reach).
            int placedX = Math.Min(Math.Max(screenX, workArea.X + s.EdgeSliver - w), workArea.Right - s.EdgeSliver);

            int k = group.Count;
            int each = (full - (k - 1) * g) / k;
            for (int j = 0; j < k; j++)
            {
                var hwnd = cols[group.Start + j].Hwnd;
                int y = workArea.Y + g + j * (each + g);
                int height = j == k - 1 ? workArea.Y + g + full - y : each; // the last absorbs rounding
                if ((pastLeft || pastRight) && edges.Parking?.Find(pastLeft, w, height, workArea) is { } parked)
                {
                    result.Add(new WindowPlacement(hwnd, parked, Parked: true));
                    continue;
                }
                result.Add(new WindowPlacement(hwnd, new Rect(placedX, y, w, height), Parked: pastLeft || pastRight));
            }
        }
        return result;
    }

    /// <summary>
    /// Where a full-height column of <paramref name="width"/> goes when it is far past the strip's LEFT edge, as
    /// <see cref="Compute"/> places it: parked out of view at a shared edge, else the sliver. The windows a temporary
    /// layout (<see cref="ActiveLayout"/>) doesn't use share this one spot. Hwnd is 0.
    /// </summary>
    public static WindowPlacement ParkedSpot(Rect workArea, LayoutSettings s, StripEdges? edges, int width)
    {
        edges ??= StripEdges.Free;
        int height = workArea.Height - 2 * s.Gap;
        if (edges.LeftShared && edges.Parking?.Find(true, width, height, workArea) is { } parked)
            return new WindowPlacement(0, parked, Parked: true);
        return new WindowPlacement(0, new Rect(workArea.X + s.EdgeSliver - width, workArea.Y + s.Gap, width, height),
            Parked: edges.LeftShared);
    }

    /// <summary>
    /// The placements that still need a move: not already at their rect (so a focus change only moves what
    /// changed), and not for a hung window (moving one would block us until it answers).
    /// </summary>
    public static List<WindowPlacement> NeedingMove(IEnumerable<WindowPlacement> placements,
        Func<nint, Rect> currentBounds, Func<nint, bool> isHung) =>
        placements.Where(p => currentBounds(p.Hwnd) != p.Rect && !isHung(p.Hwnd)).ToList();

    /// <summary>The group (stack) index under a drop at <paramref name="dropCenterScreenX"/>, for <see cref="Strip.MoveTo"/>.</summary>
    public static int DropIndex(Strip strip, Rect workArea, LayoutSettings s, int dropCenterScreenX)
    {
        if (strip.Columns.Count == 0) return 0;

        var m = Measure(strip, workArea.Width, s.Gap);
        int stripX = dropCenterScreenX - workArea.X + strip.ScrollOffset;
        for (int i = 0; i < m.Xs.Length; i++)
            if (stripX < m.Xs[i] + m.Ws[i] + s.Gap / 2) return i;
        return m.Xs.Length - 1;
    }

    private static int MaxOf(int total, int workWidth) => Math.Max(0, total - workWidth);

    /// <summary>Per group: its x in strip space and pixel width (from its first column); and the strip's total width.</summary>
    private sealed record Measured(IReadOnlyList<ColumnGroup> Groups, int[] Xs, int[] Ws, int Total);

    private static Measured Measure(Strip strip, int workWidth, int gap)
    {
        var cols = strip.Columns;
        var groups = strip.Groups;
        var xs = new int[groups.Count];
        var ws = new int[groups.Count];
        int x = gap;
        for (int i = 0; i < groups.Count; i++)
        {
            ws[i] = WidthSteps.ColumnPixelWidth(cols[groups[i].Start].Width, workWidth, gap);
            xs[i] = x;
            x += ws[i] + gap;
        }
        return new Measured(groups, xs, ws, x);
    }
}
