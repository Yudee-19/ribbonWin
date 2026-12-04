using System.Runtime.InteropServices;
using RibbonWin.Core;
using static RibbonWin.Win32.Native;

namespace RibbonWin.Win32;

/// <summary>Moves, restores and activates windows. All rects given here are VISIBLE bounds.</summary>
internal sealed class WindowMover
{
    private const uint Flags = SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER;

    public void Apply(IReadOnlyList<WindowPlacement> placements)
    {
        if (placements.Count == 0) return;
        var outer = placements.Select(p => (p.Hwnd, Rect: ToOuter(p.Hwnd, p.Rect))).ToList();

        var batch = BeginDeferWindowPos(outer.Count);
        foreach (var (hwnd, r) in outer)
        {
            if (batch == 0) break;
            batch = DeferWindowPos(batch, hwnd, 0, r.X, r.Y, r.Width, r.Height, Flags);
        }
        if (batch != 0 && EndDeferWindowPos(batch)) return;

        Log.Info($"DeferWindowPos batch failed (error {Marshal.GetLastWin32Error()}); falling back to SetWindowPos.");
        foreach (var (hwnd, r) in outer)
            SetWindowPos(hwnd, 0, r.X, r.Y, r.Width, r.Height, Flags);
    }

    public void Restore(nint hwnd, Rect original, bool maximize)
    {
        if (IsZoomed(hwnd)) ShowWindow(hwnd, SW_RESTORE);
        var r = ToOuter(hwnd, original);
        SetWindowPos(hwnd, 0, r.X, r.Y, r.Width, r.Height, Flags);
        if (maximize) ShowWindow(hwnd, SW_MAXIMIZE);
    }

    public void Unmaximize(nint hwnd)
    {
        if (IsZoomed(hwnd)) ShowWindow(hwnd, SW_RESTORE);
    }

    public bool Activate(nint hwnd)
    {
        if (SetForegroundWindow(hwnd)) return true;
        // Windows only lets the process that received the last input take the foreground;
        // a synthetic Alt press satisfies that rule. Holding Alt across the call (rather than a full
        // tap first) avoids entering menu-bar mode; if the user already holds Alt, inject nothing.
        bool altHeld = (GetAsyncKeyState(VK_MENU) & 0x8000) != 0;
        if (!altHeld) keybd_event(VK_MENU, 0, 0, 0);
        try
        {
            return SetForegroundWindow(hwnd);
        }
        finally
        {
            if (!altHeld) keybd_event(VK_MENU, 0, KEYEVENTF_KEYUP, 0);
        }
    }

    /// <summary>Adds the invisible-border margins (GetWindowRect minus extended frame bounds) to a visible rect.</summary>
    private static Rect ToOuter(nint hwnd, Rect visible)
    {
        if (!GetWindowRect(hwnd, out var w)
            || DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT f, Marshal.SizeOf<RECT>()) != 0)
            return visible;

        int left = visible.X + (w.Left - f.Left);
        int top = visible.Y + (w.Top - f.Top);
        int right = visible.Right + (w.Right - f.Right);
        int bottom = visible.Bottom + (w.Bottom - f.Bottom);
        return new Rect(left, top, right - left, bottom - top);
    }
}
