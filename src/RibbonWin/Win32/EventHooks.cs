using System.ComponentModel;
using System.Runtime.InteropServices;
using static RibbonWin.Win32.Native;

namespace RibbonWin.Win32;

/// <summary>
/// One out-of-context WinEvent hook for every event; forwards only top-level window events of interest.
/// Must be created on a thread that pumps messages: callbacks arrive on that thread.
/// </summary>
internal sealed class EventHooks : IDisposable
{
    public const uint SystemForeground = 0x0003;
    public const uint MoveSizeStart = 0x000A;
    public const uint MoveSizeEnd = 0x000B;
    public const uint MinimizeStart = 0x0016;
    public const uint MinimizeEnd = 0x0017;
    public const uint ObjectDestroy = 0x8001;
    public const uint ObjectShow = 0x8002;
    public const uint ObjectHide = 0x8003;
    public const uint ObjectLocationChange = 0x800B;
    public const uint ObjectCloaked = 0x8017;
    public const uint ObjectUncloaked = 0x8018;

    private static readonly HashSet<uint> Forwarded =
    [
        SystemForeground, MoveSizeStart, MoveSizeEnd, MinimizeStart, MinimizeEnd,
        ObjectDestroy, ObjectShow, ObjectHide, ObjectLocationChange, ObjectCloaked, ObjectUncloaked,
    ];

    // Kept in a field so the GC never collects the delegate native code still calls.
    private readonly WinEventProc _callback;
    private nint _hook;

    public event Action<uint, nint>? WinEvent;

    public EventHooks()
    {
        _callback = OnEvent;
        _hook = SetWinEventHook(EVENT_MIN, EVENT_MAX, 0, _callback, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        if (_hook == 0) throw new Win32Exception(Marshal.GetLastWin32Error(), "SetWinEventHook failed.");
    }

    public void Dispose()
    {
        if (_hook == 0) return;
        UnhookWinEvent(_hook);
        _hook = 0;
    }

    private void OnEvent(nint hook, uint evt, nint hwnd, int idObject, int idChild, uint threadId, uint timeMs)
    {
        if (hwnd == 0 || idObject != OBJID_WINDOW || idChild != CHILDID_SELF || !Forwarded.Contains(evt)) return;
        try
        {
            WinEvent?.Invoke(evt, hwnd);
        }
        catch (Exception ex)
        {
            // An exception must never unwind into the native caller; that would take the process down
            // without the restore-on-crash path.
            Log.Error($"WinEvent 0x{evt:X} for 0x{hwnd:X} failed.", ex);
        }
    }
}
