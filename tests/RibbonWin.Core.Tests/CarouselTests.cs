using RibbonWin.Core;
using Xunit;

namespace RibbonWin.Core.Tests;

public class CarouselTests
{
    private static readonly int[] Starts = [0, 956, 956];
    private static readonly int[] Widths = [948, 948, 948];
    private static readonly int[] Xs = [8, 964, 1920];

    [Fact]
    public void SettleTarget_SlowRelease_NearestStart()
    {
        Assert.Equal(0, Carousel.SettleTarget(Starts, Xs, Widths, 1920, 400, 0, 956).Offset);
        Assert.Equal(956, Carousel.SettleTarget(Starts, Xs, Widths, 1920, 700, 0, 956).Offset);
    }

    [Fact]
    public void SettleTarget_Flick_GoesOneFurther()
    {
        Assert.Equal(956, Carousel.SettleTarget(Starts, Xs, Widths, 1920, 100, 2000, 956).Offset);
    }

    [Fact]
    public void SettleTarget_NegativeFlick()
    {
        Assert.Equal(0, Carousel.SettleTarget(Starts, Xs, Widths, 1920, 900, -2000, 956).Offset);
    }

    [Fact]
    public void SettleTarget_ClampsAtEnds()
    {
        Assert.Equal(956, Carousel.SettleTarget(Starts, Xs, Widths, 1920, 956, 5000, 956).Offset);
        Assert.Equal(0, Carousel.SettleTarget(Starts, Xs, Widths, 1920, 0, -5000, 956).Offset);
    }

    [Fact]
    public void SettleTarget_EmptyStrip_ReturnsZeroAndMinusOne()
    {
        var (o, f) = Carousel.SettleTarget([], [], [], 1920, 300, 3000, 0);
        Assert.Equal(0, o);
        Assert.Equal(-1, f);
    }

    [Fact]
    public void SettleTarget_EverythingFits_ReturnsZero()
    {
        var (o, f) = Carousel.SettleTarget([0, 0], [8, 964], [948, 948], 1920, 50, 3000, 0);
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

    private static readonly int[] FiveStarts = [0, 637, 1273, 1273, 1273];
    private static readonly int[] FiveXs = [8, 645, 1282, 1919, 2556];
    private static readonly int[] FiveWidths = [629, 629, 629, 629, 629];

    [Fact]
    public void FocusIndex_TrailingClampedColumns_UsesTrueX()
    {
        var (o, f) = Carousel.SettleTarget(FiveStarts, FiveXs, FiveWidths, 1920, 1273, 0, 1273);
        Assert.Equal(1273, o);
        Assert.Equal(3, f);
    }

    [Fact]
    public void FocusIndex_MidStrip()
    {
        var (o, f) = Carousel.SettleTarget(FiveStarts, FiveXs, FiveWidths, 1920, 637, 0, 1273);
        Assert.Equal(637, o);
        Assert.Equal(2, f);
    }

    [Fact]
    public void FocusIndex_ThreeHalvesAtZero_TieGoesToLowerIndex() =>
        Assert.Equal(0, Carousel.SettleTarget(Starts, Xs, Widths, 1920, 0, 0, 956).FocusIndex);

    [Fact]
    public void Clamp_NaN_IsZero() => Assert.Equal(0, Carousel.Clamp(double.NaN, 500));

    private static readonly Rect Work = new(0, 0, 1920, 1080);
    private static readonly LayoutSettings Gap8 = new(8, 12);

    /// <summary>Settles a strip of these widths at <paramref name="offset"/> (no flick), then lays it out normally at that focus.</summary>
    private static (double Target, int Focus, int ScrollAfterCompute) SettleAndCompute(double offset, params double[] widths)
    {
        var strip = new Strip();
        for (int i = 0; i < widths.Length; i++) strip.Append(new Column(i + 1, widths[i]), focus: i == 0);
        var px = strip.Columns.Select(c => WidthSteps.ColumnPixelWidth(c.Width, Work.Width, Gap8.Gap)).ToList();
        var (target, focus) = Carousel.SettleTarget(Layout.ColumnStarts(strip, Work, Gap8), Layout.ColumnXs(strip, Work, Gap8),
            px, Work.Width, offset, 0, Layout.MaxScroll(strip, Work, Gap8), Gap8.Gap);
        strip.ScrollOffset = (int)target;
        strip.Focus(strip.Columns[focus].Hwnd);
        Layout.Compute(strip, Work, Gap8);
        return (target, focus, strip.ScrollOffset);
    }

    [Fact]
    public void Focus_OnlyAmongFullyVisible_EndOfStripStaysReachable()
    {
        // [1.0, 1/3]: widths 1904 / 629, MaxScroll 637. At 637 column 0's center is as near the screen center as
        // column 1's, but only column 1 is fully visible; focusing column 0 would snap the strip back to 0.
        var (target, focus, after) = SettleAndCompute(637, 1.0, 1.0 / 3);
        Assert.Equal(637, target);
        Assert.Equal(1, focus);
        Assert.Equal(637, after);
    }

    [Fact]
    public void Focus_OnlyAmongFullyVisible_NoJumpPastNarrowColumn()
    {
        // [1.0, 1/3, 1.0]: settling on the 1/3 column (start 1912) must focus it, not the partly visible column 2.
        var (target, focus, after) = SettleAndCompute(1912, 1.0, 1.0 / 3, 1.0);
        Assert.Equal(1912, target);
        Assert.Equal(1, focus);
        Assert.Equal(1912, after);
    }

    [Fact]
    public void Focus_NoneFullyVisible_FallsBackToNearestCenter()
    {
        // One column wider than the work area: never fully visible, still focused.
        var (_, f) = Carousel.SettleTarget([0, 1000], [8, 3016], [3000, 1000], 1920, 0, 0, 2104, 8);
        Assert.Equal(0, f);
    }
}
