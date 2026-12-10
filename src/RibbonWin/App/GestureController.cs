using System.Diagnostics;
using RibbonWin.Core;
using RibbonWin.Win32;
using WinFormsTimer = System.Windows.Forms.Timer;

namespace RibbonWin.App;

/// <summary>
/// Three-finger touchpad gestures and Alt+scroll. Left/right slides the strip under the cursor live and settles on a
/// column when released; up opens Task View (or restores the windows right after a down); down shows the desktop.
/// Everything here runs on the UI thread: touchpad frames arrive as window messages, wheel events are posted to the UI
/// context by the hook's own thread, and the frame timer is a WinForms timer. With <c>gestures: false</c>, raw input is
/// unregistered and the mouse hook is uninstalled. While paused, the mouse hook is uninstalled and three-finger swipes
/// do what <c>pausedSwipes</c> says (<see cref="PausedSwipeMapper"/>: Windows' own swipes); with <c>nothing</c> raw
/// input is unregistered too. While Windows' own three-finger swipes are on, touch slides and up/down are skipped (both
/// would act), paused or not; Alt+scroll still works.
/// </summary>
internal sealed class GestureController : IDisposable
{
    /// <summary>
    /// WinForms timers round up to the system tick (about 15.6 ms by default), so 10 ms gives one tick per ~16 ms
    /// frame (every 10 ms if another app has raised the timer resolution). Each tick applies only the latest offset:
    /// one SlideTo per tick however many moves arrived.
    /// </summary>
    private const int TickMs = 10;
    private const double SettleMs = 180;
    private const double WheelReleaseMs = 150;
    /// <summary>After our Win+D, the foreground changes it causes (the desktop, a stray window) aren't "the user activated a window".</summary>
    private const long ShowDesktopQuietMs = 500;
    /// <summary>
    /// A touch slide with no touchpad frame at all for this long lost its lift (e.g. the secure desktop took input, or
    /// a pad that stops reporting while fingers rest): settle it, and ignore the touchpad until every finger lifts.
    /// </summary>
    private const double TouchSilenceMs = 1000;
    /// <summary>
    /// The paused app switcher's watchdog: with no touchpad frame for this long, its lift was lost, and Alt is released.
    /// Longer than <see cref="TouchSilenceMs"/>: on a pad that stops reporting while fingers rest, a user reading the
    /// switcher would otherwise have it switch under them.
    /// </summary>
    private const double SwitcherSilenceMs = 3000;
    /// <summary>How long a read of Windows' own swipe setting is trusted (it's read when a swipe starts).</summary>
    private const long SwipeSettingCacheMs = 2000;
    /// <summary>The activation our own settle causes may arrive after the next slide began; it isn't the user's.</summary>
    private const long OwnActivationMs = 500;

    private enum Mode { Idle, Dragging, Settling }

    private readonly TilingController _tiler;
    private readonly SynchronizationContext _context;
    private readonly TouchpadReader _reader = new();
    private readonly WinFormsTimer _timer = new() { Interval = TickMs };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private VerticalSwipe _vertical = new();
    private GestureRecognizer _recognizer = new(verticalMoves: true);
    private PausedSwipeMapper _paused;
    private WheelHook? _wheel;
    private Settings _settings;
    private bool _started, _disposed;
    /// <summary>Gestures act on the strip (on, not paused): touch slides, up/down and Alt+scroll.</summary>
    private bool _tilingOn;
    /// <summary>Paused, with paused swipes on: touch frames go to <see cref="_paused"/>.</summary>
    private bool _pausedOn;
    /// <summary>Contacts in the last touchpad frame (0 while raw input is off): fingers resting across a mode switch.</summary>
    private int _lastContacts;

    private Mode _mode = Mode.Idle;
    private SlideSession? _session;
    private bool _fromWheel;
    private double _offset, _applied, _lastWheelMs, _lastFrameMs;
    private double _settleFrom, _settleTo, _settleStartMs;
    private int _settleFocus = -1;
    private long _ignoreActivationUntil;
    /// <summary>The user (or an app) activated a window during this slide: the settle leaves focus there.</summary>
    private bool _userActivated;
    private nint _ownActivation;
    private long _ownActivationAt = long.MinValue / 2;
    private bool _windowsSwipesOn, _conflictRaised;
    private long _swipeSettingReadAt = long.MinValue / 2;

