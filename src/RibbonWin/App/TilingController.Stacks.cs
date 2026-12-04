using RibbonWin.Core;

namespace RibbonWin.App;

/// <summary>
/// Stacks: the stack hotkeys, taking a dragged or snapped window out of its stack, and rebuilding stacks after a crash.
/// Closing, minimizing, desktop moves, pinning and sending to another monitor leave a stack through Strip.Remove.
/// </summary>
internal sealed partial class TilingController
{
    /// <summary>StackLeft, Unstack, FocusUp and FocusDown on the focused window of <paramref name="strip"/>.</summary>
    private void OnStackHotkey(HotkeyAction action, StripKey key, Strip strip, Column focused)
    {
        switch (action)
        {
            case HotkeyAction.StackLeft:
                if (strip.StackIntoLeft(focused.Hwnd)) RequestLayout(key);
                break;
            case HotkeyAction.Unstack:
                if (strip.Unstack(focused.Hwnd)) RequestLayout(key);
                break;
            case HotkeyAction.FocusUp:
            case HotkeyAction.FocusDown:
                FocusAndActivate(key, strip, strip.NeighborInGroup(action == HotkeyAction.FocusUp ? -1 : 1));
                break;
        }
    }

    /// <summary>Focuses <paramref name="next"/> in its strip (its group remembers it), scrolls to it and activates it.</summary>
    private void FocusAndActivate(StripKey key, Strip strip, nint? next)
    {
        if (next is not { } hwnd) return;
        strip.Focus(hwnd);
        RequestLayout(key);
        _mover.Activate(hwnd);
    }

    /// <summary>
    /// Takes a window the user moved by hand or snapped out of its stack, so the drop and snap rules (which act on
    /// whole groups) then apply to it alone. It becomes its own column right of the stack. False if it wasn't stacked.
    /// </summary>
    /// <param name="why">For the log line: how the window left its stack ("dragged", "snapped").</param>
    private bool LeaveStack(Strip strip, nint hwnd, string why)
    {
        if (!strip.Unstack(hwnd)) return false;
        Log.Info($"0x{hwnd:X} was {why}: it left its stack.");
        return true;
    }

    /// <summary>
    /// Crash recovery: a window just re-adopted from the state file goes back into its saved stack, under
    /// <paramref name="above"/>. Only when that window is in the group right before it in the same strip (it was
    /// adopted on another monitor, for example, otherwise): then it stays a plain column.
    /// </summary>
    private void RejoinSavedStack(nint hwnd, nint above)
    {
        if (_workspace.Find(hwnd) is not { } found) return;
        var strip = found.Strip;
        int group = strip.GroupIndexOf(hwnd);
        if (group < 1 || strip.GroupIndexOf(above) != group - 1) return;
        strip.StackIntoLeft(hwnd);
    }
}
