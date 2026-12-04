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
    // ---- Shared edges (another monitor beside this one): no sliver, columns past the edge are parked ----

    private static readonly StripEdges LeftShared = new(LeftShared: true, RightShared: false, ParkY: 2000);
    private static readonly StripEdges RightShared = new(LeftShared: false, RightShared: true, ParkY: 2000);
    private static readonly StripEdges BothShared = new(LeftShared: true, RightShared: true, ParkY: 2000);

    [Fact]
    public void SharedLeftEdge_OffscreenColumnsParkedBelowInsideOwnMonitor()
    {
        var strip = Make((1, 1, false), (2, 1, false), (3, 1, true));
        var p = Layout.Compute(strip, Work, S, LeftShared);
        Assert.Equal(new Rect(8, 2000, 1904, 1024), p[0].Rect);
        Assert.Equal(new Rect(8, 2000, 1904, 1024), p[1].Rect);
        Assert.Equal(new Rect(8, 8, 1904, 1024), p[2].Rect);
    }

    [Fact]
    public void SharedRightEdge_OffscreenColumnsParkedBelowInsideOwnMonitor()
    {
        var strip = Make((1, .5, true), (2, .5, false), (3, .5, false));
        var p = Layout.Compute(strip, Work, S, RightShared);
        Assert.Equal(new Rect(8, 8, 948, 1024), p[0].Rect);
        Assert.Equal(new Rect(964, 8, 948, 1024), p[1].Rect);
        Assert.Equal(new Rect(964, 2000, 948, 1024), p[2].Rect);
    }

    [Fact]
    public void SharedEdges_PartlyVisibleColumnsCrossingThemAreParked()
    {
        var strip = Make((1, .5, false), (2, .5, true), (3, .5, false));
        strip.ScrollOffset = 400;
        var p = Layout.Compute(strip, Work, S, BothShared);
        Assert.Equal(400, strip.ScrollOffset);
        Assert.Equal(new Rect(8, 2000, 948, 1024), p[0].Rect);
        Assert.Equal(new Rect(564, 8, 948, 1024), p[1].Rect);
        Assert.Equal(new Rect(964, 2000, 948, 1024), p[2].Rect);
    }

    [Fact]
    public void FreeEdges_PartlyVisibleColumnsStayAtTheirStripPosition()
    {
        var strip = Make((1, .5, false), (2, .5, true), (3, .5, false));
        strip.ScrollOffset = 400;
        var p = Layout.Compute(strip, Work, S, StripEdges.Free);
        Assert.Equal(new Rect(-392, 8, 948, 1024), p[0].Rect);
        Assert.Equal(new Rect(1520, 8, 948, 1024), p[2].Rect);
    }

    [Fact]
    public void SharedLeftFreeRight_ParksLeftAndKeepsRightSliver()
    {
        var strip = Make((1, 1, false), (2, 1, true), (3, 1, false));
        var p = Layout.Compute(strip, Work, S, LeftShared);
        Assert.Equal(new Rect(8, 2000, 1904, 1024), p[0].Rect);
        Assert.Equal(new Rect(8, 8, 1904, 1024), p[1].Rect);
        Assert.Equal(new Rect(1908, 8, 1904, 1024), p[2].Rect);
    }

    [Fact]
    public void SharedRightFreeLeft_ParksRightAndKeepsLeftSliver()
    {
        var strip = Make((1, 1, false), (2, 1, true), (3, 1, false));
        var p = Layout.Compute(strip, Work, S, RightShared);
        Assert.Equal(new Rect(-1892, 8, 1904, 1024), p[0].Rect);
        Assert.Equal(new Rect(8, 2000, 1904, 1024), p[2].Rect);
    }

    [Fact]
    public void SharedEdge_NonZeroWorkAreaOrigin_ParksInsideThatMonitor()
    {
        var strip = Make((1, 1, false), (2, 1, true));
        var work = new Rect(1920, 0, 2560, 1400);
        var p = Layout.Compute(strip, work, S, LeftShared);
        Assert.Equal(new Rect(1928, 2000, 2544, 1384), p[0].Rect);
    }

    // ---- StripEdges.For: which edges border another monitor, and where to park ----

    private static readonly Rect A = new(0, 0, 1920, 1080);

    [Fact]
    public void Edges_SingleMonitor_BothFree_ParkBelowIt()
    {
        Assert.Equal(new StripEdges(false, false, 1088), StripEdges.For(A, [A], 8));
    }

    [Fact]
    public void Edges_SideBySide_TouchingEdgesShared_ParkBelowVirtualScreen()
    {
        var b = new Rect(1920, -200, 2560, 1440);
        Assert.Equal(new StripEdges(false, true, 1248), StripEdges.For(A, [A, b], 8));
        Assert.Equal(new StripEdges(true, false, 1248), StripEdges.For(b, [A, b], 8));
    }

    [Fact]
    public void Edges_MonitorBesideWithAGap_StillShared()
    {
        var b = new Rect(2000, 0, 1920, 1080);
        Assert.True(StripEdges.For(A, [A, b], 8).RightShared);
        Assert.True(StripEdges.For(b, [A, b], 8).LeftShared);
    }

    [Fact]
    public void Edges_StackedVertically_NotShared()
    {
        var below = new Rect(0, 1080, 1920, 1080);
        Assert.Equal(new StripEdges(false, false, 2168), StripEdges.For(A, [A, below], 8));
    }

    [Fact]
    public void Edges_DiagonalCornerTouch_NotShared()
    {
        var diag = new Rect(1920, 1080, 1920, 1080);
        var e = StripEdges.For(A, [A, diag], 8);
        Assert.False(e.LeftShared);
        Assert.False(e.RightShared);
    }

    [Fact]
    public void Edges_ThreeInARow_MiddleSharesBoth()
    {
        var left = new Rect(-1920, 0, 1920, 1080);
        var right = new Rect(1920, 0, 1920, 1080);
        var e = StripEdges.For(A, [left, A, right], 8);
        Assert.True(e.LeftShared);
        Assert.True(e.RightShared);
    }

    // ---- NeedingMove: skip windows already in place and hung windows ----

    [Fact]
    public void NeedingMove_SkipsWindowsAlreadyThereAndHungWindows()
    {
        var placements = new[]
        {
            new WindowPlacement(1, new Rect(8, 8, 100, 100)),   // already there
            new WindowPlacement(2, new Rect(116, 8, 100, 100)), // elsewhere: moves
            new WindowPlacement(3, new Rect(224, 8, 100, 100)), // hung: skipped
        };
        var current = new Dictionary<nint, Rect>
        {
            [1] = new(8, 8, 100, 100), [2] = new(0, 0, 50, 50), [3] = new(0, 0, 50, 50),
        };
        var result = Layout.NeedingMove(placements, h => current[h], h => h == 3);
        Assert.Equal([placements[1]], result);
    }
}
