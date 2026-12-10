namespace RibbonWin.Core;

/// <summary>
/// The keys a paused-mode swipe stands for. The app turns each into SendInput; <see cref="AltDown"/> stays held until
/// <see cref="AltUp"/>, and <see cref="Tab"/>, <see cref="ShiftTab"/> and the row arrows are only ever sent while it is
/// held. TaskView / CloseTaskView / ShowDesktop / RestoreWindows are <see cref="VerticalSwipe"/>'s actions, sent
/// exactly as with tiling on.
/// </summary>
public enum PausedKey
{
    /// <summary>Tab opens the app switcher, then moves one app right; Shift+Tab moves one app left.</summary>
    AltDown, Tab, ShiftTab, AltUp,
    /// <summary>Up / Down arrow inside the open app switcher (Alt held): Windows' Alt+Tab grid moves one row.</summary>
    SwitcherUp, SwitcherDown,
    CtrlWinLeft, CtrlWinRight,
    MediaPrev, MediaNext, VolumeUp, VolumeDown,
    TaskView, CloseTaskView, ShowDesktop, RestoreWindows,
}

/// <summary>
/// Turns <see cref="GestureRecognizer"/> events (with <c>verticalMoves: true</c>) into Windows' own three-finger swipe
/// behaviour while tiling is paused, per <see cref="Mode"/>. Pure logic, no I/O.
/// <list type="bullet">
/// <item>Switch apps: Alt down + Tab when a slide starts (the switcher opens). While the fingers stay down, the
/// selection follows them in two dimensions, like Windows' own swipe: Tab / Shift+Tab every further 12% of the pad's
/// width (fingers right / left), Down / Up arrow every further <see cref="AppRowStep"/> of its height (fingers down /
/// up: the row below / above), but no arrow until <see cref="RowArrowDelayMs"/> after the opening Tab (travel before
/// then is kept and sent once it has passed). Alt up when the slide ends switches. A swipe that starts up / down:
/// <see cref="VerticalSwipe"/>.</item>
/// <item>Switch desktops: Ctrl+Win+← / → once per slide, on its first move (fingers left: previous). Up / down: as above.</item>
/// <item>Audio: previous / next track once per slide (fingers left: previous); volume up / down at the vertical lock
/// (<see cref="VerticalStarted"/>, or the swipe if no lock was reported), then one more every further 6% of the pad's
/// height, following the fingers.</item>
/// </list>
/// Alt is released whatever the mode is by then: on <see cref="SlideEnded"/>, on a new slide, and on <see cref="Cancel"/>.
/// </summary>
/// <param name="vertical">Up / down swipes' Task View / show desktop state.</param>
/// <param name="nowMs">
/// A clock in milliseconds: the row arrows wait <see cref="RowArrowDelayMs"/> after the opening Tab.
/// </param>
public sealed class PausedSwipeMapper(VerticalSwipe vertical, Func<double> nowMs)
{
    /// <summary>Pad width per app-switcher step (left / right).</summary>
    public const double AppStep = 0.06;
    /// <summary>
    /// Pad height per app-switcher row step (up / down). A touchpad is about 16:10, so this is about the same reach as
    /// <see cref="AppStep"/> physically (about 7 mm), short like Windows' own swipe.
    /// </summary>
    public const double AppRowStep = 0.10;
    /// <summary>
    /// How long after the opening Tab before a row arrow may be sent. Until Explorer's switcher has keyboard focus, an
    /// arrow can reach the app in front (Alt+Left is a browser's Back), so on a fast flick the rows wait; Tab /
    /// Shift+Tab are handled by the system with Alt held and never wait.
    /// </summary>
    public const double RowArrowDelayMs = 150;
    /// <summary>
    /// A slide frame whose sideways part is more than this many times its vertical part counts no row travel (drift).
    /// 2 keeps any move steeper than about 27° from the horizontal, so a deliberate diagonal still changes rows.
    /// </summary>
    public const double DriftRatio = 2;
    /// <summary>Pad height per volume step.</summary>
    public const double VolumeStep = 0.06;

    private enum State { Idle, Switching, AwaitingDirection, SlideDone, Volume }

    private State _state = State.Idle;
    private bool _skipLockMove;
    private double _travel;
    /// <summary>The app switcher's vertical travel toward the next row step.</summary>
    private double _travelY;
    /// <summary>When the opening Tab of the current switcher was sent.</summary>
    private double _openedAtMs;

    public PausedSwipes Mode { get; set; } = PausedSwipes.SwitchApps;

    /// <summary>True between the <see cref="PausedKey.AltDown"/> and <see cref="PausedKey.AltUp"/> this mapper returned.</summary>
    public bool AltHeld { get; private set; }

