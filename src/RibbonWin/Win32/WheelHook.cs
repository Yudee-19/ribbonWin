using System.Runtime.InteropServices;
using RibbonWin.Core;
using static RibbonWin.Win32.Native;

namespace RibbonWin.Win32;

/// <summary>
/// Alt + wheel (two-finger sideways scroll, or the vertical wheel) via WH_MOUSE_LL. Only events
/// <see cref="WheelFilter.ShouldHandle"/> accepts are swallowed; everything else goes to CallNextHookEx.
/// Construct on the UI thread: a low-level hook runs on the installing thread's message loop. <see cref="Scrolled"/>
/// is posted to that thread's SynchronizationContext so the hook itself returns quickly (Windows drops slow hooks).
/// Starts disabled. Ported from spikes/GestureSpike/WheelInput.cs.
/// </summary>
internal sealed unsafe class WheelHook : IDisposable
{
    /// <summary>A gap longer than this between handled events starts a new scroll (and re-sends the Alt mask key).</summary>
    private const long SessionGapMs = 150;

    private readonly LowLevelMouseProc _proc; // kept in a field so the GC never collects it
    private readonly SynchronizationContext? _context;
    private nint _hook;
    private long _lastHandledMs = long.MinValue / 2;

    /// <summary>When false every event passes through untouched.</summary>
    public bool Enabled { get; set; }

    /// <summary>True if the hook was installed.</summary>
    public bool Installed => _hook != 0;

    /// <summary>Strip offset change in px (<see cref="WheelFilter.ToPixels"/>), raised on the installing thread.</summary>
    public event Action<double>? Scrolled;

    public WheelHook()
    {
        _context = SynchronizationContext.Current;
        _proc = Hook;
        _hook = SetWindowsHookEx(WH_MOUSE_LL, _proc, GetModuleHandle(null), 0);
        if (_hook == 0) Log.Error($"Mouse hook failed (error {Marshal.GetLastWin32Error()}); Alt+scroll is off.");
    }

    public void Dispose()
    {
        Enabled = false;
        if (_hook != 0) UnhookWindowsHookEx(_hook);
        _hook = 0;
    }

    private nint Hook(int nCode, nint wParam, nint lParam)
    {
        // An exception escaping a hook callback would fail-fast the process without restoring windows.
        try
        {
            if (nCode >= 0 && (wParam == WM_MOUSEWHEEL || wParam == WM_MOUSEHWHEEL))
            {
                bool horizontal = wParam == WM_MOUSEHWHEEL;
                if (WheelFilter.ShouldHandle(IsAltDown(), Enabled, horizontal))
                {
                    var info = (MSLLHOOKSTRUCT*)lParam;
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
        if (Scrolled is null) return;
        if (_context is null) Scrolled.Invoke(px);
        else _context.Post(static s => { var (self, v) = ((WheelHook, double))s!; self.Scrolled?.Invoke(v); }, (this, px));
    }

    private static bool IsAltDown() => (GetAsyncKeyState(VK_MENU) & 0x8000) != 0;
}
