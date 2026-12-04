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

        var (processName, elevated) = ProcessInfo(AppProcessId(hwnd));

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

    private const string FrameClass = HostedApps.FrameClass;
    private const string CoreWindowClass = "Windows.UI.Core.CoreWindow";
    private const int HostedCacheLimit = 256;
    private static readonly Lock HostedGate = new();
    /// <summary>Frame window → the Store app last seen inside it (pid and process name).</summary>
    private static readonly Dictionary<nint, (uint Pid, string Name)> Hosted = [];

    /// <summary>
    /// The process that owns the app shown in a top-level window: usually the window's own process. A Store (UWP) app's
    /// top-level window is an ApplicationFrameWindow of ApplicationFrameHost, shared by every Store app; the app itself is
    /// the frame's child CoreWindow, in the app's own process (CalculatorApp, ...). That process is what the tiler, the
    /// ignore list and Settings › Apps go by, so turning off one Store app doesn't turn off all of them.
    /// <para>Limits: while a Store app is suspended or minimized Windows may take the CoreWindow out of its frame. Then
    /// the app last seen in that frame is used if it still runs under the same name; a frame never seen with its app
    /// (for example one that was minimized before RibbonWin started) counts as ApplicationFrameHost until it is shown.</para>
    /// </summary>
    public static uint AppProcessId(nint hwnd)
    {
        GetWindowThreadProcessId(hwnd, out var pid);
        if (ReadClassName(hwnd) != FrameClass) return pid;
        var core = UiNative.FindWindowEx(hwnd, 0, CoreWindowClass, null);
        if (core != 0)
        {
            GetWindowThreadProcessId(core, out var app);
            if (app != 0 && app != pid)
            {
                Remember(hwnd, app);
                return app;
            }
        }
        lock (HostedGate)
        {
            if (Hosted.TryGetValue(hwnd, out var last) && ProcessInfo(last.Pid).Name == last.Name) return last.Pid;
        }
        return pid;
    }

    /// <summary>The name of the window's app process (<see cref="AppProcessId"/>), "" if unreadable.</summary>
    public static string AppProcessName(nint hwnd) => ProcessInfo(AppProcessId(hwnd)).Name;

    private static void Remember(nint frame, uint app)
    {
        var name = ProcessInfo(app).Name;
        if (name.Length == 0) return;
        lock (HostedGate)
        {
            if (Hosted.Count >= HostedCacheLimit)
                foreach (var gone in Hosted.Keys.Where(h => !IsWindow(h)).ToList()) Hosted.Remove(gone);
            Hosted[frame] = (app, name);
        }
    }

    /// <summary>The full path of the image of the window's app process (<see cref="AppProcessId"/>), or null if unreadable.</summary>
    public static string? ImagePath(nint hwnd)
    {
        var pid = AppProcessId(hwnd);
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
