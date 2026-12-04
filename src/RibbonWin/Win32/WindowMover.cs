using System.Runtime.InteropServices;
using RibbonWin.Core;
using static RibbonWin.Win32.Native;

namespace RibbonWin.Win32;

/// <summary>
/// Moves, restores and activates windows. All rects given here are VISIBLE bounds. Nothing here activates a
/// window except <see cref="Activate"/> and re-maximizing in <see cref="Restore"/> (Windows has no
/// non-activating maximize); callers put the user's foreground window back afterwards.
/// </summary>
internal sealed class WindowMover
{
    private const uint Flags = SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER;
    /// <summary>Largest believable invisible-border width; real ones are about 7 px (more at high DPI).</summary>
    private const int MaxFrameMargin = 16;

    /// <summary>
    /// Moves the windows that are not already at their rect. Hung windows ("Not responding") are skipped: a
    /// cross-process move waits for the window's thread, which would freeze us. The next layout retries them.
    /// </summary>
    public void Apply(IReadOnlyList<WindowPlacement> placements)
    {
        var pending = Layout.NeedingMove(placements, WindowQuery.VisibleBoundsOf, IsHungAppWindow);
        if (pending.Count == 0) return;
        var outer = pending.Select(p => (p.Hwnd, Rect: ToOuter(p.Hwnd, p.Rect))).ToList();

        var batch = BeginDeferWindowPos(outer.Count);
        foreach (var (hwnd, r) in outer)
        {
            if (batch == 0) break;
            batch = DeferWindowPos(batch, hwnd, 0, r.X, r.Y, r.Width, r.Height, Flags);
        }
        if (batch != 0 && EndDeferWindowPos(batch)) return;

        // Async: a window that hung since the check above can't block us here.
        Log.Info($"DeferWindowPos batch failed (error {Marshal.GetLastWin32Error()}); falling back to SetWindowPos.");
        foreach (var (hwnd, r) in outer)
            SetWindowPos(hwnd, 0, r.X, r.Y, r.Width, r.Height, Flags | SWP_ASYNCWINDOWPOS);
    }

    /// <summary>
    /// Puts a window back at <paramref name="original"/>. If <paramref name="maximize"/>, re-maximizes it with
    /// <paramref name="original"/> as its restore rect, which activates it, so only when
    /// <paramref name="onCurrentDesktop"/>: activating a window on another desktop can switch to that desktop.
    /// There it is left un-maximized at its original rect (known limit).
    /// </summary>
    public void Restore(nint hwnd, Rect original, bool maximize, bool onCurrentDesktop)
    {
        if (IsHungAppWindow(hwnd))
        {
            var o = ToOuter(hwnd, original);
            SetWindowPos(hwnd, 0, o.X, o.Y, o.Width, o.Height, Flags | SWP_ASYNCWINDOWPOS);
            Log.Info($"0x{hwnd:X} is not responding; restore queued without re-maximizing.");
            return;
        }

        Unmaximize(hwnd);
        if (maximize && onCurrentDesktop)
        {
            SetNormalRect(hwnd, original, SW_MAXIMIZE, maximize: false, maxMargin: int.MaxValue);
            return;
        }
        var r = ToOuter(hwnd, original);
        SetWindowPos(hwnd, 0, r.X, r.Y, r.Width, r.Height, Flags);
        if (maximize) Log.Info($"0x{hwnd:X} is on another desktop; restored un-maximized (maximizing would activate it).");
    }

    /// <summary>
    /// Restores a minimized window's normal (and maximized) state without un-minimizing it, so it reappears at
    /// <paramref name="original"/> when the user restores it. Approximation: the invisible-border margins are
    /// measured on the minimized window; GetWindowRect there can report the -32000 icon rect, so margins over
    /// <see cref="MaxFrameMargin"/> are not trusted and the visible rect is used as is (off by the ~7 px border).
    /// </summary>
    public void RestoreMinimized(nint hwnd, Rect original, bool maximize)
    {
        if (IsHungAppWindow(hwnd))
        {
            Log.Info($"0x{hwnd:X} is minimized and not responding; its restore position was left as is.");
            return;
        }
        SetNormalRect(hwnd, original, SW_SHOWMINNOACTIVE, maximize, MaxFrameMargin);
    }