    /// <summary>
    /// Raised once per run, on the first swipe skipped because Windows' own three-finger swipes are on (the tray shows
    /// its reminder then, unless it did at startup).
    /// </summary>
    public event Action? WindowsSwipesConflict;

    /// <summary>
    /// True when paused swipes must send nothing right now (the welcome tour is in front: an Alt+Tab or Win+D there
    /// would take the user away from it). Asked when a paused gesture starts.
    /// </summary>
    public Func<bool>? SuppressPausedSwipes { get; set; }

    /// <param name="context">The UI thread's WinForms SynchronizationContext (the mouse hook posts to it).</param>
    public GestureController(TilingController tiler, Settings settings, SynchronizationContext context)
    {
        _tiler = tiler;
        _settings = settings;
        _context = context;
        _paused = new PausedSwipeMapper(_vertical, () => Now) { Mode = settings.PausedSwipes };
        _reader.Frame += OnFrame;
        _timer.Tick += (_, _) => OnTick();
        _tiler.PausedChanged += Refresh;
        _tiler.WindowActivated += OnWindowActivated;
        _tiler.SlidableAreasChanged += OnSlidableAreasChanged;
    }

    /// <summary>Turns gestures on (if enabled and not paused). Call once the message loop runs, so the mouse hook is pumped.</summary>
    public void Start()
    {
        _started = true;
        Refresh();
    }

    public void ApplySettings(Settings settings)
    {
        _settings = settings;
        // Alt is never left held across a settings change (the rest of that gesture does nothing).
        CancelPaused();
        _paused.Mode = settings.PausedSwipes;
        // Re-evaluate the wheel hook (altWheel may have changed) even when the active state didn't.
        if (_tilingOn && (_wheel is null) == settings.AltWheel)
        {
            if (_wheel is null) InstallWheel();
            else
            {
                if (_mode != Mode.Idle && _fromWheel) Abort();
                _wheel.Dispose();
                _wheel = null;
            }
        }
        Refresh();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _tiler.PausedChanged -= Refresh;
        _tiler.WindowActivated -= OnWindowActivated;
        _tiler.SlidableAreasChanged -= OnSlidableAreasChanged;
        Refresh(); // turns everything off
        KeySender.ReleaseHeldKeys();
        _reader.Dispose();
        _timer.Dispose();
    }

    private void InstallWheel()
    {
        _wheel = new WheelHook(_context);
        _wheel.SetSlidableAreas(_tiler.SlidableAreas);
        _wheel.Scrolled += OnScrolled;
        _wheel.Enabled = true;
    }

    /// <summary>
    /// Registers / unregisters raw input and installs / uninstalls the mouse hook to match Pause, <c>gestures</c> and
    /// <c>pausedSwipes</c>. Any change of mode ends the gesture in progress (a slide is dropped, Alt is released).
    /// </summary>
    private void Refresh()
    {
        bool enabled = _started && !_disposed && _settings.Gestures;
        bool tiling = enabled && !_tiler.Paused;
        bool paused = enabled && _tiler.Paused && _settings.PausedSwipes != PausedSwipes.Nothing;
        if (tiling == _tilingOn && paused == _pausedOn) return;

        Abort();
        CancelPaused();
        _tilingOn = tiling;
        _pausedOn = paused;
        if (!tiling && !paused) _lastContacts = 0; // raw input goes off: no frame will say the fingers lifted
        // No half-finished gesture from the other mode; fingers still resting count only once they all lift.
        _recognizer = GestureRecognizer.ForModeSwitch(fingersDown: _lastContacts > 0);
        _vertical = new VerticalSwipe(); // a down before a pause says nothing about the desktop now
        _paused = new PausedSwipeMapper(_vertical, () => Now) { Mode = _settings.PausedSwipes };

        if (!tiling && _wheel is not null)
        {
            _wheel.Dispose();
            _wheel = null;
        }
        if (!tiling && !paused)
        {
            _reader.Stop();
            Log.Info("Gestures off.");
            return;
        }
        bool touchpad = _reader.Start();
        if (paused)
        {
            var name = System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(_settings.PausedSwipes.ToString());
            Log.Info(touchpad ? $"Paused: three-finger swipes do \"{name}\" (pausedSwipes)." : "Paused (no Precision Touchpad).");
            return;
        }
        if (_settings.AltWheel && _wheel is null) InstallWheel();
        Log.Info(touchpad ? "Gestures on." : _settings.AltWheel ? "Gestures on (no Precision Touchpad: Alt+scroll only)." : "Gestures on (no Precision Touchpad).");
    }