    public IReadOnlyList<PausedKey> On(GestureEvent e)
    {
        var keys = new List<PausedKey>();
        switch (e)
        {
            case SlideStarted:
                EndGesture(keys);
                switch (Mode)
                {
                    case PausedSwipes.SwitchApps:
                        keys.Add(PausedKey.AltDown);
                        keys.Add(PausedKey.Tab);
                        AltHeld = true;
                        _openedAtMs = nowMs();
                        _state = State.Switching;
                        // The recognizer's first move is the travel that locked the axis, not a further step.
                        _skipLockMove = true;
                        break;
                    case PausedSwipes.SwitchDesktops or PausedSwipes.Audio:
                        _state = State.AwaitingDirection;
                        break;
                }
                break;

            case SlideMoved m when _state == State.Switching:
                if (_skipLockMove)
                {
                    _skipLockMove = false;
                    break;
                }
                // Each axis steps on its own: a diagonal move can change both column and row.
                _travel += m.DeltaX;
                Step(keys, ref _travel, AppStep, PausedKey.Tab, PausedKey.ShiftTab);
                // Y grows downward: fingers down is the row below. A frame that is mostly sideways is drift, not a row
                // move: with a short row step, a long sideways slide's slow drift would otherwise change rows.
                if (Math.Abs(m.DeltaX) <= DriftRatio * Math.Abs(m.DeltaY)) _travelY += m.DeltaY;
                StepRows(keys);
                break;

            case SlideMoved m when _state == State.AwaitingDirection && m.DeltaX != 0:
                bool left = m.DeltaX < 0;
                if (Mode == PausedSwipes.SwitchDesktops) keys.Add(left ? PausedKey.CtrlWinLeft : PausedKey.CtrlWinRight);
                else if (Mode == PausedSwipes.Audio) keys.Add(left ? PausedKey.MediaPrev : PausedKey.MediaNext);
                _state = State.SlideDone;
                break;

            case SlideEnded:
                EndGesture(keys);
                break;

            case VerticalStarted v:
                EndGesture(keys);
                if (Mode == PausedSwipes.Audio) StartVolume(keys, v.Up);
                break;

            case SwipedUp or SwipedDown when Mode == PausedSwipes.Audio && _state == State.Volume:
                break; // the volume already started at the vertical lock

            case SwipedUp or SwipedDown:
                EndGesture(keys);
                bool up = e is SwipedUp;
                switch (Mode)
                {
                    case PausedSwipes.SwitchApps or PausedSwipes.SwitchDesktops:
                        var action = up ? vertical.OnUp() : vertical.OnDown();
                        if (ToKey(action) is { } key) keys.Add(key);
                        break;
                    case PausedSwipes.Audio:
                        StartVolume(keys, up);
                        break;
                }
                break;

            case VerticalMoved v when _state == State.Volume:
                // Y grows downward: fingers up (negative) raise the volume.
                _travel += v.DeltaY;
                Step(keys, ref _travel, VolumeStep, PausedKey.VolumeDown, PausedKey.VolumeUp);
                break;
        }
        return keys;
    }

    /// <summary>
    /// Ends the gesture in progress without its normal end (watchdog, Pause / Resume, settings applied, quitting, a
    /// start Windows' own swipes took, the fingers lifting): returns <see cref="PausedKey.AltUp"/> if Alt is held, and
    /// ignores the rest of the gesture.
    /// </summary>
    public IReadOnlyList<PausedKey> Cancel()
    {
        var keys = new List<PausedKey>();
        EndGesture(keys);
        return keys;
    }

    /// <summary>
    /// Called on a timer while <see cref="AltHeld"/>: sends the row steps the delay held back if the fingers rest (no
    /// further move would send them).
    /// </summary>
    public IReadOnlyList<PausedKey> Tick()
    {
        var keys = new List<PausedKey>();
        if (_state == State.Switching && AltHeld) StepRows(keys);
        return keys;
    }

    /// <summary>The row arrows for the travel so far, once <see cref="RowArrowDelayMs"/> has passed since the opening Tab.</summary>
    private void StepRows(List<PausedKey> keys)
    {
        if (nowMs() - _openedAtMs < RowArrowDelayMs) return;
        Step(keys, ref _travelY, AppRowStep, PausedKey.SwitcherDown, PausedKey.SwitcherUp);
    }

    private void StartVolume(List<PausedKey> keys, bool up)
    {
        keys.Add(up ? PausedKey.VolumeUp : PausedKey.VolumeDown);
        _travel = 0;
        _state = State.Volume;
    }

    private void EndGesture(List<PausedKey> keys)
    {
        if (AltHeld)
        {
            keys.Add(PausedKey.AltUp);
            AltHeld = false;
        }
        _state = State.Idle;
        _skipLockMove = false;
        _travel = 0;
        _travelY = 0;
    }

    /// <summary>One <paramref name="forward"/> per whole step of positive travel, one <paramref name="back"/> per negative.</summary>
    private static void Step(List<PausedKey> keys, ref double travel, double step, PausedKey forward, PausedKey back)
    {
        while (travel >= step)
        {
            keys.Add(forward);
            travel -= step;
        }
        while (travel <= -step)
        {
            keys.Add(back);
            travel += step;
        }
    }

    private static PausedKey? ToKey(VerticalAction action) => action switch
    {
        VerticalAction.TaskView => PausedKey.TaskView,
        VerticalAction.CloseTaskView => PausedKey.CloseTaskView,
        VerticalAction.ShowDesktop => PausedKey.ShowDesktop,
        VerticalAction.RestoreWindows => PausedKey.RestoreWindows,
        _ => null,
    };
}
