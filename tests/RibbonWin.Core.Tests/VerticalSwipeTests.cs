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
}