    // ---- Input ----

    private void OnFrame(TouchFrame frame)
    {
        _lastContacts = frame.Contacts;
        if (!_tilingOn && !_pausedOn) return;
        _lastFrameMs = Now;
        var events = _recognizer.Feed(frame);
        if (_pausedOn)
        {
            OnPausedEvents(events, frame.Contacts);
            return;
        }
        foreach (var e in events)
        {
            switch (e)
            {
                case SlideStarted:
                    if (!SkipForWindowsSwipes()) StartSlide(fromWheel: false);
                    break;
                case SlideMoved m when _mode == Mode.Dragging && !_fromWheel && _session is { } s:
                    // Fingers left (negative) move the content left, so the offset grows.
                    MoveBy(-m.DeltaX * s.WorkWidth * _settings.GestureSensitivity);
                    break;
                case SlideEnded end when _mode == Mode.Dragging && !_fromWheel && _session is { } s:
                    Release(-end.VelocityX * s.WorkWidth * _settings.GestureSensitivity);
                    break;
                case SwipedUp or SwipedDown when SkipForWindowsSwipes():
                    break;
                case SwipedUp:
                    DoVertical(_vertical.OnUp());
                    break;
                case SwipedDown:
                    DoVertical(_vertical.OnDown());
                    break;
            }
        }
    }

    /// <summary>Task View / show desktop, for an up or down swipe (tiling or paused: the same keys and bookkeeping).</summary>
    private void DoVertical(VerticalAction action)
    {
        switch (action)
        {
            case VerticalAction.TaskView:
                // Task View's own window taking focus must not count as the user activating something.
                _ignoreActivationUntil = Environment.TickCount64 + ShowDesktopQuietMs;
                KeySender.WinTab();
                break;
            case VerticalAction.CloseTaskView:
                // Back to the open windows; focus returning to the previous window counts as usual.
                _ignoreActivationUntil = 0;
                KeySender.Escape();
                break;
            case VerticalAction.ShowDesktop:
                _ignoreActivationUntil = Environment.TickCount64 + ShowDesktopQuietMs;
                KeySender.WinD();
                break;
            case VerticalAction.RestoreWindows:
                // The windows come back; the restored window's activation counts as usual.
                _ignoreActivationUntil = 0;
                KeySender.WinD();
                break;
        }
    }

    // ---- Paused swipes ----

    /// <summary>Windows' own swipes, as <c>pausedSwipes</c> says (Windows' swipes being on skips them, as with tiling on).</summary>
    private void OnPausedEvents(IReadOnlyList<GestureEvent> events, int contacts)
    {
        foreach (var e in events)
        {
            // A start that is skipped clears the mapper (no volume steps carried over): the rest of that gesture does
            // nothing.
            if (e is SlideStarted or VerticalStarted or SwipedUp or SwipedDown
                && (SuppressPausedSwipes?.Invoke() == true || SkipForWindowsSwipes()))
            {
                CancelPaused();
                continue;
            }
            foreach (var key in _paused.On(e)) Send(key);
        }
        // Fingers lifting (or a fourth finger) end a vertical gesture too; the recognizer has no event for that.
        if (contacts != 3) CancelPaused();
        // The watchdog: a switcher whose lift never arrives must still let go of Alt.
        if (_paused.AltHeld) _timer.Start();
    }

