namespace RibbonWin.Core;

/// <summary>
/// The keys a paused-mode swipe stands for. The app turns each into SendInput; <see cref="AltDown"/> stays held until
/// <see cref="AltUp"/>, and <see cref="Tab"/> and the Switcher arrows are only ever sent while it is held. TaskView / CloseTaskView / ShowDesktop / RestoreWindows are <see cref="VerticalSwipe"/>'s
/// actions, sent exactly as with tiling on.
/// </summary>
public enum PausedKey
{
    AltDown, Tab, AltUp,
    /// <summary>The arrow keys inside the open app switcher (Alt held): Windows' Alt+Tab grid moves by one.</summary>
    SwitcherLeft, SwitcherRight, SwitcherUp, SwitcherDown,
    CtrlWinLeft, CtrlWinRight,
    MediaPrev, MediaNext, VolumeUp, VolumeDown,
    TaskView, CloseTaskView, ShowDesktop, RestoreWindows,
}

/// <summary>
/// Turns <see cref="GestureRecognizer"/> events (with <c>verticalMoves: true</c>) into Windows' own three-finger swipe
/// behaviour while tiling is paused, per <see cref="Mode"/>. Pure logic, no I/O.
/// <list type="bullet">
/// <item>Switch apps: Alt down + Tab when a slide starts (the switcher opens). While the fingers stay down, the
/// selection follows them in two dimensions, like Windows' own swipe: Right / Left arrow every further 12% of the pad's
/// width (fingers right / left), Down / Up arrow every further <see cref="AppRowStep"/> of its height (fingers down /
/// up: the row below / above). Alt up when the slide ends switches. A swipe that starts up / down:
/// <see cref="VerticalSwipe"/>.</item>
/// <item>Switch desktops: Ctrl+Win+← / → once per slide, on its first move (fingers left: previous). Up / down: as above.</item>
/// <item>Audio: previous / next track once per slide (fingers left: previous); volume up / down at the vertical lock
/// (<see cref="VerticalStarted"/>, or the swipe if no lock was reported), then one more every further 6% of the pad's
/// height, following the fingers.</item>
/// </list>
/// Alt is released whatever the mode is by then: on <see cref="SlideEnded"/>, on a new slide, and on <see cref="Cancel"/>.
/// </summary>
public sealed class PausedSwipeMapper(VerticalSwipe vertical)
{
    /// <summary>Pad width per app-switcher step (left / right).</summary>
    public const double AppStep = 0.12;
    /// <summary>
    /// Pad height per app-switcher row step (up / down). A touchpad is about 16:10, so this is a shorter reach than
    /// <see cref="AppStep"/> physically, yet enough that the drift of a sideways slide doesn't change rows.
    /// </summary>
    public const double AppRowStep = 0.15;
    /// <summary>Pad height per volume step.</summary>
    public const double VolumeStep = 0.06;

    private enum State { Idle, Switching, AwaitingDirection, SlideDone, Volume }

    private State _state = State.Idle;
    private bool _skipLockMove;
    private double _travel;
    /// <summary>The app switcher's vertical travel toward the next row step.</summary>
    private double _travelY;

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
                Step(keys, ref _travel, AppStep, PausedKey.SwitcherRight, PausedKey.SwitcherLeft);
                _travelY += m.DeltaY; // Y grows downward: fingers down is the row below
                Step(keys, ref _travelY, AppRowStep, PausedKey.SwitcherDown, PausedKey.SwitcherUp);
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
    /// start Windows' own swipes took, the fingers lifting): returns <see cref="PausedKey.AltUp"/> if Alt is held, and ignores the rest of the gesture.
    /// </summary>
    public IReadOnlyList<PausedKey> Cancel()
    {
        var keys = new List<PausedKey>();
        EndGesture(keys);
        return keys;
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
