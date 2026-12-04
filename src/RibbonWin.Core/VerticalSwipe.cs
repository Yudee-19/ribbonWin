namespace RibbonWin.Core;

public enum VerticalAction { TaskView, ShowDesktop, RestoreWindows }

/// <summary>
/// Three-finger up/down toggle state: down shows the desktop; the next up restores the windows if nothing has been
/// activated since, otherwise opens Task View.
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

    public VerticalAction OnDown()
    {
        _desktopShown = true;
        return VerticalAction.ShowDesktop;
    }

    public void OnWindowActivated() => _desktopShown = false;
}
