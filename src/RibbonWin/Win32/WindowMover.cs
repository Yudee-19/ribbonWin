using System.Runtime.InteropServices;
using RibbonWin.Core;
using static RibbonWin.Win32.Native;

namespace RibbonWin.Win32;

/// <summary>Moves, restores and activates windows. All rects given here are VISIBLE bounds.</summary>
internal sealed class WindowMover
{
    private const uint Flags = SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER;
    /// <summary>Largest believable invisible-border width; real ones are about 7 px (more at high DPI).</summary>
    private const int MaxFrameMargin = 16;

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

    /// <summary>
    /// Restores a minimized window's normal (and maximized) state without un-minimizing it, so it reappears at
    /// <paramref name="original"/> when the user restores it. rcNormalPosition is an OUTER rect in workspace
    /// coordinates. Approximation: the invisible-border margins are measured on the minimized window; GetWindowRect
    /// there can report the -32000 icon rect, so margins over <see cref="MaxFrameMargin"/> are not trusted and the
    /// visible rect is used as is (off by the ~7 px border).
    /// </summary>
    public void RestoreMinimized(nint hwnd, Rect original, bool maximize)
    {
        var placement = new WINDOWPLACEMENT { length = Marshal.SizeOf<WINDOWPLACEMENT>() };
        if (!GetWindowPlacement(hwnd, ref placement))
        {
            Log.Info($"GetWindowPlacement(0x{hwnd:X}) failed (error {Marshal.GetLastWin32Error()}).");
            return;
        }
        var monitor = Monitors.ForRect(original);
        var r = Geometry.ScreenToWorkspace(ToOuter(hwnd, original, MaxFrameMargin), monitor.Bounds, monitor.WorkArea);
        placement.rcNormalPosition = new RECT { Left = r.X, Top = r.Y, Right = r.Right, Bottom = r.Bottom };
        placement.showCmd = SW_SHOWMINNOACTIVE;
        placement.flags = maximize ? placement.flags | WPF_RESTORETOMAXIMIZED : placement.flags & ~WPF_RESTORETOMAXIMIZED;
        if (!SetWindowPlacement(hwnd, ref placement))
            Log.Info($"SetWindowPlacement(0x{hwnd:X}) failed (error {Marshal.GetLastWin32Error()}).");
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
    private static Rect ToOuter(nint hwnd, Rect visible, int maxMargin = int.MaxValue)
    {
        if (!GetWindowRect(hwnd, out var w)
            || DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT f, Marshal.SizeOf<RECT>()) != 0)
            return visible;
        return Geometry.AddFrameMargins(visible, WindowQuery.ToRect(w), WindowQuery.ToRect(f), maxMargin);
    }
}
