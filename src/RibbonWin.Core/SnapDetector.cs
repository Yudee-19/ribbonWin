namespace RibbonWin.Core;

/// <summary>
/// Tells a resize or move the user made without a drag (keyboard Snap, Snap Layouts) apart from our own moves.
/// Baseline per window = the rect it settled at after our last move. Events while we are applying, or
/// within the quiet period after, only refresh that baseline (so a window that refuses our rect never
/// counts); later, a change of position or size beyond the threshold counts once.
/// </summary>
public sealed class SnapDetector(long quietMs, int thresholdPx)
{
    private readonly Dictionary<nint, (long Tick, Rect Rect)> _baseline = new();
    private readonly List<nint> _batch = [];
    private readonly HashSet<nint> _sameStepUsed = [];
    private bool _applying;

    /// <summary>Call before moving windows; records the requested rects.</summary>
    public void BeginApply(IEnumerable<(nint Hwnd, Rect Rect)> placements, long now)
    {
        _applying = true;
        _batch.Clear();
        foreach (var (hwnd, rect) in placements)
        {
            _baseline[hwnd] = (now, rect);
            _batch.Add(hwnd);
        }
    }

    /// <summary>Call after the moves return; the quiet period counts from here.</summary>
    public void EndApply(long now)
    {
        _applying = false;
        foreach (var hwnd in _batch)
            if (_baseline.TryGetValue(hwnd, out var b)) _baseline[hwnd] = (now, b.Rect);
        _batch.Clear();
    }

    public bool IsUserChange(nint hwnd, Rect visible, long now)
    {
        if (!_baseline.TryGetValue(hwnd, out var b)) return false;
        if (_applying || now - b.Tick <= quietMs)
        {
            _baseline[hwnd] = (b.Tick, visible); // the window's answer to our move
            return false;
        }
        if (!Differs(visible, b.Rect)) return false;
        _baseline[hwnd] = (now, visible);
        return true;
    }

    /// <summary>
    /// A user change that kept the window's width step (e.g. Snap to the other half) still needs one re-layout,
    /// but a window that moves itself back after each of our moves must not loop: true once per window until
    /// <see cref="Rearm"/> (call it when the window gets the foreground or its width step really changes).
    /// </summary>
    public bool TrySameStepRelayout(nint hwnd) => _sameStepUsed.Add(hwnd);

    public void Rearm(nint hwnd) => _sameStepUsed.Remove(hwnd);

    public void Forget(nint hwnd)
    {
        _baseline.Remove(hwnd);
        _sameStepUsed.Remove(hwnd);
    }

    public void Clear()
    {
        _baseline.Clear();
        _sameStepUsed.Clear();
        _batch.Clear();
        _applying = false;
    }

    private bool Differs(Rect a, Rect b) =>
        Math.Abs(a.X - b.X) > thresholdPx || Math.Abs(a.Y - b.Y) > thresholdPx
        || Math.Abs(a.Width - b.Width) > thresholdPx || Math.Abs(a.Height - b.Height) > thresholdPx;
}
