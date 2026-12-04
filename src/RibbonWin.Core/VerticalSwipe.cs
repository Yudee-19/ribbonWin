namespace RibbonWin.Core;

public enum VerticalAction { None, TaskView, CloseTaskView, ShowDesktop, RestoreWindows }

/// <summary>
/// Three-finger up/down state, matching Windows' own swipes:
/// <list type="bullet">
/// <item>Up opens Task View; down while Task View is open closes it, back to the open windows (it never minimizes them).</item>
/// <item>Down shows the desktop; the next up (or down) brings the windows back if nothing was activated since.</item>
/// </list>
/// Activating a window (e.g. picking one in Task View, or clicking after showing the desktop) resets both.
/// </summary>
public sealed class VerticalSwipe
{
    private bool _desktopShown;
    private bool _taskViewOpen;

    public VerticalAction OnUp()
    {
        if (_taskViewOpen) return VerticalAction.None;
        if (_desktopShown)
        {
            _desktopShown = false;
            return VerticalAction.RestoreWindows;
        }
        _taskViewOpen = true;
        return VerticalAction.TaskView;
    }

    /// <summary>
    /// In Task View, down closes it. Otherwise down shows the desktop; a second down (nothing activated in between)
    /// sends the same Win+D, which brings the windows back, so it is RestoreWindows and the next up opens Task View.
    /// </summary>
    public VerticalAction OnDown()
    {
        if (_taskViewOpen)
        {
            _taskViewOpen = false;
            return VerticalAction.CloseTaskView;
        }
        _desktopShown = !_desktopShown;
        return _desktopShown ? VerticalAction.ShowDesktop : VerticalAction.RestoreWindows;
    }

    public void OnWindowActivated()
    {
        _desktopShown = false;
        _taskViewOpen = false;
    }
}
