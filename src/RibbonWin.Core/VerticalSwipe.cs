namespace RibbonWin.Core;

public enum VerticalAction { TaskView, ShowDesktop, RestoreWindows }

/// <summary>
/// Three-finger up/down toggle state: down shows the desktop; the next up (or down) restores the windows if nothing
/// has been activated since, otherwise up opens Task View.
/// </summary>
public sealed class VerticalSwipe
{
    private bool _desktopShown;

    public VerticalAction OnUp()
    {
        if (_desktopShown)
        {
            _desktopShown = false;
            return VerticalAction.RestoreWindows;
        }
        return VerticalAction.TaskView;
    }

    /// <summary>
    /// Down shows the desktop; a second down (nothing activated in between) sends the same Win+D, which brings the
    /// windows back, so it is RestoreWindows and the next up opens Task View.
    /// </summary>
    public VerticalAction OnDown()
    {
        _desktopShown = !_desktopShown;
        return _desktopShown ? VerticalAction.ShowDesktop : VerticalAction.RestoreWindows;
    }

    public void OnWindowActivated() => _desktopShown = false;
}
