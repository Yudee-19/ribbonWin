using System.Runtime.InteropServices;
using static GestureSpike.Native;

namespace GestureSpike;

/// <summary>
/// Fallback input: Alt + horizontal wheel (two-finger sideways scroll) or Alt + vertical wheel, via WH_MOUSE_LL.
/// Used events are swallowed. The carousel's render thread releases the gesture after 150 ms without wheel input.
/// The hook callback only updates the carousel's offset (cheap); window moves happen on the render thread.
/// </summary>
internal sealed class WheelInput : IDisposable
{
    public const double PxPer120 = 160; // strip pixels per wheel notch (120 units)
    private const byte VK_MASK = 0xFF;  // unassigned key, injected so releasing Alt doesn't open the app's menu bar

    private readonly Carousel _carousel;
    private readonly LowLevelMouseProc _proc; // keep the delegate alive
    private nint _hook;

    public WheelInput(Carousel carousel)
    {
        _carousel = carousel;
        _proc = Hook;
        _hook = SetWindowsHookEx(WH_MOUSE_LL, _proc, GetModuleHandle(null), 0);
        if (_hook == 0) Console.WriteLine($"  WARNING: mouse hook failed (error {Marshal.GetLastWin32Error()}); Alt+wheel is off.");
    }

    private nint Hook(int nCode, nint wParam, nint lParam)
    {
        // An exception escaping a hook callback would fail-fast the process without restoring windows.
        try
        {
            if (nCode >= 0 && (wParam == WM_MOUSEWHEEL || wParam == WM_MOUSEHWHEEL) && IsAltDown())
            {
                var info = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
                short delta = (short)(info.mouseData >> 16);
                // Horizontal: positive = scroll right (show later columns). Vertical: positive = up = earlier columns.
                double px = delta / 120.0 * PxPer120 * (wParam == WM_MOUSEHWHEEL ? 1 : -1);
                if (!_carousel.IsDragging(GestureSource.Wheel))
                {
                    _carousel.BeginGesture(GestureSource.Wheel);
                    keybd_event(VK_MASK, 0, 0, 0);
                    keybd_event(VK_MASK, 0, KEYEVENTF_KEYUP, 0);
                }
                _carousel.MoveBy(px);
                return 1; // swallow
            }
        }
        catch (Exception e) { Console.WriteLine($"  wheel hook error: {e.Message}"); }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_hook != 0) UnhookWindowsHookEx(_hook);
        _hook = 0;
    }
}