    private void Send(PausedKey key)
    {
        switch (key)
        {
            case PausedKey.AltDown: KeySender.HoldAlt(); break;
            case PausedKey.Tab: KeySender.SwitcherTab(back: false); break;
            case PausedKey.ShiftTab: KeySender.SwitcherTab(back: true); break;
            case PausedKey.SwitcherUp: KeySender.SwitcherArrow(Native.VK_UP); break;
            case PausedKey.SwitcherDown: KeySender.SwitcherArrow(Native.VK_DOWN); break;
            case PausedKey.AltUp: KeySender.ReleaseHeldKeys(); break;
            case PausedKey.CtrlWinLeft: KeySender.SwitchDesktop(previous: true); break;
            case PausedKey.CtrlWinRight: KeySender.SwitchDesktop(previous: false); break;
            case PausedKey.MediaPrev: KeySender.Track(previous: true); break;
            case PausedKey.MediaNext: KeySender.Track(previous: false); break;
            case PausedKey.VolumeUp: KeySender.Volume(up: true); break;
            case PausedKey.VolumeDown: KeySender.Volume(up: false); break;
            case PausedKey.TaskView: DoVertical(VerticalAction.TaskView); break;
            case PausedKey.CloseTaskView: DoVertical(VerticalAction.CloseTaskView); break;
            case PausedKey.ShowDesktop: DoVertical(VerticalAction.ShowDesktop); break;
            case PausedKey.RestoreWindows: DoVertical(VerticalAction.RestoreWindows); break;
        }
    }

    /// <summary>Ends a paused gesture without its lift: Alt is released, and the rest of that gesture does nothing.</summary>
    private void CancelPaused()
    {
        foreach (var key in _paused.Cancel()) Send(key);
        KeySender.ReleaseHeldKeys(); // whatever the mapper thinks: the key sender's own record decides
    }

    private void OnScrolled(double px)
    {
        if (!_tilingOn) return;
        if ((_mode != Mode.Dragging || !_fromWheel) && !StartSlide(fromWheel: true)) return;
        _lastWheelMs = Now;
        MoveBy(px);
    }

    private void OnWindowActivated(nint hwnd)
    {
        if (_mode != Mode.Idle && !IsOwnActivation(hwnd)) _userActivated = true;
        if (Environment.TickCount64 < _ignoreActivationUntil) return;
        _vertical.OnWindowActivated();
    }

    /// <summary>RibbonWin's own windows, and the window our last settle activated (its event can arrive late).</summary>
    private bool IsOwnActivation(nint hwnd)
    {
        if (hwnd == _ownActivation && Environment.TickCount64 - _ownActivationAt < OwnActivationMs) return true;
        Native.GetWindowThreadProcessId(hwnd, out uint pid);
        return pid == (uint)Environment.ProcessId;
    }

    private void OnSlidableAreasChanged(IReadOnlyList<Rect> areas) => _wheel?.SetSlidableAreas(areas);

    /// <summary>
    /// True (and the swipe is dropped) while Windows' own three-finger swipes are on: Windows acts on the same swipe,
    /// and our Win+Tab / Win+D or slide would undo or double it. Read from the registry at most every 2 s.
    /// </summary>
    private bool SkipForWindowsSwipes()
    {
        long now = Environment.TickCount64;
        if (now - _swipeSettingReadAt >= SwipeSettingCacheMs)
        {
            _windowsSwipesOn = KeySender.WindowsThreeFingerSwipesEnabled();
            _swipeSettingReadAt = now;
        }
        if (!_windowsSwipesOn) return false;
        // The reminder is about RibbonWin's own swipes: a paused RibbonWin skipping its paused swipes says nothing.
        if (!_conflictRaised && _tilingOn)
        {
            _conflictRaised = true;
            Log.Info("Windows' own three-finger swipes are on; skipping RibbonWin's touch swipes and slides.");
            WindowsSwipesConflict?.Invoke();
        }
        return true;
    }

    // ---- Slide ----

