using System.Diagnostics;
using System.Runtime.InteropServices;
using static GestureSpike.Native;

namespace GestureSpike;

internal enum GestureSource { Touchpad, Wheel }

/// <summary>One managed window: what it looked like before the spike, and its invisible-border margins.</summary>
internal sealed class Column(nint hwnd, RECT originalOuter, WINDOWPLACEMENT originalPlacement, bool wasMaximized, string title)
{
    public nint Hwnd = hwnd;
    public RECT OriginalOuter = originalOuter;
    public WINDOWPLACEMENT OriginalPlacement = originalPlacement;
    public bool WasMaximized = wasMaximized;
    public string Title = title;
    public int MarginLeft, MarginTop; // outer.Left - visible.Left etc. (negative or zero)
}

/// <summary>
/// The strip. Input threads call BeginGesture/MoveBy/EndGesture (cheap, under a lock); a dedicated render thread
/// applies at most one DeferWindowPos batch per frame with the latest offset, and runs the settle animation.
/// </summary>
internal sealed class Carousel
{
    // ---- Tunables -------------------------------------------------------------------------------------------------
    public const int Gap = 8;
    public const bool ClampToEdgeSliver = true;   // keep >= EdgeSliver px of off-screen columns visible (like RibbonWin)
    public const int EdgeSliver = 12;
    public const bool UseAsyncWindowPos = false;  // add SWP_ASYNCWINDOWPOS to the DeferWindowPos flags
    public const double FrameMs = 1000.0 / 60;    // coalescing interval / animation frame
    public const double SettleMs = 180;
    public const double VelocityWindowMs = 80;
    public const double FlingVelocityPxPerSec = 1200; // above this, a release carries on to the next column
    public const double WheelReleaseMs = 150;
    public const double TouchpadSafetyReleaseMs = 1000; // touchpad frames stop arriving without a lift: release anyway

    private const uint MoveFlags = SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOSIZE | SWP_NOOWNERZORDER
                                   | (UseAsyncWindowPos ? SWP_ASYNCWINDOWPOS : 0);

    private readonly List<Column> _cols;
    private readonly RECT _work;
    private readonly int _colWidth, _colHeight;
    private readonly double _maxOffset;
    private readonly object _lock = new();
    private Thread? _thread;
    private volatile bool _running;

    // Gesture state (guarded by _lock)
    private enum Mode { Idle, Dragging, Settling }
    private Mode _mode = Mode.Idle;
    private GestureSource _source;
    private double _offset;               // desired offset while dragging; current value while settling
    private double _lastMoveMs;
    private readonly Queue<(double T, double Offset)> _samples = new();
    private double _settleFrom, _settleTo, _settleStartMs;
    private int _settleTargetIndex;
    private int _pendingMoves;            // MoveBy calls since the last applied frame (for coalescing stats)

    // Render-thread-only
    private double _appliedOffset = double.NaN;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private Metrics _m = new();

    private struct Metrics
    {
        public int Frames, Coalesced, Late, Fallbacks, HungSkips, MoveCalls;
        public double TotalBatchMs, MaxBatchMs;
        public double ReleaseVelocity;
        public void Reset() => this = new Metrics();
    }

    public Carousel(List<Column> cols, RECT work)
    {
        _cols = cols;
        _work = work;
        int workW = work.Right - work.Left;
        _colWidth = (workW - 3 * Gap) / 2;
        _colHeight = work.Bottom - work.Top - 2 * Gap;
        double stripWidth = cols.Count * (_colWidth + Gap) + Gap;
        _maxOffset = Math.Max(0, stripWidth - workW);
    }

    public int Count => _cols.Count;
    public int WorkWidth => _work.Right - _work.Left;

    // ---- Setup and teardown --------------------------------------------------------------------------------------

