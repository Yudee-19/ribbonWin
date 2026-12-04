namespace RibbonWin.Core;

/// <summary>
/// Tells a resize the user made without a drag (keyboard Snap, Snap Layouts) apart from our own moves.
/// Baseline per window = the width it settled at after our last move. Events while we are applying, or
/// within the quiet period after, only refresh that baseline (so a window that refuses our width never
/// counts); later, a width change beyond the threshold counts once.
/// </summary>
public sealed class SnapDetector(long quietMs, int thresholdPx)
{
    private readonly Dictionary<nint, (long Tick, int Width)> _baseline = new();
    private readonly List<nint> _batch = [];
    private bool _applying;

    /// <summary>Call before moving windows; records the requested widths.</summary>
    public void BeginApply(IEnumerable<(nint Hwnd, int Width)> placements, long now)
    {
        _applying = true;
        _batch.Clear();
        foreach (var (hwnd, width) in placements)
        {
            _baseline[hwnd] = (now, width);
            _batch.Add(hwnd);
        }
    }

    /// <summary>Call after the moves return; the quiet period counts from here.</summary>
    public void EndApply(long now)
    {
        _applying = false;
        foreach (var hwnd in _batch)
            if (_baseline.TryGetValue(hwnd, out var b)) _baseline[hwnd] = (now, b.Width);
        _batch.Clear();
    }

    public bool IsUserResize(nint hwnd, int visibleWidth, long now)
    {
        if (!_baseline.TryGetValue(hwnd, out var b)) return false;
        if (_applying || now - b.Tick <= quietMs)
        {
            _baseline[hwnd] = (b.Tick, visibleWidth); // the window's answer to our move
            return false;
        }
        if (Math.Abs(visibleWidth - b.Width) <= thresholdPx) return false;
        _baseline[hwnd] = (now, visibleWidth);
        return true;
    }

    public void Forget(nint hwnd) => _baseline.Remove(hwnd);

    public void Clear()
    {
        _baseline.Clear();
        _batch.Clear();
        _applying = false;
    }
}
