using RibbonWin.Core;
using Xunit;

namespace RibbonWin.Core.Tests;

public class DragTrackerTests
{
    [Fact]
    public void EndWithoutStart_IsNotUserDrag()
    {
        var t = new DragTracker();
        Assert.False(t.OnMoveSizeEnd(1));
    }

    [Fact]
    public void StartThenEnd_IsUserDrag()
    {
        var t = new DragTracker();
        t.OnMoveSizeStart(1);
        Assert.True(t.OnMoveSizeEnd(1));
    }

    [Fact]
    public void EndClearsState()
    {
        var t = new DragTracker();
        t.OnMoveSizeStart(1);
        Assert.True(t.OnMoveSizeEnd(1));
        Assert.False(t.OnMoveSizeEnd(1));
    }

    [Fact]
    public void StartForOtherWindow_DoesNotCount()
    {
        var t = new DragTracker();
        t.OnMoveSizeStart(2);
        Assert.False(t.OnMoveSizeEnd(1));
    }

    [Fact]
    public void IsActive_BetweenStartAndEndOnly()
    {
        var t = new DragTracker();
        Assert.False(t.IsActive(1));
        t.OnMoveSizeStart(1);
        Assert.True(t.IsActive(1));
        Assert.False(t.IsActive(2));
        t.OnMoveSizeEnd(1);
        Assert.False(t.IsActive(1));
    }

    [Fact]
    public void Clear_ForgetsDragsInProgress()
    {
        var t = new DragTracker();
        t.OnMoveSizeStart(1);
        t.OnMoveSizeStart(2);
        t.Clear();
        Assert.False(t.IsActive(1));
        Assert.False(t.IsActive(2));
        Assert.False(t.OnMoveSizeEnd(1));
    }
}