    /// <summary>
    /// A hidden window (an app in the tray, say, minimized or not): only its placement is set, with SW_HIDE, so it is
    /// never shown or activated here and a minimized one stays minimized; the app shows it at the normal rect.
    /// Restore-to-maximized is set when it was maximized, but Windows only honours that for a minimized window: a hidden,
    /// non-minimized one that was maximized comes back un-maximized at its original rect (known limit).
    /// </summary>
    public void RestoreHidden(nint hwnd, Rect original, bool maximize)
    {
        if (IsHungAppWindow(hwnd))
        {
            Log.Info($"0x{hwnd:X} is hidden and not responding; its restore position was left as is.");
            return;
        }
        SetNormalRect(hwnd, original, SW_HIDE, maximize, MaxFrameMargin);
    }

    /// <summary>Un-maximizes to the window's own restore rect without activating it (the next layout moves it).</summary>
    public void Unmaximize(nint hwnd)
    {
        if (!IsZoomed(hwnd) || IsHungAppWindow(hwnd)) return;
        if (!GetPlacement(hwnd, out var placement)) return;
        placement.showCmd = SW_SHOWNOACTIVATE;
        placement.flags &= ~WPF_RESTORETOMAXIMIZED;
        if (!SetWindowPlacement(hwnd, ref placement))
            Log.Info($"SetWindowPlacement(0x{hwnd:X}) failed (error {Marshal.GetLastWin32Error()}).");
    }

    /// <summary>Puts a window at the top of the z-order without activating, moving or sizing it. Hung windows are skipped.</summary>
    public void Raise(nint hwnd)
    {
        if (hwnd == 0 || IsHungAppWindow(hwnd)) return;
        SetWindowPos(hwnd, HWND_TOP, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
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

    /// <summary>
    /// Sets the window's normal rect to <paramref name="visible"/> and shows it with <paramref name="showCmd"/>.
    /// rcNormalPosition is an OUTER rect in workspace coordinates.
    /// </summary>
    private static void SetNormalRect(nint hwnd, Rect visible, int showCmd, bool maximize, int maxMargin)
    {
        if (!GetPlacement(hwnd, out var placement)) return;
        var monitor = Monitors.ForRect(visible);
        var r = Geometry.ScreenToWorkspace(ToOuter(hwnd, visible, maxMargin), monitor.Bounds, monitor.WorkArea);
        placement.rcNormalPosition = new RECT { Left = r.X, Top = r.Y, Right = r.Right, Bottom = r.Bottom };
        placement.showCmd = showCmd;
        placement.flags = maximize ? placement.flags | WPF_RESTORETOMAXIMIZED : placement.flags & ~WPF_RESTORETOMAXIMIZED;
        if (!SetWindowPlacement(hwnd, ref placement))
            Log.Info($"SetWindowPlacement(0x{hwnd:X}) failed (error {Marshal.GetLastWin32Error()}).");
    }

    private static bool GetPlacement(nint hwnd, out WINDOWPLACEMENT placement)
    {
        placement = new WINDOWPLACEMENT { length = Marshal.SizeOf<WINDOWPLACEMENT>() };
        if (GetWindowPlacement(hwnd, ref placement)) return true;
        Log.Info($"GetWindowPlacement(0x{hwnd:X}) failed (error {Marshal.GetLastWin32Error()}).");
        return false;
    }

    /// <summary>Adds the invisible-border margins (GetWindowRect minus extended frame bounds) to a visible rect.</summary>
    private static Rect ToOuter(nint hwnd, Rect visible, int maxMargin = int.MaxValue)
    {
        if (!GetWindowRect(hwnd, out var w)
            || DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT f, Marshal.SizeOf<RECT>()) != 0)
            return visible;
        return Geometry.AddFrameMargins(visible, WindowQuery.ToRect(w), WindowQuery.ToRect(f), maxMargin);
    }
}
