using RibbonWin.Core;
using Xunit;

namespace RibbonWin.Core.Tests;

public class GeometryTests
{
    [Fact]
    public void ScreenToWorkspace_TaskbarOnTop_ShiftsUp()
    {
        var monitor = new Rect(0, 0, 1920, 1080);
        var work = new Rect(0, 48, 1920, 1032);
        Assert.Equal(new Rect(100, 52, 800, 600), Geometry.ScreenToWorkspace(new Rect(100, 100, 800, 600), monitor, work));
    }

    [Fact]
    public void ScreenToWorkspace_SecondaryMonitorTaskbarLeft_UsesThatMonitorsOffset()
    {
        var monitor = new Rect(1920, 0, 2560, 1440);
        var work = new Rect(1980, 0, 2500, 1440);
        Assert.Equal(new Rect(2040, 10, 800, 600), Geometry.ScreenToWorkspace(new Rect(2100, 10, 800, 600), monitor, work));
    }

    [Fact]
    public void ScreenToWorkspace_TaskbarAtBottom_IsUnchanged()
    {
        var monitor = new Rect(0, 0, 1920, 1080);
        var work = new Rect(0, 0, 1920, 1032);
        var r = new Rect(10, 20, 300, 400);
        Assert.Equal(r, Geometry.ScreenToWorkspace(r, monitor, work));
    }

    [Fact]
    public void Intersects_OverlapOnly()
    {
        var a = new Rect(0, 0, 100, 100);
        Assert.True(Geometry.Intersects(a, new Rect(50, 50, 100, 100)));
        Assert.False(Geometry.Intersects(a, new Rect(100, 0, 100, 100))); // touching edges
        Assert.False(Geometry.Intersects(a, new Rect(-3000, 0, 100, 100)));
    }

    [Fact]
    public void CenterIn_KeepsSizeWhenItFits()
    {
        var work = new Rect(0, 0, 1920, 1032);
        Assert.Equal(new Rect(560, 216, 800, 600), Geometry.CenterIn(new Rect(2500, 300, 800, 600), work));
    }

    [Fact]
    public void CenterIn_ClampsToWorkArea()
    {
        var work = new Rect(100, 40, 1820, 1000);
        Assert.Equal(new Rect(100, 40, 1820, 1000), Geometry.CenterIn(new Rect(2500, 0, 2560, 1400), work));
        Assert.Equal(new Rect(110, 40, 1800, 1000), Geometry.CenterIn(new Rect(2500, 0, 1800, 1400), work));
    }

    [Fact]
    public void AddFrameMargins_AddsInvisibleBorders()
    {
        var window = new Rect(93, 100, 814, 607);   // GetWindowRect: 7 px borders left/right/bottom
        var frame = new Rect(100, 100, 800, 600);   // DWM extended frame bounds
        Assert.Equal(new Rect(3, 10, 214, 307), Geometry.AddFrameMargins(new Rect(10, 10, 200, 300), window, frame));
    }

    [Fact]
    public void AddFrameMargins_MarginBeyondLimit_ReturnsVisibleAsIs()
    {
        var icon = new Rect(-32000, -32000, 160, 28); // GetWindowRect on a minimized window
        var frame = new Rect(100, 100, 800, 600);
        var visible = new Rect(10, 10, 200, 300);
        Assert.Equal(visible, Geometry.AddFrameMargins(visible, icon, frame, maxMargin: 16));
        Assert.NotEqual(visible, Geometry.AddFrameMargins(visible, icon, frame));
    }
    // ---- IsMostlyOffScreen ----

    private static readonly Rect[] TwoMonitors = [new(0, 0, 1920, 1080), new(1920, 0, 1920, 1080)];

    [Fact]
    public void MostlyOffScreen_FullyOnOneMonitor_No() =>
        Assert.False(Geometry.IsMostlyOffScreen(new Rect(100, 100, 800, 600), TwoMonitors));

    [Fact]
    public void MostlyOffScreen_HalfOnAMonitor_No() =>
        Assert.False(Geometry.IsMostlyOffScreen(new Rect(-400, 100, 800, 600), TwoMonitors));

    [Fact]
    public void MostlyOffScreen_OnlyASliverVisible_Yes() =>
        Assert.True(Geometry.IsMostlyOffScreen(new Rect(-788, 100, 800, 600), TwoMonitors));

    [Fact]
    public void MostlyOffScreen_ParkedBelowTheVirtualScreen_Yes() =>
        Assert.True(Geometry.IsMostlyOffScreen(new Rect(8, 1088, 800, 600), TwoMonitors));

    [Fact]
    public void MostlyOffScreen_SplitAcrossTwoMonitorsWithNeitherHoldingHalf_Yes() =>
        // 300 px on each monitor and 400 px below both: no monitor holds half of it.
        Assert.True(Geometry.IsMostlyOffScreen(new Rect(1620, 680, 600, 1000), TwoMonitors));

    [Fact]
    public void MostlyOffScreen_EmptyRect_No() =>
        Assert.False(Geometry.IsMostlyOffScreen(new Rect(-5000, -5000, 0, 0), TwoMonitors));
}
