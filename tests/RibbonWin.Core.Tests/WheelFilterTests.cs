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
}
