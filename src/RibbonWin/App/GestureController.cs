using System.Diagnostics;
using RibbonWin.Core;
using RibbonWin.Win32;
using WinFormsTimer = System.Windows.Forms.Timer;

namespace RibbonWin.App;

/// <summary>
/// Three-finger touchpad gestures and Alt+scroll. Left/right slides the strip under the cursor live and settles on a
/// column when released; up opens Task View (or restores the windows right after a down); down shows the desktop.
/// Everything runs on the UI thread: touchpad frames arrive as window messages, wheel events are posted to the UI
/// context, and the frame timer is a WinForms timer. While paused or with <c>gestures: false</c>, raw input is
/// unregistered and the mouse hook is uninstalled.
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
    /// A touch slide with no touchpad frame at all for this long lost its lift (e.g. the secure desktop took input):
    /// settle it. Precision Touchpads keep reporting while fingers rest, so this is silence, not stillness.
    /// </summary>
    private const double TouchSilenceMs = 1000;

    private enum Mode { Idle, Dragging, Settling }

    private readonly TilingController _tiler;
    private readonly SynchronizationContext _context;
    private readonly TouchpadReader _reader = new();
    private readonly WinFormsTimer _timer = new() { Interval = TickMs };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private VerticalSwipe _vertical = new();
    private GestureRecognizer _recognizer = new();
    private WheelHook? _wheel;
    private Settings _settings;
    private bool _started, _active, _disposed;

    private Mode _mode = Mode.Idle;
    private SlideSession? _session;
    private bool _fromWheel;
    private double _offset, _applied, _lastWheelMs, _lastFrameMs;
    private double _settleFrom, _settleTo, _settleStartMs;
    private int _settleFocus = -1;
    private long _ignoreActivationUntil;

    /// <param name="context">The UI thread's WinForms SynchronizationContext (the mouse hook posts to it).</param>
    public GestureController(TilingController tiler, Settings settings, SynchronizationContext context)
    {
        _tiler = tiler;
        _settings = settings;
        _context = context;
        _reader.Frame += OnFrame;
        _timer.Tick += (_, _) => OnTick();
        _tiler.PausedChanged += Refresh;
        _tiler.WindowActivated += OnWindowActivated;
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
        Refresh();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _tiler.PausedChanged -= Refresh;
        _tiler.WindowActivated -= OnWindowActivated;
        Refresh(); // turns everything off
        _reader.Dispose();
        _timer.Dispose();
    }

    /// <summary>Registers / unregisters raw input and installs / uninstalls the mouse hook to match Pause and <c>gestures</c>.</summary>
    private void Refresh()
    {
        bool active = _started && !_disposed && _settings.Gestures && !_tiler.Paused;
        if (active == _active) return;
        _active = active;
        if (active)
        {
            _recognizer = new GestureRecognizer(); // no half-finished gesture from before a pause
            _vertical = new VerticalSwipe(); // a down before the pause says nothing about the desktop now
            bool touchpad = _reader.Start();
            _wheel = new WheelHook(_context) { Enabled = true };
            _wheel.Scrolled += OnScrolled;
            Log.Info(touchpad ? "Gestures on." : "Gestures on (no Precision Touchpad: Alt+scroll only).");
        }
        else
        {
            Abort();
            _reader.Stop();
            _wheel?.Dispose();
            _wheel = null;
            Log.Info("Gestures off.");
        }
    }

    // ---- Input ----

    private void OnFrame(TouchFrame frame)
    {
        if (!_active) return;
        _lastFrameMs = Now;
        foreach (var e in _recognizer.Feed(frame))
        {
            switch (e)
            {
                case SlideStarted:
                    StartSlide(fromWheel: false);
                    break;
                case SlideMoved m when _mode == Mode.Dragging && !_fromWheel && _session is { } s:
                    // Fingers left (negative) move the content left, so the offset grows.
                    MoveBy(-m.DeltaX * s.WorkWidth * _settings.GestureSensitivity);
                    break;
                case SlideEnded end when _mode == Mode.Dragging && !_fromWheel && _session is { } s:
                    Release(-end.VelocityX * s.WorkWidth * _settings.GestureSensitivity);
                    break;
                case SwipedUp:
                    if (_vertical.OnUp() == VerticalAction.RestoreWindows) KeySender.WinD();
                    else KeySender.WinTab();
                    break;
                case SwipedDown:
                    // Either way it's Win+D; only showing the desktop starts the quiet period (a second down that
                    // brings the windows back clears it, so the restored window's activation counts as usual).
                    _ignoreActivationUntil = _vertical.OnDown() == VerticalAction.ShowDesktop
                        ? Environment.TickCount64 + ShowDesktopQuietMs
                        : 0;
                    KeySender.WinD();
                    break;
            }
        }
    }

    private void OnScrolled(double px)
    {
        if (!_active) return;
        if ((_mode != Mode.Dragging || !_fromWheel) && !StartSlide(fromWheel: true)) return;
        _lastWheelMs = Now;
        MoveBy(px);
    }

    private void OnWindowActivated()
    {
        if (Environment.TickCount64 < _ignoreActivationUntil) return;
        _vertical.OnWindowActivated();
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
        if (_session is not { } s || _mode == Mode.Idle)
        {
            _timer.Stop();
            return;
        }
        double now = Now;
        if (_mode == Mode.Dragging && _fromWheel && now - _lastWheelMs > WheelReleaseMs) Release(0);
        if (_mode == Mode.Dragging && !_fromWheel && now - _lastFrameMs > TouchSilenceMs)
        {
            Log.Info("Touchpad went silent mid-slide; settling.");
            _recognizer = new GestureRecognizer(); // its slide never ended: the next touch starts fresh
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
            _tiler.EndSlide(s, _settleTo, _settleFocus);
        }
    }

    /// <summary>Ends the slide in progress at its settle target right away (no animation).</summary>
    private void FinishNow()
    {
        if (_session is not { } s) return;
        if (_mode == Mode.Dragging) Release(0);
        Reset();
        _tiler.EndSlide(s, _settleTo, _settleFocus);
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
