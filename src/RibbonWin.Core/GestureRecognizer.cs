namespace RibbonWin.Core;

/// <summary>One touchpad sample: contact centroid normalized 0..1 across the pad (Y grows downward).</summary>
public readonly record struct TouchFrame(double TimeMs, int Contacts, double X, double Y);

public abstract record GestureEvent;
public sealed record SlideStarted : GestureEvent;
/// <summary>
/// DeltaX / DeltaY are the change in pad fraction since the last event (Y grows downward). The slide is locked
/// horizontal, so tiling uses only DeltaX; the paused app switcher also steps rows with DeltaY.
/// </summary>
public sealed record SlideMoved(double DeltaX, double DeltaY = 0) : GestureEvent;
/// <summary>VelocityX is in pad fractions per second over the last 80 ms.</summary>
public sealed record SlideEnded(double VelocityX) : GestureEvent;
public sealed record SwipedUp : GestureEvent;
public sealed record SwipedDown : GestureEvent;
/// <summary>
/// The gesture locked onto the vertical axis (fingers moved past the lock travel, up or down). Only with
/// <c>verticalMoves: true</c>; the <see cref="SwipedUp"/> / <see cref="SwipedDown"/> still follows further on.
/// </summary>
public sealed record VerticalStarted(bool Up) : GestureEvent;
/// <summary>
/// After <see cref="VerticalStarted"/>, while the same fingers stay down: the change in pad fraction (Y grows
/// downward) since the previous event. Only with <c>verticalMoves: true</c>.
/// </summary>
public sealed record VerticalMoved(double DeltaY) : GestureEvent;

/// <summary>Turns touchpad frames into three-finger slide / swipe events. Pure logic, no I/O.</summary>
/// <param name="verticalMoves">
/// Also report <see cref="VerticalStarted"/> at the vertical lock and <see cref="VerticalMoved"/> from then until the
/// fingers lift (paused-mode volume steps). Off, a swipe is one event and the rest of the gesture is silent.
/// </param>
public sealed class GestureRecognizer(bool verticalMoves = false)
{
    private const int Fingers = 3;
    private const double LockTravel = 0.03;
    private const double SwipeTravel = 0.08;
    private const double VelocityWindowMs = 80;

    private enum Phase { Idle, Undecided, Sliding, Vertical, Done, Blocked }

    private Phase _phase = Phase.Idle;
    private double _startX, _startY, _lastX, _lastY;
    private readonly List<(double T, double X)> _samples = new();

    /// <summary>
    /// A fresh recognizer (with vertical moves) for a gesture mode that just began (pause, resume, settings). Fingers
    /// still down from the previous mode are ignored until every finger lifts, so they can't start a gesture here.
    /// </summary>
    public static GestureRecognizer ForModeSwitch(bool fingersDown)
    {
        var r = new GestureRecognizer(verticalMoves: true);
        if (fingersDown) r.BlockUntilLift();
        return r;
    }

    public IReadOnlyList<GestureEvent> Feed(TouchFrame f)
    {
        var events = new List<GestureEvent>();

        if (f.Contacts == 0) { EndActive(events, f.TimeMs); return events; }

        if (f.Contacts > Fingers)
        {
            // 4+ fingers: end any active gesture, then stay silent until all fingers lift.
            EndActive(events, f.TimeMs);
            _phase = Phase.Blocked;
            return events;
        }

        if (f.Contacts < Fingers)
        {
            if (_phase == Phase.Blocked) return events;
            EndActive(events, f.TimeMs);
            _phase = Phase.Idle;
            return events;
        }

        // Exactly 3 contacts.
        switch (_phase)
        {
            case Phase.Blocked:
                return events;
            case Phase.Done:
                if (verticalMoves && f.Y != _lastY)
                {
                    events.Add(new VerticalMoved(f.Y - _lastY));
                    _lastY = f.Y;
                }
                return events;
            case Phase.Idle:
                _startX = _lastX = f.X;
                _startY = f.Y;
                _samples.Clear();
                AddSample(f);
                _phase = Phase.Undecided;
                return events;
        }

        AddSample(f);
        double dx = f.X - _startX, dy = f.Y - _startY;

        if (_phase == Phase.Undecided)
        {
            if (Math.Abs(dx) <= LockTravel && Math.Abs(dy) <= LockTravel) return events;
            if (Math.Abs(dx) >= Math.Abs(dy))
            {
                _phase = Phase.Sliding;
                events.Add(new SlideStarted());
                events.Add(new SlideMoved(dx, dy));
                _lastX = f.X;
                _lastY = f.Y;
                return events;
            }
            _phase = Phase.Vertical;
            if (verticalMoves)
            {
                events.Add(new VerticalStarted(Up: dy < 0));
                _lastY = f.Y;
            }
        }
        else if (_phase == Phase.Vertical && verticalMoves && f.Y != _lastY)
        {
            events.Add(new VerticalMoved(f.Y - _lastY));
            _lastY = f.Y;
        }

        if (_phase == Phase.Sliding)
        {
            events.Add(new SlideMoved(f.X - _lastX, f.Y - _lastY));
            _lastX = f.X;
            _lastY = f.Y;
        }
        else if (_phase == Phase.Vertical && Math.Abs(dy) > SwipeTravel)
        {
            events.Add(dy < 0 ? new SwipedUp() : new SwipedDown());
            _phase = Phase.Done;
        }
        return events;
    }

    /// <summary>
    /// Drops the gesture in progress without an event (the caller already ended it) and ignores every frame until all
    /// fingers lift. For a slide whose frames stopped arriving: a hand still resting when they resume must not start
    /// a new gesture (a vertical drift would fire a swipe).
    /// </summary>
    public void BlockUntilLift()
    {
        _samples.Clear();
        _phase = Phase.Blocked;
    }

    private void EndActive(List<GestureEvent> events, double tEnd)
    {
        if (_phase == Phase.Sliding) events.Add(new SlideEnded(Velocity(tEnd)));
        _samples.Clear();
        _phase = Phase.Idle;
    }

    private void AddSample(TouchFrame f)
    {
        _samples.Add((f.TimeMs, f.X));
        // Keep the newest sample at or before the cutoff, drop anything older.
        double cutoff = f.TimeMs - VelocityWindowMs;
        int keepFrom = 0;
        for (int i = 0; i < _samples.Count; i++)
            if (_samples[i].T <= cutoff) keepFrom = i;
        if (keepFrom > 0) _samples.RemoveRange(0, keepFrom);
    }

    // Velocity relative to the end frame's time: a pause before lifting means no flick.
    private double Velocity(double tEnd)
    {
        if (_samples.Count < 2) return 0;
        double cutoff = tEnd - VelocityWindowMs;
        var last = _samples[^1];
        if (last.T < cutoff) return 0;
        var first = _samples[0];
        foreach (var s in _samples)
            if (s.T <= cutoff) first = s;
        double elapsed = last.T - first.T;
        return elapsed <= 0 ? 0 : (last.X - first.X) / (elapsed / 1000.0);
    }
}
