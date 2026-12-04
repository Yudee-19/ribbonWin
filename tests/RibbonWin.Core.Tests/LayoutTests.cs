using RibbonWin.Core;
using Xunit;

namespace RibbonWin.Core.Tests;

public class LayoutTests
{
    private static readonly Rect Work = new(0, 0, 1920, 1040);
    private static readonly LayoutSettings S = new(8, 12);

    private static Strip Make(params (nint h, double w, bool focus)[] cols)
    {
        var s = new Strip();
        foreach (var (h, w, f) in cols) s.Append(new Column(h, w), f);
        return s;
    }

    [Fact]
    public void TwoHalves_FillScreen()
    {
        var strip = Make((1, .5, true), (2, .5, false));
        var p = Layout.Compute(strip, Work, S);
        Assert.Equal(new Rect(8, 8, 948, 1024), p[0].Rect);
        Assert.Equal(new Rect(964, 8, 948, 1024), p[1].Rect);
        Assert.Equal(1, p[0].Hwnd);
        Assert.Equal(0, strip.ScrollOffset);
    }

    [Fact]
    public void FocusMovesRight_ScrollsMinimally()
    {
        var strip = Make((1, .5, false), (2, .5, false), (3, .5, true));
        var p = Layout.Compute(strip, Work, S);
        Assert.Equal(956, strip.ScrollOffset);
        Assert.Equal(1912, p[2].Rect.Right);
    }

    [Fact]
    public void FocusBackLeft_ScrollsMinimally()
    {
        var strip = Make((1, .5, false), (2, .5, false), (3, .5, true));
        Layout.Compute(strip, Work, S);
        strip.Focus(1);
        Layout.Compute(strip, Work, S);
        Assert.Equal(0, strip.ScrollOffset);
    }

    [Fact]
    public void FocusMiddleAlreadyVisible_DoesNotScroll()
    {
        var strip = Make((1, .5, false), (2, .5, true), (3, .5, false));
        strip.ScrollOffset = 956;
        Layout.Compute(strip, Work, S);
        Assert.Equal(956, strip.ScrollOffset);
    }

    [Fact]
    public void OffscreenColumns_ClampedToSliver()
    {
        var strip = Make((1, 1, false), (2, 1, false), (3, 1, true));
        var p = Layout.Compute(strip, Work, S);
        Assert.Equal(-1892, p[0].Rect.X);
        Assert.Equal(-1892, p[1].Rect.X);
    }

    [Fact]
    public void OffscreenRight_ClampedToSliver()
    {
        var strip = Make((1, 1, true), (2, 1, false), (3, 1, false));
        var p = Layout.Compute(strip, Work, S);
        Assert.Equal(1908, p[1].Rect.X);
        Assert.Equal(1908, p[2].Rect.X);
    }

    [Fact]
    public void NonZeroWorkAreaOrigin()
    {
        var strip = Make((1, .5, true));
        var p = Layout.Compute(strip, new Rect(1920, 0, 2560, 1400), S);
        Assert.Equal(1928, p[0].Rect.X);
    }

    [Fact]
    public void EmptyStrip_ReturnsNothing()
    {
        var strip = new Strip();
        Assert.Empty(Layout.Compute(strip, Work, S));
        Assert.Equal(0, strip.ScrollOffset);
    }

    [Fact]
    public void DropIndex_PicksColumnUnderCenter()
    {
        var strip = Make((1, .5, true), (2, .5, false), (3, .5, false));
        Assert.Equal(0, Layout.DropIndex(strip, Work, S, 100));
        Assert.Equal(1, Layout.DropIndex(strip, Work, S, 1000));
        Assert.Equal(2, Layout.DropIndex(strip, Work, S, 5000));
    }
}
