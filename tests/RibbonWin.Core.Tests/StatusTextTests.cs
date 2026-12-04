using RibbonWin.Core.Ui;
using Xunit;

namespace RibbonWin.Core.Tests;

public sealed class StatusTextTests
{
    [Theory]
    [InlineData(0, 1, "0 windows on 1 monitor")]
    [InlineData(1, 1, "1 window on 1 monitor")]
    [InlineData(5, 2, "5 windows on 2 monitors")]
    public void Summary(int windows, int monitors, string expected) =>
        Assert.Equal(expected, StatusText.Summary(windows, monitors));

    [Fact]
    public void Flyout_On()
    {
        Assert.Equal("Tiling 5 windows", StatusText.FlyoutSubtitle(paused: false, windows: 5));
        Assert.Equal("Tiling 1 window", StatusText.FlyoutSubtitle(paused: false, windows: 1));
        Assert.Equal("Tiling is on", StatusText.ToggleTitle(paused: false));
        Assert.Equal("Click to pause and put windows back", StatusText.ToggleHint(paused: false));
    }

    [Fact]
    public void Flyout_Paused()
    {
        Assert.Equal("Paused", StatusText.FlyoutSubtitle(paused: true, windows: 5));
        Assert.Equal("Tiling is paused", StatusText.ToggleTitle(paused: true));
        Assert.Equal("Click to tile your windows again", StatusText.ToggleHint(paused: true));
    }

    [Fact]
    public void Tooltip()
    {
        Assert.Equal("RibbonWin · Tiling 5 windows on 2 monitors", StatusText.Tooltip(paused: false, windows: 5, monitors: 2));
        Assert.Equal("RibbonWin · Paused", StatusText.Tooltip(paused: true, windows: 5, monitors: 2));
    }

    [Fact]
    public void Tooltip_FitsTheTrayLimit() =>
        Assert.True(StatusText.Tooltip(false, int.MaxValue, int.MaxValue).Length <= 127);
}
