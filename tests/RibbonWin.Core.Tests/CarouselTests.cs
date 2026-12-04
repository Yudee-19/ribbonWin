using RibbonWin.Core;
using Xunit;

namespace RibbonWin.Core.Tests;

public class CarouselTests
{
    private static readonly int[] Starts = [0, 956, 956];
    private static readonly int[] Widths = [948, 948, 948];

    [Fact]
    public void SettleTarget_SlowRelease_NearestStart()
    {
        Assert.Equal(0, Carousel.SettleTarget(Starts, Widths, 1920, 400, 0, 956).Offset);
        Assert.Equal(956, Carousel.SettleTarget(Starts, Widths, 1920, 700, 0, 956).Offset);
    }

    [Fact]
    public void SettleTarget_Flick_GoesOneFurther()
    {
        Assert.Equal(956, Carousel.SettleTarget(Starts, Widths, 1920, 100, 2000, 956).Offset);
    }

    [Fact]
    public void SettleTarget_NegativeFlick()
    {
        Assert.Equal(0, Carousel.SettleTarget(Starts, Widths, 1920, 900, -2000, 956).Offset);
    }

    [Fact]
    public void SettleTarget_ClampsAtEnds()
    {
        Assert.Equal(956, Carousel.SettleTarget(Starts, Widths, 1920, 956, 5000, 956).Offset);
        Assert.Equal(0, Carousel.SettleTarget(Starts, Widths, 1920, 0, -5000, 956).Offset);
    }

    [Fact]
    public void SettleTarget_EmptyStrip_ReturnsZeroAndMinusOne()
    {
        var (o, f) = Carousel.SettleTarget([], [], 1920, 300, 3000, 0);
        Assert.Equal(0, o);
        Assert.Equal(-1, f);
    }

    [Fact]
    public void SettleTarget_EverythingFits_ReturnsZero()
    {
        var (o, f) = Carousel.SettleTarget([0, 0], [948, 948], 1920, 50, 3000, 0);
        Assert.Equal(0, o);
        Assert.InRange(f, 0, 1);
    }

    [Fact]
    public void Ease_Endpoints_0_And_1()
    {
        Assert.Equal(0, Carousel.Ease(0));
        Assert.Equal(1, Carousel.Ease(1));
        Assert.Equal(0, Carousel.Ease(-1));
        Assert.Equal(1, Carousel.Ease(2));
    }
}
