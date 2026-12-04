namespace RibbonWin.Core;

/// <summary>
/// Tells user drags apart from our own moves. Only a user drag produces
/// EVENT_SYSTEM_MOVESIZESTART; our SetWindowPos calls never do, so a
/// MOVESIZEEND without a matching start is never counted as a user drag.
/// It also keeps the window's rect at the start, so the end can tell a move from a resize (<see cref="DragClassifier"/>).
/// </summary>
public sealed class DragTracker
{
    private readonly Dictionary<nint, Rect?> _started = [];

    /// <param name="start">The window's visible rect when the drag or resize began, if known.</param>
    public void OnMoveSizeStart(nint hwnd, Rect? start = null) => _started[hwnd] = start;

    /// <summary>True only if a start was seen for this window; clears that window's state.</summary>
    public bool OnMoveSizeEnd(nint hwnd) => _started.Remove(hwnd);

    /// <summary>As <see cref="OnMoveSizeEnd(nint)"/>, also giving the rect recorded at the start (null if none).</summary>
    public bool OnMoveSizeEnd(nint hwnd, out Rect? start) => _started.Remove(hwnd, out start);

    /// <summary>True while a user drag or resize of this window is in progress.</summary>
    public bool IsActive(nint hwnd) => _started.ContainsKey(hwnd);

    /// <summary>Forgets every drag in progress (e.g. one interrupted by Pause, whose MOVESIZEEND we ignored).</summary>
    public void Clear() => _started.Clear();
}
