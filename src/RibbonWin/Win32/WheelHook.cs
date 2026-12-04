using System.Runtime.InteropServices;
using RibbonWin.Core;
using static RibbonWin.Win32.Native;

namespace RibbonWin.Win32;

/// <summary>
/// Alt + wheel (two-finger sideways scroll, or the vertical wheel) via WH_MOUSE_LL. Only events
/// <see cref="WheelFilter.ShouldHandle(bool, bool, bool, int, int, IReadOnlyList{Rect})"/> accepts are swallowed:
/// Alt held, and the pointer on a monitor whose strip can slide (<see cref="SetSlidableAreas"/>); everything else goes
/// to CallNextHookEx. The hook lives on its own thread with a bare GetMessage loop, so a busy UI thread never delays
/// the system's mouse input (and Windows never drops the hook as too slow); the decision reads only thread-safe
/// snapshots. <see cref="Scrolled"/> is posted to the UI SynchronizationContext. Installed in the constructor,
/// uninstalled (thread stopped and joined) in <see cref="Dispose"/>; while gestures are off or paused the owner
/// disposes it, so no hook sits in the mouse path at all. Starts disabled.
/// Ported from spikes/GestureSpike/WheelInput.cs.
/// </summary>
internal sealed unsafe class WheelHook : IDisposable
{
    /// <summary>A gap longer than this between handled events starts a new scroll (and re-sends the Alt mask key).</summary>
    private const long SessionGapMs = 150;
    private const int StartTimeoutMs = 2000;
    private const int StopTimeoutMs = 2000;

    private readonly LowLevelMouseProc _proc; // kept in a field so the GC never collects it
    private readonly SynchronizationContext _context;
    private readonly Thread _thread;
    private uint _threadId;
    private nint _hook;
    private long _lastHandledMs = long.MinValue / 2; // hook thread only
    private volatile bool _enabled;
    private volatile Rect[] _slidable = [];
    private volatile Action<double>? _scrolled;
    private bool _disposed;

    /// <summary>When false every event passes through untouched.</summary>
    public bool Enabled { get => _enabled; set => _enabled = value; }

    /// <summary>True if the hook was installed.</summary>
    public bool Installed => _hook != 0;

    /// <summary>Strip offset change in px (<see cref="WheelFilter.ToPixels"/>), raised on the UI context.</summary>
    public event Action<double>? Scrolled
    {
        add => _scrolled += value;
        remove => _scrolled -= value;
    }

    /// <param name="context">The UI thread's SynchronizationContext, where <see cref="Scrolled"/> is raised.</param>
    public WheelHook(SynchronizationContext context)
    {
        _context = context;
        _proc = Hook;
        using var ready = new ManualResetEventSlim();
        _thread = new Thread(() => Run(ready)) { IsBackground = true, Name = "RibbonWin wheel hook" };
        _thread.Start();
        if (!ready.Wait(StartTimeoutMs)) Log.Error("The mouse hook thread did not start in time.");
    }

    /// <summary>
    /// Screen rects (monitor bounds) where Alt+wheel slides a strip. Called on the UI thread after layouts, desktop
    /// switches and display changes; read by the hook thread.
    /// </summary>
    public void SetSlidableAreas(IReadOnlyList<Rect> areas) => _slidable = [.. areas];

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _enabled = false;
        _scrolled = null; // events already posted are dropped
        if (_threadId != 0 && _thread.IsAlive && !PostThreadMessage(_threadId, WM_QUIT, 0, 0))
            Log.Error($"Stopping the mouse hook thread failed (error {Marshal.GetLastWin32Error()}).");
        if (!_thread.Join(StopTimeoutMs)) Log.Error("The mouse hook thread did not stop in time.");
    }

    private void Run(ManualResetEventSlim ready)
    {
        try
        {
            PeekMessage(out _, 0, 0, 0, PM_NOREMOVE); // creates this thread's message queue before anyone posts to it
            _threadId = GetCurrentThreadId();
            _hook = SetWindowsHookEx(WH_MOUSE_LL, _proc, GetModuleHandle(null), 0);
            if (_hook == 0) Log.Error($"Mouse hook failed (error {Marshal.GetLastWin32Error()}); Alt+scroll is off.");
        }
        catch (Exception e)
        {
            Log.Error("Starting the mouse hook failed; Alt+scroll is off.", e);
        }
        finally
        {
            ready.Set();
        }
        if (_hook == 0) return;

        try
        {
            // The hook is called from inside GetMessage; nothing else arrives here but WM_QUIT.
            while (GetMessage(out _, 0, 0, 0) > 0) { }
        }
        catch (Exception e)
        {
            Log.Error("The mouse hook thread failed.", e);
        }
        finally
        {
            UnhookWindowsHookEx(_hook);
            _hook = 0;
        }
    }

    private nint Hook(int nCode, nint wParam, nint lParam)
    {
        // An exception escaping a hook callback would fail-fast the process without restoring windows.
        try
        {
            if (nCode >= 0 && (wParam == WM_MOUSEWHEEL || wParam == WM_MOUSEHWHEEL))
            {
                bool horizontal = wParam == WM_MOUSEHWHEEL;
                var info = (MSLLHOOKSTRUCT*)lParam;
                if (WheelFilter.ShouldHandle(IsAltDown(), _enabled, horizontal, info->pt.X, info->pt.Y, _slidable))
                {
                    short delta = (short)(info->mouseData >> 16);
                    long now = Environment.TickCount64;
                    if (now - _lastHandledMs > SessionGapMs)
                    {
                        // Alt alone being released opens the foreground app's menu bar; an unassigned key in
                        // between stops that.
                        keybd_event(VK_UNASSIGNED, 0, 0, 0);
                        keybd_event(VK_UNASSIGNED, 0, KEYEVENTF_KEYUP, 0);
                    }
                    _lastHandledMs = now;
                    Raise(WheelFilter.ToPixels(delta, horizontal));
                    return 1; // swallow: the event was ours
                }
            }
        }
        catch (Exception e)
        {
            Log.Error("Wheel hook error.", e);
        }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    private void Raise(double px)
    {
        if (_scrolled is null) return;
        _context.Post(static s => { var (self, v) = ((WheelHook, double))s!; self._scrolled?.Invoke(v); }, (this, px));
    }

    private static bool IsAltDown() => (GetAsyncKeyState(VK_MENU) & 0x8000) != 0;
}
