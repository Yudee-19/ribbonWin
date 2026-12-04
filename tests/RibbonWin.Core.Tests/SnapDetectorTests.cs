using RibbonWin.Core;
using Xunit;

namespace RibbonWin.Core.Tests;

public class SnapDetectorTests
{
    private static SnapDetector Applied(nint hwnd, int width, long at)
    {
        var d = new SnapDetector(quietMs: 150, thresholdPx: 20);
        d.BeginApply([(hwnd, width)], at);
        d.EndApply(at);
        return d;
    }

    [Fact]
    public void UnknownWindow_IsNotUserResize()
    {
        var d = new SnapDetector(150, 20);
        Assert.False(d.IsUserResize(1, 500, 10_000));
    }

    [Fact]
    public void LargeChangeAfterQuietPeriod_IsUserResize()
    {
        var d = Applied(1, 900, 1000);
        Assert.True(d.IsUserResize(1, 600, 1200));
    }

    [Fact]
    public void ChangeWithinQuietPeriod_IsIgnored()
    {
        var d = Applied(1, 900, 1000);
        Assert.False(d.IsUserResize(1, 600, 1150));
    }

    [Fact]
    public void SmallChange_IsIgnored()
    {
        var d = Applied(1, 900, 1000);
        Assert.False(d.IsUserResize(1, 920, 5000));
    }

    [Fact]
    public void EventsDuringApply_AreNeverUserResize_EvenWithStaleTick()
    {
        var d = Applied(1, 900, 1000);
        d.BeginApply([(1, 600)], 5000);
        // Delivered re-entrantly while SetWindowPos is still running.
        Assert.False(d.IsUserResize(1, 600, 5000));
        d.EndApply(5001);
        Assert.False(d.IsUserResize(1, 600, 5100));
    }

    [Fact]
    public void QuietPeriodCountsFromEndOfApply()
    {
        var d = new SnapDetector(150, 20);
        d.BeginApply([(1, 900)], 1000);
        d.EndApply(1400);
        Assert.False(d.IsUserResize(1, 600, 1500));
    }

    [Fact]
    public void WindowThatRefusesOurWidth_DoesNotRetrigger()
    {
        var d = Applied(1, 600, 1000);
        // The window answers our move with its minimum width of 700.
        Assert.False(d.IsUserResize(1, 700, 1050));
        // A later unrelated move at the same width is not a resize.
        Assert.False(d.IsUserResize(1, 700, 3000));
    }

    [Fact]
    public void UserResize_FiresOnce_ThenRelayoutThatIsRefusedDoesNotRetrigger()
    {
        var d = Applied(1, 900, 1000);
        Assert.True(d.IsUserResize(1, 640, 2000));
        Assert.False(d.IsUserResize(1, 640, 2300));
        // Our re-layout asks for 600; the window keeps 640.
        d.BeginApply([(1, 600)], 2400);
        d.EndApply(2400);
        Assert.False(d.IsUserResize(1, 640, 2450));
        Assert.False(d.IsUserResize(1, 640, 4000));
    }

    [Fact]
    public void EndApply_DoesNotExtendQuietPeriodOfWindowsOutsideTheBatch()
    {
        var d = Applied(1, 900, 1000);
        d.BeginApply([(2, 500)], 3000);
        d.EndApply(3000);
        Assert.True(d.IsUserResize(1, 600, 3050));
    }

    [Fact]
    public void Forget_DropsTheWindow()
    {
        var d = Applied(1, 900, 1000);
        d.Forget(1);
        Assert.False(d.IsUserResize(1, 600, 5000));
    }
}