    /// <summary>Un-maximizes, sizes every column and measures its frame margins, then places the strip at offset 0.</summary>
    public void InitialLayout()
    {
        foreach (var c in _cols)
        {
            if (c.WasMaximized && !IsHungAppWindow(c.Hwnd))
            {
                var p = c.OriginalPlacement;
                p.showCmd = SW_SHOWNOACTIVATE;
                p.flags &= ~WPF_RESTORETOMAXIMIZED;
                SetWindowPlacement(c.Hwnd, ref p);
            }
        }
        for (int i = 0; i < _cols.Count; i++)
        {
            var c = _cols[i];
            int x = ScreenX(i, 0);
            int y = _work.Top + Gap;
            // First pass with the current margins, then re-measure (margins can change with size/state).
            for (int pass = 0; pass < 2; pass++)
            {
                MeasureMargins(c);
                GetWindowRect(c.Hwnd, out var w);
                var v = VisibleBounds(c.Hwnd);
                int extraW = (w.Right - w.Left) - (v.Right - v.Left);
                int extraH = (w.Bottom - w.Top) - (v.Bottom - v.Top);
                SetWindowPos(c.Hwnd, 0, x + c.MarginLeft, y + c.MarginTop, _colWidth + extraW, _colHeight + extraH,
                    SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
            }
            MeasureMargins(c);
        }
        _appliedOffset = 0;
    }

    private static void MeasureMargins(Column c)
    {
        GetWindowRect(c.Hwnd, out var w);
        var v = VisibleBounds(c.Hwnd);
        c.MarginLeft = Math.Clamp(w.Left - v.Left, -16, 0);
        c.MarginTop = Math.Clamp(w.Top - v.Top, -16, 0);
    }

    public void Start()
    {
        _running = true;
        _thread = new Thread(RenderLoop) { IsBackground = true, Name = "render", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    public void Stop()
    {
        _running = false;
        if (_thread != null && _thread != Thread.CurrentThread) _thread.Join(2000);
    }

    /// <summary>Puts every window back where it was. Re-maximizing activates, so the original foreground is restored last.</summary>
    public static void RestoreAll(IEnumerable<Column> cols, nint originalForeground)
    {
        foreach (var c in cols)
        {
            if (!IsWindow(c.Hwnd)) continue;
            var o = c.OriginalOuter;
            if (IsHungAppWindow(c.Hwnd))
            {
                SetWindowPos(c.Hwnd, 0, o.Left, o.Top, o.Right - o.Left, o.Bottom - o.Top,
                    SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_ASYNCWINDOWPOS);
                Console.WriteLine($"  '{c.Title}' is not responding; restore queued (not re-maximized).");
                continue;
            }
            if (c.WasMaximized)
            {
                var p = c.OriginalPlacement;
                p.showCmd = SW_SHOWMAXIMIZED;
                SetWindowPlacement(c.Hwnd, ref p);
            }
            else
            {
                SetWindowPos(c.Hwnd, 0, o.Left, o.Top, o.Right - o.Left, o.Bottom - o.Top,
                    SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
            }
        }
        if (originalForeground != 0 && IsWindow(originalForeground)) Activate(originalForeground);
    }

    // ---- Input side (any thread) ---------------------------------------------------------------------------------

    public void BeginGesture(GestureSource source)
    {
        lock (_lock)
        {
            // Grabbing during a settle continues from wherever the animation is.
            _mode = Mode.Dragging;
            _source = source;
            _samples.Clear();
            _lastMoveMs = Now;
            _samples.Enqueue((_lastMoveMs, _offset));
            _pendingMoves = 0;
            _m.Reset();
        }
    }

    public bool IsDragging(GestureSource source)
    {
        lock (_lock) return _mode == Mode.Dragging && _source == source;
    }

    /// <summary>Positive delta scrolls the strip towards later (right-hand) columns.</summary>
    public void MoveBy(double deltaPx)
    {
        lock (_lock)
        {
            if (_mode != Mode.Dragging) return;
            _offset = Math.Clamp(_offset + deltaPx, 0, _maxOffset);
            _lastMoveMs = Now;
            _samples.Enqueue((_lastMoveMs, _offset));
            while (_samples.Count > 2 && _lastMoveMs - _samples.Peek().T > VelocityWindowMs) _samples.Dequeue();
            _pendingMoves++;
            _m.MoveCalls++;
        }
    }

    public void EndGesture()
    {
        lock (_lock) Release(Now);
    }

    /// <summary>Velocity over the last ~80 ms of samples; picks the snap target and starts the settle. Caller holds the lock.</summary>
    private void Release(double now)
    {
        if (_mode != Mode.Dragging) return;
        double velocity = 0;
        // Wheel releases are detected 150 ms late, so measure relative to the last sample, not "now".
        double end = _source == GestureSource.Wheel ? _lastMoveMs : now;
        var recent = _samples.Where(s => end - s.T <= VelocityWindowMs).ToList();
        if (recent.Count >= 2)
        {
            double dt = (recent[^1].T - recent[0].T) / 1000.0;
            if (dt > 0.005) velocity = (recent[^1].Offset - recent[0].Offset) / dt;
        }
        _m.ReleaseVelocity = velocity;

        double step = _colWidth + Gap;
        int last = _cols.Count - 1;
        int target;
        if (Math.Abs(velocity) > FlingVelocityPxPerSec)
            // A flick carries on to the next snap point in the swipe direction.
            target = velocity > 0 ? (int)Math.Floor(_offset / step + 1e-6) + 1 : (int)Math.Ceiling(_offset / step - 1e-6) - 1;
        else
            target = (int)Math.Round(_offset / step);
        target = Math.Clamp(target, 0, last);

        _settleFrom = _offset;
        _settleTo = Math.Clamp(target * step, 0, _maxOffset);
        _settleStartMs = now;
        _settleTargetIndex = target;
        _mode = Mode.Settling;
    }

    private double Now => _clock.Elapsed.TotalMilliseconds;

    // ---- Render thread -------------------------------------------------------------------------------------------

    private void RenderLoop()
    {
        timeBeginPeriod(1);
        try
        {
            double nextFrame = Now;
            while (_running)
            {
                double now = Now;
                if (now < nextFrame)
                {
                    Thread.Sleep(Math.Max(0, (int)(nextFrame - now) - 1));
                    while (Now < nextFrame) Thread.SpinWait(50);
                    continue;
                }
                nextFrame += FrameMs;
                if (now - nextFrame > FrameMs) nextFrame = now + FrameMs; // fell behind: don't burst

                double target; bool finishedSettle = false; int pending;
                lock (_lock)
                {
                    if (_mode == Mode.Dragging)
                    {
                        double idle = now - _lastMoveMs;
                        if (_source == GestureSource.Wheel && idle > WheelReleaseMs) Release(now);
                        else if (_source == GestureSource.Touchpad && idle > TouchpadSafetyReleaseMs) Release(now);
                    }
                    if (_mode == Mode.Settling)
                    {
                        double t = Math.Clamp((now - _settleStartMs) / SettleMs, 0, 1);
                        double eased = 1 - Math.Pow(1 - t, 3); // ease-out cubic
                        _offset = _settleFrom + (_settleTo - _settleFrom) * eased;
                        if (t >= 1) { _offset = _settleTo; finishedSettle = true; _mode = Mode.Idle; }
                    }
                    target = _offset;
                    pending = _pendingMoves;
                    _pendingMoves = 0;
                }

                if (Math.Abs(target - _appliedOffset) >= 0.5)
                {
                    if (pending > 1) _m.Coalesced += pending - 1;
                    double start = Now;
                    ApplyOffset(target);
                    if (Now - start > FrameMs) _m.Late++;
                }
                if (finishedSettle) FinishGesture();
            }
        }
        finally { timeEndPeriod(1); }
    }

    private void ApplyOffset(double offset)
    {
        var moves = new List<(nint Hwnd, int X, int Y)>(_cols.Count);
        for (int i = 0; i < _cols.Count; i++)
        {
            var c = _cols[i];
            if (!IsWindow(c.Hwnd)) continue;
            if (IsHungAppWindow(c.Hwnd)) { _m.HungSkips++; continue; }
            moves.Add((c.Hwnd, ScreenX(i, offset) + c.MarginLeft, _work.Top + Gap + c.MarginTop));
        }
        if (moves.Count == 0) { _appliedOffset = offset; return; }

        var batch = BeginDeferWindowPos(moves.Count);
        foreach (var (h, x, y) in moves)
        {
            if (batch == 0) break;
            batch = DeferWindowPos(batch, h, 0, x, y, 0, 0, MoveFlags);
        }
        var sw = Stopwatch.StartNew();
        bool ok = batch != 0 && EndDeferWindowPos(batch);
        double ms = sw.Elapsed.TotalMilliseconds;
        if (!ok)
        {
            _m.Fallbacks++;
            if (_m.Fallbacks == 1)
                Console.WriteLine($"  DeferWindowPos batch failed (error {Marshal.GetLastWin32Error()}); falling back to async SetWindowPos.");
            sw.Restart();
            foreach (var (h, x, y) in moves)
                SetWindowPos(h, 0, x, y, 0, 0, MoveFlags | SWP_ASYNCWINDOWPOS);
            ms = sw.Elapsed.TotalMilliseconds;
        }
        _m.Frames++;
        _m.TotalBatchMs += ms;
        _m.MaxBatchMs = Math.Max(_m.MaxBatchMs, ms);
        _appliedOffset = offset;
    }

    /// <summary>Column i's visible left edge on screen at the given offset, optionally clamped to an edge sliver.</summary>
    private int ScreenX(int i, double offset)
    {
        double x = _work.Left + Gap + i * (_colWidth + Gap) - offset;
        if (ClampToEdgeSliver)
            x = Math.Clamp(x, _work.Left + EdgeSliver - _colWidth, _work.Right - EdgeSliver);
        return (int)Math.Round(x);
    }

    private void FinishGesture()
    {
        // Activate the column whose centre is nearest the screen centre (ties go to the left one).
        double screenCentre = _work.Left + WorkWidth / 2.0;
        int best = -1; double bestDist = double.MaxValue;
        for (int i = 0; i < _cols.Count; i++)
        {
            if (!IsWindow(_cols[i].Hwnd)) continue;
            double centre = _work.Left + Gap + i * (_colWidth + Gap) - _appliedOffset + _colWidth / 2.0;
            double d = Math.Abs(centre - screenCentre);
            if (d < bestDist - 0.5) { bestDist = d; best = i; }
        }
        if (best >= 0 && !IsHungAppWindow(_cols[best].Hwnd)) Activate(_cols[best].Hwnd);

        var m = _m;
        double avg = m.Frames > 0 ? m.TotalBatchMs / m.Frames : 0;
        Console.WriteLine(
            $"[{_source}] frames={m.Frames} batch avg={avg:F2}ms max={m.MaxBatchMs:F2}ms coalesced={m.Coalesced} " +
            $"late(>{FrameMs:F1}ms)={m.Late} inputs={m.MoveCalls} release v={m.ReleaseVelocity:F0}px/s " +
            $"-> column {_settleTargetIndex + 1}/{_cols.Count}, active '{(best >= 0 ? Trunc(_cols[best].Title) : "-")}'" +
            (m.HungSkips > 0 ? $" hungSkips={m.HungSkips}" : "") + (m.Fallbacks > 0 ? $" fallbacks={m.Fallbacks}" : ""));
    }

    public static string Trunc(string s) => s.Length <= 40 ? s : s[..39] + "…";
}
