using RibbonWin.Core;
using Xunit;

namespace RibbonWin.Core.Tests;

public class WheelFilterTests
{
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void NoAlt_NeverHandled(bool enabled, bool horizontal) =>
        Assert.False(WheelFilter.ShouldHandle(altDown: false, enabled, horizontal));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Disabled_NeverHandled(bool horizontal) =>
        Assert.False(WheelFilter.ShouldHandle(altDown: true, enabled: false, horizontal));

    [Fact]
    public void AltHorizontal_Handled() =>
        Assert.True(WheelFilter.ShouldHandle(altDown: true, enabled: true, horizontal: true));

    [Fact]
    public void AltVertical_Handled() =>
        Assert.True(WheelFilter.ShouldHandle(altDown: true, enabled: true, horizontal: false));

    [Fact]
    public void ToPixels_OneNotch_160()
    {
        Assert.Equal(160, WheelFilter.ToPixels(120, horizontal: true));
        Assert.Equal(-160, WheelFilter.ToPixels(-120, horizontal: true));
        Assert.Equal(80, WheelFilter.ToPixels(60, horizontal: true));
    }

    [Fact]
    public void VerticalUp_IsNegativeOffset()
    {
        Assert.Equal(-160, WheelFilter.ToPixels(120, horizontal: false));
        Assert.Equal(160, WheelFilter.ToPixels(-120, horizontal: false));
    }

    private static readonly Rect[] Slidable = [new(0, 0, 1920, 1080), new(-1280, 0, 1280, 1024)];

    [Theory]
    [InlineData(100, 100)]
    [InlineData(0, 0)]
    [InlineData(1919, 1079)]
    [InlineData(-1280, 500)]
    public void AltInsideSlidableArea_Handled(int x, int y) =>
        Assert.True(WheelFilter.ShouldHandle(altDown: true, enabled: true, horizontal: true, x, y, Slidable));

    [Theory]
    [InlineData(1920, 100)] // right edge is exclusive
    [InlineData(100, 1080)]
    [InlineData(3000, 500)] // a monitor whose strip can't slide
    [InlineData(-1281, 500)]
    public void AltOutsideSlidableAreas_PassesThrough(int x, int y) =>
        Assert.False(WheelFilter.ShouldHandle(altDown: true, enabled: true, horizontal: false, x, y, Slidable));

    [Fact]
    public void NoSlidableArea_PassesThrough() =>
        Assert.False(WheelFilter.ShouldHandle(altDown: true, enabled: true, horizontal: true, 10, 10, []));

    [Fact]
    public void InsideArea_NoAltOrDisabled_PassesThrough()
    {
        Assert.False(WheelFilter.ShouldHandle(altDown: false, enabled: true, horizontal: true, 10, 10, Slidable));
        Assert.False(WheelFilter.ShouldHandle(altDown: true, enabled: false, horizontal: true, 10, 10, Slidable));
    }
}
