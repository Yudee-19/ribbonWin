using RibbonWin.Core;
using Xunit;

namespace RibbonWin.Core.Tests;

public class SnapDetectorTests
{
    private static Rect R(int width) => new(100, 8, width, 1024);

    private static SnapDetector Applied(nint hwnd, int width, long at)
    {
        var d = new SnapDetector(quietMs: 150, thresholdPx: 20);
        d.BeginApply([new WindowPlacement(hwnd, R(width))], at);
        d.EndApply(at);
        return d;
    }

    [Fact]
    public void UnknownWindow_IsNotUserResize()
    {
        var d = new SnapDetector(150, 20);
        Assert.False(d.IsUserChange(1, R(500), 10_000));
    }

    [Fact]
    public void LargeChangeAfterQuietPeriod_IsUserResize()
    {
        var d = Applied(1, 900, 1000);
        Assert.True(d.IsUserChange(1, R(600), 1200));
    }

    [Fact]
    public void ChangeWithinQuietPeriod_IsIgnored()
    {
        var d = Applied(1, 900, 1000);
        Assert.False(d.IsUserChange(1, R(600), 1150));
    }

    [Fact]
    public void SmallChange_IsIgnored()
    {
        var d = Applied(1, 900, 1000);
        Assert.False(d.IsUserChange(1, R(920), 5000));
    }

    [Fact]
    public void EventsDuringApply_AreNeverUserResize_EvenWithStaleTick()
    {
        var d = Applied(1, 900, 1000);
        d.BeginApply([new WindowPlacement(1, R(600))], 5000);
        // Delivered re-entrantly while SetWindowPos is still running.
        Assert.False(d.IsUserChange(1, R(600), 5000));
        d.EndApply(5001);
        Assert.False(d.IsUserChange(1, R(600), 5100));
    }

    [Fact]
    public void QuietPeriodCountsFromEndOfApply()
    {
        var d = new SnapDetector(150, 20);
        d.BeginApply([new WindowPlacement(1, R(900))], 1000);
        d.EndApply(1400);
        Assert.False(d.IsUserChange(1, R(600), 1500));
    }

    [Fact]
    public void WindowThatRefusesOurWidth_DoesNotRetrigger()
    {
        var d = Applied(1, 600, 1000);
        // The window answers our move with its minimum width of 700.
        Assert.False(d.IsUserChange(1, R(700), 1050));
        // A later unrelated move at the same width is not a resize.
        Assert.False(d.IsUserChange(1, R(700), 3000));
    }

    [Fact]
    public void UserResize_FiresOnce_ThenRelayoutThatIsRefusedDoesNotRetrigger()
    {
        var d = Applied(1, 900, 1000);
        Assert.True(d.IsUserChange(1, R(640), 2000));
        Assert.False(d.IsUserChange(1, R(640), 2300));
        // Our re-layout asks for 600; the window keeps 640.
        d.BeginApply([new WindowPlacement(1, R(600))], 2400);
        d.EndApply(2400);
        Assert.False(d.IsUserChange(1, R(640), 2450));
        Assert.False(d.IsUserChange(1, R(640), 4000));
    }

    [Fact]
    public void EndApply_DoesNotExtendQuietPeriodOfWindowsOutsideTheBatch()
    {
        var d = Applied(1, 900, 1000);
        d.BeginApply([new WindowPlacement(2, R(500))], 3000);
        d.EndApply(3000);
        Assert.True(d.IsUserChange(1, R(600), 3050));
    }

    [Fact]
    public void Forget_DropsTheWindow()
    {
        var d = Applied(1, 900, 1000);
        d.Forget(1);
        Assert.False(d.IsUserChange(1, R(600), 5000));
    }

    // Keyboard Snap to the other half keeps the width but moves the window: still the user's change.
    [Fact]
    public void LargeMoveAtSameWidth_IsUserChange()
    {
        var d = Applied(1, 900, 1000);
        Assert.True(d.IsUserChange(1, new Rect(1000, 8, 900, 1024), 2000));
    }

    [Fact]
    public void LargeHeightChange_IsUserChange()
    {
        var d = Applied(1, 900, 1000);
        Assert.True(d.IsUserChange(1, new Rect(100, 8, 900, 500), 2000));
    }

    [Fact]
    public void SmallMoveAndResize_IsIgnored()
    {
        var d = Applied(1, 900, 1000);
        Assert.False(d.IsUserChange(1, new Rect(92, 0, 912, 1040), 2000));
    }

    [Fact]
    public void WindowThatRefusesOurPosition_DoesNotRetrigger()
    {
        var d = Applied(1, 900, 1000);
        // The app answers our move by putting itself back somewhere else; that becomes the baseline.
        Assert.False(d.IsUserChange(1, new Rect(600, 300, 900, 600), 1050));
        Assert.False(d.IsUserChange(1, new Rect(600, 300, 900, 600), 3000));
    }

    // A same-step change gets one re-layout; a window that keeps moving itself back can't loop.
    [Fact]
    public void SameStepRelayout_OnlyOnceUntilRearmed()
    {
        var d = new SnapDetector(150, 20);
        Assert.True(d.TrySameStepRelayout(1));
        Assert.False(d.TrySameStepRelayout(1));
        Assert.True(d.TrySameStepRelayout(2));
        d.Rearm(1);
        Assert.True(d.TrySameStepRelayout(1));
    }

    [Fact]
    public void Forget_RearmsSameStepRelayout()
    {
        var d = new SnapDetector(150, 20);
        d.TrySameStepRelayout(1);
        d.Forget(1);
        Assert.True(d.TrySameStepRelayout(1));
    }

    // ---- Parked windows: their own moves and DPI rescales are never the user's ----

    [Fact]
    public void ParkedWindow_LateSelfResize_IsNotUserChange_AndRefreshesBaseline()
    {
        var d = new SnapDetector(150, 20);
        var parked = new Rect(0, 1081, 1904, 1024);
        d.BeginApply([new WindowPlacement(1, parked, Parked: true)], 1000);
        d.EndApply(1000);
        // A slow app rescales itself for another DPI well after the quiet period.
        var rescaled = new Rect(0, 1081, 1269, 683);
        Assert.False(d.IsUserChange(1, rescaled, 3000));
        Assert.False(d.IsUserChange(1, new Rect(0, 1081, 1904, 1024), 5000));
    }

    [Fact]
    public void UnparkedWindow_CountsUserChangesAgain()
    {
        var d = new SnapDetector(150, 20);
        d.BeginApply([new WindowPlacement(1, new Rect(0, 1081, 900, 1024), Parked: true)], 1000);
        d.EndApply(1000);
        Assert.False(d.IsUserChange(1, R(600), 2000));

        d.BeginApply([new WindowPlacement(1, R(900))], 3000);
        d.EndApply(3000);
        Assert.True(d.IsUserChange(1, R(600), 4000));
    }

    [Fact]
    public void ParkedFlag_IsPerWindow()
    {
        var d = new SnapDetector(150, 20);
        d.BeginApply([new WindowPlacement(1, R(900), Parked: true), new WindowPlacement(2, R(900))], 1000);
        d.EndApply(1000);
        Assert.False(d.IsUserChange(1, R(600), 2000));
        Assert.True(d.IsUserChange(2, R(600), 2000));
    }

    [Fact]
    public void UserChange_ReportsTheRectBefore()
    {
        var d = Applied(1, 900, 1000);
        Assert.True(d.IsUserChange(1, R(600), 1200, out var before));
        Assert.Equal(R(900), before);
        Assert.False(d.IsUserChange(1, R(600), 1300, out before));
        Assert.Equal(R(600), before);
    }
}
