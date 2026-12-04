using RibbonWin.Core;
using Xunit;

namespace RibbonWin.Core.Tests;

public class WidthStepsTests
{
    private static readonly double[] Steps = { 1 / 3.0, 0.5, 2 / 3.0, 1.0 };

    [Fact]
    public void ColumnPixelWidth_Half_FillsWithGaps()
    {
        Assert.Equal(948, WidthSteps.ColumnPixelWidth(0.5, 1920, 8));
        Assert.Equal(1920, 948 * 2 + 8 * 3);
    }

    [Fact]
    public void ColumnPixelWidth_Full() =>
        Assert.Equal(1904, WidthSteps.ColumnPixelWidth(1.0, 1920, 8));

    [Fact]
    public void Next_AdvancesAndWraps()
    {
        Assert.Equal(2 / 3.0, WidthSteps.Next(0.5, Steps));
        Assert.Equal(1 / 3.0, WidthSteps.Next(1.0, Steps));
        Assert.Equal(0.5, WidthSteps.Next(0.4, Steps));
    }

    [Fact]
    public void Nearest_PicksClosestStep()
    {
        Assert.Equal(0.5, WidthSteps.Nearest(950, 1920, 8, Steps));
        Assert.Equal(1.0, WidthSteps.Nearest(1900, 1920, 8, Steps));
    }
}
