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
}
