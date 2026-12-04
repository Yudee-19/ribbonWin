using RibbonWin.Core;
using Xunit;

namespace RibbonWin.Core.Tests;

public class VerticalSwipeTests
{
    [Fact]
    public void Up_Default_IsTaskView() => Assert.Equal(VerticalAction.TaskView, new VerticalSwipe().OnUp());

    [Fact]
    public void Down_Then_Up_Restores()
    {
        var v = new VerticalSwipe();
        Assert.Equal(VerticalAction.ShowDesktop, v.OnDown());
        Assert.Equal(VerticalAction.RestoreWindows, v.OnUp());
    }

    [Fact]
    public void Down_Activation_Up_IsTaskView()
    {
        var v = new VerticalSwipe();
        v.OnDown();
        v.OnWindowActivated();
        Assert.Equal(VerticalAction.TaskView, v.OnUp());
    }

    [Fact]
    public void Down_Up_Up_IsTaskView()
    {
        var v = new VerticalSwipe();
        v.OnDown();
        v.OnUp();
        Assert.Equal(VerticalAction.TaskView, v.OnUp());
    }

    [Fact]
    public void Down_Down_RestoresWindows_ThenUpIsTaskView()
    {
        // Win+D toggles: the second down brings the windows back, so the next up must not send Win+D again.
        var v = new VerticalSwipe();
        Assert.Equal(VerticalAction.ShowDesktop, v.OnDown());
        Assert.Equal(VerticalAction.RestoreWindows, v.OnDown());
        Assert.Equal(VerticalAction.TaskView, v.OnUp());
    }

    [Fact]
    public void Up_Then_Down_ClosesTaskView_NotShowDesktop()
    {
        // In Task View, down goes back to the open windows (Windows' default), it doesn't minimize them.
        var v = new VerticalSwipe();
        Assert.Equal(VerticalAction.TaskView, v.OnUp());
        Assert.Equal(VerticalAction.CloseTaskView, v.OnDown());
        // Back to normal: the next down shows the desktop.
        Assert.Equal(VerticalAction.ShowDesktop, v.OnDown());
    }

    [Fact]
    public void Up_Up_DoesNothingWhileTaskViewOpen()
    {
        var v = new VerticalSwipe();
        v.OnUp();
        Assert.Equal(VerticalAction.None, v.OnUp());
        Assert.Equal(VerticalAction.CloseTaskView, v.OnDown());
    }

    [Fact]
    public void Up_PickWindow_Down_ShowsDesktop()
    {
        // Picking a window in Task View closes it and activates that window.
        var v = new VerticalSwipe();
        v.OnUp();
        v.OnWindowActivated();
        Assert.Equal(VerticalAction.ShowDesktop, v.OnDown());
    }

    [Fact]
    public void Down_Up_RestoresWindows_ThenDown_ShowsDesktop()
    {
        // Up after a down restores the windows (no Task View), so the next down is a plain show-desktop.
        var v = new VerticalSwipe();
        v.OnDown();
        Assert.Equal(VerticalAction.RestoreWindows, v.OnUp());
        Assert.Equal(VerticalAction.ShowDesktop, v.OnDown());
    }

    [Fact]
    public void Down_Down_Down_ShowsDesktopAgain()
    {
        var v = new VerticalSwipe();
        v.OnDown();
        v.OnDown();
        Assert.Equal(VerticalAction.ShowDesktop, v.OnDown());
        Assert.Equal(VerticalAction.RestoreWindows, v.OnUp());
    }
}
