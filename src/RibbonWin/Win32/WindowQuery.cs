using System.Text;
using RibbonWin.Core;
using static RibbonWin.Win32.Native;

namespace RibbonWin.Win32;

/// <summary>Reads window facts from Win32 and DWM. Never moves anything.</summary>
internal sealed class WindowQuery(VirtualDesktops desktops)
{
    public bool SelfElevated { get; } = IsProcessElevated(GetCurrentProcess());

    public IEnumerable<nint> TopLevelWindows()
    {
        var result = new List<nint>();
        EnumWindows((hwnd, _) => { result.Add(hwnd); return true; }, 0);
        return result;
    }

    public WindowFacts Facts(nint hwnd, Guid currentDesktop)
    {
        long style = GetWindowLongPtr(hwnd, GWL_STYLE);
        long exStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE);
        bool hasCaption = (style & WS_CAPTION) == WS_CAPTION;

        GetWindowThreadProcessId(hwnd, out var pid);
        var (processName, elevated) = ProcessInfo(pid);

        return new WindowFacts(
            Hwnd: hwnd,
            Visible: IsWindowVisible(hwnd),
            Minimized: IsIconic(hwnd),
            Cloak: Cloak(hwnd),
            HasCaption: hasCaption,
            IsToolWindow: (exStyle & WS_EX_TOOLWINDOW) != 0,
            HasOwner: GetWindow(hwnd, GW_OWNER) != 0,
            IsPopup: (style & WS_POPUP) != 0,
            Resizable: (style & WS_THICKFRAME) != 0,
            Fullscreen: !hasCaption && IsFullscreenSized(hwnd),
            ProcessName: processName,
            ClassName: ReadClassName(hwnd),
            Elevated: elevated,
            DesktopId: desktops.DesktopOf(hwnd),
            CurrentDesktopId: currentDesktop,
            OnCurrentDesktop: desktops.IsOnCurrentDesktop(hwnd));
    }

    /// <summary>The bounds without the invisible resize borders; falls back to GetWindowRect.</summary>
    public Rect VisibleBounds(nint hwnd) => VisibleBoundsOf(hwnd);

    public bool IsHung(nint hwnd) => IsHungAppWindow(hwnd);

    internal static Rect VisibleBoundsOf(nint hwnd)
    {
        if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT r, System.Runtime.InteropServices.Marshal.SizeOf<RECT>()) == 0)
            return ToRect(r);
        return GetWindowRect(hwnd, out r) ? ToRect(r) : default;
    }

    public bool IsMaximized(nint hwnd) => IsZoomed(hwnd);

    public bool IsMinimized(nint hwnd) => IsIconic(hwnd);

    public bool IsVisible(nint hwnd) => IsWindowVisible(hwnd);

    public bool Exists(nint hwnd) => IsWindow(hwnd);

    /// <summary>False for child windows (event hooks also report those).</summary>
    public bool IsTopLevel(nint hwnd) => GetAncestor(hwnd, GA_ROOT) == hwnd;

    public nint Foreground() => GetForegroundWindow();

    public CloakKind CloakOf(nint hwnd) => Cloak(hwnd);

    public string Title(nint hwnd)
    {
        var len = GetWindowTextLength(hwnd);
        if (len <= 0) return "";
        var sb = new StringBuilder(len + 1);
        GetWindowText(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    internal static Rect ToRect(RECT r) => new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);

    private static CloakKind Cloak(nint hwnd) =>
        DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 ? (CloakKind)cloaked : CloakKind.None;

    public string ClassName(nint hwnd) => ReadClassName(hwnd);

    /// <summary>The full path of the window's process image, or null if it can't be read.</summary>
    public static string? ImagePath(nint hwnd)
    {
        GetWindowThreadProcessId(hwnd, out var pid);
        var process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (process == 0) return null;
        try
        {
            var sb = new StringBuilder(1024);
            var size = sb.Capacity;
            return QueryFullProcessImageName(process, 0, sb, ref size) ? sb.ToString() : null;
        }
        finally
        {
            CloseHandle(process);
        }
    }

    private static string ReadClassName(nint hwnd)
    {
        var sb = new StringBuilder(256);
        return GetClassName(hwnd, sb, sb.Capacity) > 0 ? sb.ToString() : "";
    }

    private static bool IsFullscreenSized(nint hwnd) =>
        GetWindowRect(hwnd, out var r) && ToRect(r) == Monitors.ForWindow(hwnd).Bounds;

    /// <summary>Process name without extension ("" if unreadable); a process we cannot open counts as elevated.</summary>
    private static (string Name, bool Elevated) ProcessInfo(uint pid)
    {
        var process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (process == 0) return ("", true);
        try
        {
            var sb = new StringBuilder(1024);
            var size = sb.Capacity;
            var name = QueryFullProcessImageName(process, 0, sb, ref size)
                ? Path.GetFileNameWithoutExtension(sb.ToString())
                : "";
            return (name, IsProcessElevated(process));
        }
        finally
        {
            CloseHandle(process);
        }
    }

    private static bool IsProcessElevated(nint process)
    {
        if (!OpenProcessToken(process, TOKEN_QUERY, out var token)) return true;
        try
        {
            return !GetTokenInformation(token, TokenElevation, out int elevated, sizeof(int), out _) || elevated != 0;
        }
        finally
        {
            CloseHandle(token);
        }
    }
}
