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
}
