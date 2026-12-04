using System.ComponentModel;
using System.Runtime.InteropServices;
using static RibbonWin.Win32.Native;

namespace RibbonWin.Win32;

/// <summary>
/// Out-of-context WinEvent hooks for just the event ranges we handle (so name, value, state and caret floods
/// never reach us), sharing one callback; forwards only top-level window events.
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

    /// <summary>Contiguous (min, max) ranges covering exactly the events above.</summary>
    private static readonly (uint Min, uint Max)[] Ranges =
    [
        (SystemForeground, SystemForeground),
        (MoveSizeStart, MoveSizeEnd),
        (MinimizeStart, MinimizeEnd),
        (ObjectDestroy, ObjectHide),
        (ObjectLocationChange, ObjectLocationChange),
        (ObjectCloaked, ObjectUncloaked),
    ];

    // Kept in a field so the GC never collects the delegate native code still calls.
    private readonly WinEventProc _callback;
    private readonly List<nint> _hooks = [];

    public event Action<uint, nint>? WinEvent;

    public EventHooks()
    {
        _callback = OnEvent;
        foreach (var (min, max) in Ranges)
        {
            var hook = SetWinEventHook(min, max, 0, _callback, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
            if (hook == 0)
            {
                var error = Marshal.GetLastWin32Error();
                Dispose();
                throw new Win32Exception(error, $"SetWinEventHook(0x{min:X}..0x{max:X}) failed.");
            }
            _hooks.Add(hook);
        }
    }

    public void Dispose()
    {
        foreach (var hook in _hooks) UnhookWinEvent(hook);
        _hooks.Clear();
    }

    private void OnEvent(nint hook, uint evt, nint hwnd, int idObject, int idChild, uint threadId, uint timeMs)
    {
        if (hwnd == 0 || idObject != OBJID_WINDOW || idChild != CHILDID_SELF) return;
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
