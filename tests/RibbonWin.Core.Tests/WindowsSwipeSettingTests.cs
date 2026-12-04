using RibbonWin.Core;
using Xunit;

namespace RibbonWin.Core.Tests;

public class WindowsSwipeSettingTests
{
    [Fact]
    public void MissingValue_IsOn() => Assert.True(WindowsSwipeSetting.IsOn(null));

    [Fact]
    public void Zero_IsOff() => Assert.False(WindowsSwipeSetting.IsOn(0));

    [Fact]
    public void ZeroQword_IsOff() => Assert.False(WindowsSwipeSetting.IsOn(0L));

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void NonZero_IsOn(int value) => Assert.True(WindowsSwipeSetting.IsOn(value));
}