    /// <summary>
    /// Starts dragging. During a settle (or a slide from the other source) of the strip under the cursor it carries on
    /// from the current offset; a slide of another strip (pointer moved to another monitor, desktop switched) is
    /// finished at its target first. Otherwise it asks the tiler for the strip under the cursor.
    /// </summary>
    private bool StartSlide(bool fromWheel)
    {
        if (_session is { } old && _mode != Mode.Idle && _tiler.IsElsewhere(old)) FinishNow();
        if (_mode != Mode.Dragging) _userActivated = false; // a new drag: an earlier click is no longer the latest word
        if (_session is null || _mode == Mode.Idle)
        {
            if (!_tiler.BeginSlide(out var session)) return false;
            _session = session;
            _offset = _applied = session.StartOffset;
        }
        _mode = Mode.Dragging;
        _fromWheel = fromWheel;
        _lastWheelMs = Now;
        _timer.Start();
        return true;
    }

    private void MoveBy(double px)
    {
        if (_mode != Mode.Dragging || _session is null) return;
        _offset = Carousel.Clamp(_offset + px, _session.MaxScroll);
    }

    /// <param name="velocityPxPerSec">Strip px/s, positive growing the offset; 0 settles on the nearest column.</param>
    private void Release(double velocityPxPerSec)
    {
        if (_session is null) return;
        var (target, focus) = _tiler.SettleTarget(_session, _offset, velocityPxPerSec);
        _settleFrom = _offset;
        _settleTo = target;
        _settleFocus = focus;
        _settleStartMs = Now;
        _mode = Mode.Settling;
    }

    private void OnTick()
    {
        if (_paused.AltHeld)
        {
            if (Now - _lastFrameMs <= SwitcherSilenceMs)
            {
                // Row steps the arrow delay held back while the fingers rest.
                foreach (var key in _paused.Tick()) Send(key);
                return;
            }
            Log.Info("Touchpad went silent with the app switcher open; releasing Alt, and ignoring the touchpad until all fingers lift.");
            _recognizer.BlockUntilLift();
            CancelPaused();
        }
        if (_session is not { } s || _mode == Mode.Idle)
        {
            _timer.Stop();
            return;
        }
        double now = Now;
        if (_mode == Mode.Dragging && _fromWheel && now - _lastWheelMs > WheelReleaseMs) Release(0);
        if (_mode == Mode.Dragging && !_fromWheel && now - _lastFrameMs > TouchSilenceMs)
        {
            Log.Info("Touchpad went silent mid-slide; settling, and ignoring the touchpad until all fingers lift.");
            // Its slide never ended. Fingers may still rest on the pad: frames resuming must not start a new gesture
            // (a drift up or down would fire a swipe), so nothing counts until every finger lifts.
            _recognizer.BlockUntilLift();
            Release(0);
        }

        bool done = false;
        if (_mode == Mode.Settling)
        {
            double t = (now - _settleStartMs) / SettleMs;
            _offset = _settleFrom + (_settleTo - _settleFrom) * Carousel.Ease(t);
            if (t >= 1)
            {
                _offset = _settleTo;
                done = true;
            }
        }

        if (Math.Abs(_offset - _applied) >= 0.5)
        {
            _tiler.SlideTo(s, _offset);
            _applied = _offset;
        }

        if (done)
        {
            Reset();
            End(s);
        }
    }

    /// <summary>Ends the slide in progress at its settle target right away (no animation).</summary>
    private void FinishNow()
    {
        if (_session is not { } s) return;
        if (_mode == Mode.Dragging) Release(0);
        Reset();
        End(s);
    }

    private void End(SlideSession s)
    {
        if (_userActivated) Log.Info("A window was activated mid-slide; the settle leaves focus there.");
        nint activated = _tiler.EndSlide(s, _settleTo, _settleFocus, focus: !_userActivated);
        _userActivated = false;
        if (activated == 0) return;
        _ownActivation = activated;
        _ownActivationAt = Environment.TickCount64;
    }

    /// <summary>Drops a slide in progress without settling (gestures turned off or paused).</summary>
    private void Abort()
    {
        if (_session is { } s) _tiler.CancelSlide(s);
        Reset();
    }

    private void Reset()
    {
        _timer.Stop();
        _session = null;
        _mode = Mode.Idle;
    }

    private double Now => _clock.Elapsed.TotalMilliseconds;
}
