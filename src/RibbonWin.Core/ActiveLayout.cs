namespace RibbonWin.Core;

/// <summary>What <see cref="ActiveLayout.Release(nint, Func{nint, bool})"/> did.</summary>
public enum ReleaseResult
{
    /// <summary>The window was not in a cell: nothing changed.</summary>
    NotACellWindow,
    /// <summary>The window left its cell; other cell windows remain.</summary>
    Released,
    /// <summary>The window left its cell and no cell window is left in the strip: the layout should end.</summary>
    NoCellWindowLeft,
}

/// <summary>
/// A temporary layout on one strip: a placement override. The strip itself (order, widths, stacks, scroll) is never
/// changed; its windows in <see cref="CellWindows"/> sit in their cells, the others share one parked spot.
/// </summary>
/// <param name="CellWindows">The windows by cell (see <see cref="Presets.CellRects"/>); padded with 0 (an empty cell).</param>
/// <param name="WorkArea">The work area the cells fill.</param>
public sealed class ActiveLayout(LayoutShape Shape, IReadOnlyList<nint> CellWindows, Rect WorkArea)
{
    /// <summary>How long after a cell window closed or minimized an activation of a parked window is Windows' fallback.</summary>
    public const long GraceMs = 500;

    private readonly nint[] _cells = [.. CellWindows.Take(Presets.Cells(Shape)),
        .. Enumerable.Repeat((nint)0, Math.Max(0, Presets.Cells(Shape) - CellWindows.Count))];
    /// <summary>Windows the user snapped or dragged out of their cell: left where the user put them.</summary>
    private readonly HashSet<nint> _released = [];
    private long? _vacatedAt;

    public LayoutShape Shape { get; } = Shape;
    public IReadOnlyList<nint> CellWindows => _cells;
    public Rect WorkArea { get; } = WorkArea;

    /// <summary>The cell of <paramref name="hwnd"/>, or -1.</summary>
    public int CellOf(nint hwnd) => hwnd == 0 ? -1 : Array.IndexOf(_cells, hwnd);

    /// <summary>True for a window of the strip that is parked: neither in a cell nor released by the user.</summary>
    public bool IsParked(nint hwnd) => hwnd != 0 && CellOf(hwnd) < 0 && !_released.Contains(hwnd);

    /// <summary>A cell window closed, minimized or was destroyed: its cell is empty and the grace period starts.</summary>
    public bool Vacate(nint hwnd, long now)
    {
        int cell = CellOf(hwnd);
        if (cell < 0) return false;
        _cells[cell] = 0;
        _vacatedAt = now;
        return true;
    }

    /// <summary>A cell window was snapped or dragged: its cell is empty and the window is left alone (not parked).</summary>
    public bool Release(nint hwnd)
    {
        int cell = CellOf(hwnd);
        if (cell < 0) return false;
        _cells[cell] = 0;
        _released.Add(hwnd);
        return true;
    }

    /// <summary>
    /// <see cref="Release(nint)"/>, also telling whether any cell still holds a window for which
    /// <paramref name="inStrip"/> is true.
    /// </summary>
    public ReleaseResult Release(nint hwnd, Func<nint, bool> inStrip)
    {
        if (!Release(hwnd)) return ReleaseResult.NotACellWindow;
        return HasCellWindowIn(inStrip) ? ReleaseResult.Released : ReleaseResult.NoCellWindowLeft;
    }

    /// <summary>
    /// The layouts a display change ends: those whose monitor is gone (<paramref name="workAreaNow"/> null), whose
    /// monitor's work area is no longer the one the cells fill, or whose strip was re-keyed (windows moved in or out).
    /// The others (wallpaper change, resume with nothing changed) stay on.
    /// </summary>
    public static IReadOnlyList<TKey> EndedByDisplayChange<TKey>(IEnumerable<KeyValuePair<TKey, ActiveLayout>> layouts,
        Func<TKey, Rect?> workAreaNow, IEnumerable<TKey> rekeyed)
    {
        var moved = rekeyed.ToHashSet();
        return [.. layouts
            .Where(l => workAreaNow(l.Key) is not { } work || work != l.Value.WorkArea || moved.Contains(l.Key))
            .Select(l => l.Key)];
    }

    /// <summary>
    /// Starts the grace period without emptying a cell: a focused window that wasn't in a cell (one the user snapped
    /// out) went away, so the next activation is Windows' fallback too.
    /// </summary>
    public void StartGrace(long now) => _vacatedAt = now;

    /// <summary>Within <see cref="GraceMs"/> of the last <see cref="Vacate"/> or <see cref="StartGrace"/>.</summary>
    public bool InGrace(long now) => _vacatedAt is { } at && now - at <= GraceMs;

    /// <summary>True if some cell still holds a window for which <paramref name="inStrip"/> is true.</summary>
    public bool HasCellWindowIn(Func<nint, bool> inStrip) => _cells.Any(h => h != 0 && inStrip(h));

    /// <summary>
    /// The window in the cell above (<paramref name="dir"/> &lt; 0) or below, or 0 (none, empty, or no longer
    /// <paramref name="present"/> in the strip).
    /// </summary>
    public nint UpDown(nint hwnd, int dir, Func<nint, bool>? present = null)
    {
        int cell = CellOf(hwnd);
        if (cell < 0) return 0;
        int next = Presets.UpDownNeighbors(Shape, cell)[dir < 0 ? 0 : 1];
        if (next < 0 || _cells[next] == 0) return 0;
        return present is null || present(_cells[next]) ? _cells[next] : 0;
    }

    /// <summary>
    /// Where the strip's windows go: cell windows into their cells, released windows nowhere (not moved), every other
    /// window to <paramref name="parkedSpot"/>. A cell window no longer in <paramref name="stripWindows"/> is skipped.
    /// </summary>
    /// <param name="parked">Whether the spot is out of view past a shared edge (<see cref="WindowPlacement.Parked"/>).</param>
    public IReadOnlyList<WindowPlacement> Placements(IEnumerable<nint> stripWindows, int gap, Rect parkedSpot, bool parked)
    {
        var rects = Presets.CellRects(Shape, WorkArea, gap);
        var result = new List<WindowPlacement>();
        foreach (var hwnd in stripWindows)
        {
            int cell = CellOf(hwnd);
            if (cell >= 0) result.Add(new WindowPlacement(hwnd, rects[cell]));
            else if (!_released.Contains(hwnd)) result.Add(new WindowPlacement(hwnd, parkedSpot, parked));
        }
        return result;
    }
}
