namespace RibbonWin.Core;

/// <summary>
/// Tells user drags apart from our own moves. Only a user drag produces
/// EVENT_SYSTEM_MOVESIZESTART; our SetWindowPos calls never do, so a
/// MOVESIZEEND without a matching start is never counted as a user drag.
/// </summary>
public sealed class DragTracker
{
    private readonly HashSet<nint> _started = [];

    public void OnMoveSizeStart(nint hwnd) => _started.Add(hwnd);

    /// <summary>True only if a start was seen for this window; clears that window's state.</summary>
    public bool OnMoveSizeEnd(nint hwnd) => _started.Remove(hwnd);

    /// <summary>True while a user drag or resize of this window is in progress.</summary>
    public bool IsActive(nint hwnd) => _started.Contains(hwnd);

    /// <summary>Forgets every drag in progress (e.g. one interrupted by Pause, whose MOVESIZEEND we ignored).</summary>
    public void Clear() => _started.Clear();
}
