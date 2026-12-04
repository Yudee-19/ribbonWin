using System.Runtime.InteropServices;
using RibbonWin.Core;
using static RibbonWin.Win32.Native;

namespace RibbonWin.Win32;

internal sealed record MonitorInfo(string DevicePath, Rect WorkArea, Rect Bounds, bool IsPrimary);

internal static class Monitors
{
    public static IReadOnlyList<MonitorInfo> All()
    {
        var handles = new List<nint>();
        EnumDisplayMonitors(0, 0, (nint h, nint _, ref RECT _, nint _) => { handles.Add(h); return true; }, 0);
        return handles.Select(Describe).ToList();
    }

    public static MonitorInfo ForWindow(nint hwnd) => Describe(MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST));

    public static MonitorInfo ForRect(Rect r)
    {
        var rect = new RECT { Left = r.X, Top = r.Y, Right = r.Right, Bottom = r.Bottom };
        return Describe(MonitorFromRect(ref rect, MONITOR_DEFAULTTONEAREST));
    }

    public static MonitorInfo UnderCursor()
    {
        GetCursorPos(out var p);
        return Describe(MonitorFromPoint(p, MONITOR_DEFAULTTONEAREST));
    }

    /// <summary>The monitor at (or nearest) a screen point, for a cursor position captured earlier.</summary>
    public static MonitorInfo AtPoint(int x, int y) =>
        Describe(MonitorFromPoint(new POINT { X = x, Y = y }, MONITOR_DEFAULTTONEAREST));

    private static MonitorInfo Describe(nint hMonitor)
    {
        var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>(), szDevice = "" };
        GetMonitorInfo(hMonitor, ref info);
        return new MonitorInfo(
            DevicePath(info.szDevice ?? ""),
            WindowQuery.ToRect(info.rcWork),
            WindowQuery.ToRect(info.rcMonitor),
            (info.dwFlags & MONITORINFOF_PRIMARY) != 0);
    }

    /// <summary>The stable device-interface path of the monitor, falling back to the GDI name (e.g. \\.\DISPLAY1).</summary>
    private static string DevicePath(string szDevice)
    {
        var dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
        if (szDevice.Length > 0 && EnumDisplayDevices(szDevice, 0, ref dd, EDD_GET_DEVICE_INTERFACE_NAME)
            && !string.IsNullOrEmpty(dd.DeviceID))
            return dd.DeviceID;
        return szDevice;
    }
}
