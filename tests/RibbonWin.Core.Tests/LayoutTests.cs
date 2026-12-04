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
    // Parked = out of sight, on the far side of the own monitor (away from the shared edge), nearest the own
    // monitor (see ParkingTests for the spot itself).

    private static readonly Rect A = new(0, 0, 1920, 1080);
    private static readonly Rect LeftOfA = new(-1920, 0, 1920, 1080);
    private static readonly Rect RightOfA = new(1920, 0, 1920, 1080);
    private static readonly StripEdges LeftShared = StripEdges.For(A, [LeftOfA, A], 8);
    private static readonly StripEdges RightShared = StripEdges.For(A, [A, RightOfA], 8);
    private static readonly StripEdges BothShared = StripEdges.For(A, [LeftOfA, A, RightOfA], 8);

    [Fact]
    public void SharedLeftEdge_OffscreenColumnsParkedAtFarRightSideBelowOwnMonitor()
    {
        var strip = Make((1, 1, false), (2, 1, false), (3, 1, true));
        var p = Layout.Compute(strip, Work, S, LeftShared);
        // Full width: flush to A's right bound and 1 px below A, so the left neighbor is never nearer.
        Assert.Equal(new WindowPlacement(1, new Rect(16, 1081, 1904, 1024), Parked: true), p[0]);
        Assert.Equal(new WindowPlacement(2, new Rect(16, 1081, 1904, 1024), Parked: true), p[1]);
        Assert.Equal(new WindowPlacement(3, new Rect(8, 8, 1904, 1024)), p[2]);
    }

    [Fact]
    public void SharedRightEdge_OffscreenColumnsParkedAtFarLeftSideBelowOwnMonitor()
    {
        var strip = Make((1, .5, true), (2, .5, false), (3, .5, false));
        var p = Layout.Compute(strip, Work, S, RightShared);
        Assert.Equal(new Rect(8, 8, 948, 1024), p[0].Rect);
        Assert.Equal(new Rect(964, 8, 948, 1024), p[1].Rect);
        Assert.False(p[1].Parked);
        Assert.Equal(new WindowPlacement(3, new Rect(8, 1088, 948, 1024), Parked: true), p[2]);
    }

    [Fact]
    public void SharedEdges_PartlyVisibleColumnsCrossingThemAreParked()
    {
        var strip = Make((1, .5, false), (2, .5, true), (3, .5, false));
        strip.ScrollOffset = 400;
        var p = Layout.Compute(strip, Work, S, BothShared);
        Assert.Equal(400, strip.ScrollOffset);
        // Middle of three: both far sides border a neighbor, so the safe spot is centered below A.
        Assert.Equal(new WindowPlacement(1, new Rect(486, 1088, 948, 1024), Parked: true), p[0]);
        Assert.Equal(new WindowPlacement(2, new Rect(564, 8, 948, 1024)), p[1]);
        Assert.Equal(new WindowPlacement(3, new Rect(486, 1088, 948, 1024), Parked: true), p[2]);
    }

    [Fact]
    public void FreeEdges_PartlyVisibleColumnsStayAtTheirStripPosition()
    {
        var strip = Make((1, .5, false), (2, .5, true), (3, .5, false));
        strip.ScrollOffset = 400;
        var p = Layout.Compute(strip, Work, S, StripEdges.Free);
        Assert.Equal(new Rect(-392, 8, 948, 1024), p[0].Rect);
        Assert.Equal(new Rect(1520, 8, 948, 1024), p[2].Rect);
        Assert.DoesNotContain(p, x => x.Parked);
    }

    [Fact]
    public void SharedLeftFreeRight_ParksLeftAndKeepsRightSliver()
    {
        var strip = Make((1, 1, false), (2, 1, true), (3, 1, false));
        var p = Layout.Compute(strip, Work, S, LeftShared);
        Assert.Equal(new WindowPlacement(1, new Rect(16, 1081, 1904, 1024), Parked: true), p[0]);
        Assert.Equal(new Rect(8, 8, 1904, 1024), p[1].Rect);
        Assert.Equal(new WindowPlacement(3, new Rect(1908, 8, 1904, 1024)), p[2]);
    }

    [Fact]
    public void SharedRightFreeLeft_ParksRightAndKeepsLeftSliver()
    {
        var strip = Make((1, 1, false), (2, 1, true), (3, 1, false));
        var p = Layout.Compute(strip, Work, S, RightShared);
        Assert.Equal(new WindowPlacement(1, new Rect(-1892, 8, 1904, 1024)), p[0]);
        Assert.Equal(new WindowPlacement(3, new Rect(0, 1081, 1904, 1024), Parked: true), p[2]);
    }

    [Fact]
    public void SharedEdge_NonZeroWorkAreaOrigin_ParksInsideThatMonitor()
    {
        var strip = Make((1, 1, false), (2, 1, true));
        var monitor = new Rect(1920, 0, 2560, 1440);
        var work = new Rect(1920, 0, 2560, 1400);
        var p = Layout.Compute(strip, work, S, StripEdges.For(monitor, [A, monitor], 8));
        Assert.Equal(new WindowPlacement(1, new Rect(1928, 1448, 2544, 1384), Parked: true), p[0]);
    }

    [Fact]
    public void SharedEdge_NoSafeParkingSpot_FallsBackToTheSliverAtThatEdge()
    {
        // Middle of three, full-width columns: no spot is provably nearer A than its neighbors, so the column
        // keeps the old sliver at that edge (never stranded). It is still marked parked, so its own moves and
        // rescale are never taken for the user's.
        var strip = Make((1, 1, false), (2, 1, true), (3, 1, false));
        var p = Layout.Compute(strip, Work, S, BothShared);
        Assert.Equal(new WindowPlacement(1, new Rect(-1892, 8, 1904, 1024), Parked: true), p[0]);
        Assert.Equal(new WindowPlacement(2, new Rect(8, 8, 1904, 1024)), p[1]);
        Assert.Equal(new WindowPlacement(3, new Rect(1908, 8, 1904, 1024), Parked: true), p[2]);
    }

    // ---- StripEdges.For: which edges border another monitor ----

    [Fact]
    public void Edges_SingleMonitor_BothFree()
    {
        var e = StripEdges.For(A, [A], 8);
        Assert.False(e.LeftShared);
        Assert.False(e.RightShared);
    }

    [Fact]
    public void Edges_SideBySide_TouchingEdgesShared()
    {
        var b = new Rect(1920, -200, 2560, 1440);
        var ea = StripEdges.For(A, [A, b], 8);
        var eb = StripEdges.For(b, [A, b], 8);
        Assert.Equal((false, true), (ea.LeftShared, ea.RightShared));
        Assert.Equal((true, false), (eb.LeftShared, eb.RightShared));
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
        var e = StripEdges.For(A, [A, below], 8);
        Assert.False(e.LeftShared);
        Assert.False(e.RightShared);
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
        var e = StripEdges.For(A, [LeftOfA, A, RightOfA], 8);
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

    [Fact]
    public void ComputeAt_MatchesCompute_AtSameOffset()
    {
        var strip = Make((1, .5, false), (2, .5, false), (3, .5, true));
        var expected = Layout.Compute(strip, Work, S);
        var actual = Layout.ComputeAt(strip, Work, S, null, strip.ScrollOffset);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void ComputeAt_ClampsOffset()
    {
        var strip = Make((1, .5, true), (2, .5, false), (3, .5, false));
        var max = Layout.ComputeAt(strip, Work, S, null, 956);
        Assert.Equal(max, Layout.ComputeAt(strip, Work, S, null, 5000));
        Assert.Equal(Layout.ComputeAt(strip, Work, S, null, 0), Layout.ComputeAt(strip, Work, S, null, -50));
    }

    [Fact]
    public void ComputeAt_DoesNotChangeScrollOffset()
    {
        var strip = Make((1, .5, true), (2, .5, false), (3, .5, false));
        strip.ScrollOffset = 123;
        Layout.ComputeAt(strip, Work, S, null, 500);
        Assert.Equal(123, strip.ScrollOffset);
    }

    [Fact]
    public void MaxScroll_ThreeHalves_Is956() =>
        Assert.Equal(956, Layout.MaxScroll(Make((1, .5, true), (2, .5, false), (3, .5, false)), Work, S));

    [Fact]
    public void ColumnStarts_ThreeHalves_Are_0_956_956() =>
        Assert.Equal(new[] { 0, 956, 956 },
            Layout.ColumnStarts(Make((1, .5, true), (2, .5, false), (3, .5, false)), Work, S));

    [Fact]
    public void ColumnXs_ThreeHalves_AreTrueStripX() =>
        Assert.Equal(new[] { 8, 964, 1920 },
            Layout.ColumnXs(Make((1, .5, true), (2, .5, false), (3, .5, false)), Work, S));

    [Fact]
    public void ComputeAt_NaN_TreatedAsZero()
    {
        var strip = Make((1, .5, true), (2, .5, false), (3, .5, false));
        Assert.Equal(Layout.ComputeAt(strip, Work, S, null, 0), Layout.ComputeAt(strip, Work, S, null, double.NaN));
    }

    // ---- Stacks: geometry per group (the group's first column width), windows split the height ----

    /// <summary>Halves 1..n, focus on <paramref name="focus"/>, then each of <paramref name="stack"/> stacked into its left.</summary>
    private static Strip Stacked(int count, nint focus, params nint[] stack)
    {
        var s = new Strip();
        for (int i = 1; i <= count; i++) s.Append(new Column(i, .5), focus: false);
        foreach (var h in stack) s.StackIntoLeft(h);
        s.Focus(focus);
        return s;
    }

    private static Rect RectOf(IReadOnlyList<WindowPlacement> p, nint h) => p.Single(x => x.Hwnd == h).Rect;

    [Fact]
    public void Stack_TwoHalves_SplitsHeightOfFirstGroup()
    {
        var strip = Stacked(3, 1, 2); // [1* 2] [3]
        var p = Layout.Compute(strip, Work, S);
        Assert.Equal(3, p.Count);
        Assert.Equal(new Rect(8, 8, 948, 508), RectOf(p, 1));   // (1040 - 16 - 8) / 2 = 508
        Assert.Equal(new Rect(8, 524, 948, 508), RectOf(p, 2));
        Assert.Equal(new Rect(964, 8, 948, 1024), RectOf(p, 3));
        Assert.Equal(0, strip.ScrollOffset);
    }

    [Fact]
    public void Stack_OfThree_LastAbsorbsRounding()
    {
        var strip = Stacked(3, 1, 2, 3); // [1* 2 3]: (1040 - 16 - 16) / 3 = 336
        var p = Layout.Compute(strip, Work, S);
        Assert.Equal(new Rect(8, 8, 948, 336), RectOf(p, 1));
        Assert.Equal(new Rect(8, 352, 948, 336), RectOf(p, 2));
        Assert.Equal(new Rect(8, 696, 948, 336), RectOf(p, 3));
        Assert.Equal(1032, RectOf(p, 3).Bottom);

        var odd = Layout.Compute(strip, new Rect(0, 0, 1920, 1041), S);
        Assert.Equal(new Rect(8, 696, 948, 337), RectOf(odd, 3)); // 1009 = 3 * 336 + 1
    }

    [Fact]
    public void Stack_FocusInStack_ScrollsToItsGroup()
    {
        var strip = Stacked(4, 4, 4); // [1] [2] [3 4*]
        var p = Layout.Compute(strip, Work, S);
        Assert.Equal(956, strip.ScrollOffset);
        Assert.Equal(new Rect(964, 524, 948, 508), RectOf(p, 4));
        Assert.Equal(new Rect(964, 8, 948, 508), RectOf(p, 3));
    }

    [Fact]
    public void ComputeAt_WithStacks_MatchesCompute()
    {
        var strip = Stacked(4, 4, 2); // [1 2] [3] [4*]
        var expected = Layout.Compute(strip, Work, S);
        Assert.Equal(956, strip.ScrollOffset);
        Assert.Equal(expected, Layout.ComputeAt(strip, Work, S, null, strip.ScrollOffset));
    }

    [Fact]
    public void MaxScroll_CountsGroupsNotWindows()
    {
        Assert.Equal(0, Layout.MaxScroll(Stacked(3, 1, 2), Work, S));
        Assert.Equal(956, Layout.MaxScroll(Stacked(4, 1, 2), Work, S));
    }

    [Fact]
    public void ColumnStarts_PerGroup()
    {
        var strip = Stacked(4, 1, 2); // [1 2] [3] [4]
        Assert.Equal(new[] { 0, 956, 956 }, Layout.ColumnStarts(strip, Work, S));
        Assert.Equal(new[] { 8, 964, 1920 }, Layout.ColumnXs(strip, Work, S));
        Assert.Equal(new[] { 948, 948, 948 }, Layout.ColumnWidths(strip, Work, S));
    }

    [Fact]
    public void DropIndex_PerGroup()
    {
        var strip = Stacked(4, 1, 2); // [1 2] [3] [4]
        Assert.Equal(0, Layout.DropIndex(strip, Work, S, 100));
        Assert.Equal(1, Layout.DropIndex(strip, Work, S, 1000));
        Assert.Equal(2, Layout.DropIndex(strip, Work, S, 5000));
    }

    [Fact]
    public void GroupOf_ReturnsTheGroupsWindows()
    {
        var strip = Stacked(4, 1, 3); // [1] [2 3] [4]
        Assert.Equal(new nint[] { 2, 3 }, Layout.GroupOf(strip, 1).Select(c => c.Hwnd).ToArray());
        Assert.Empty(Layout.GroupOf(strip, 5));
    }

    [Fact]
    public void Stack_UsesGroupsFirstWidth()
    {
        var strip = Stacked(3, 1, 2);
        strip.Columns[2].Width = 1;
        strip.Columns[0].Width = 1; // the whole group
        var p = Layout.Compute(strip, Work, S);
        Assert.Equal(new Rect(8, 8, 1904, 508), RectOf(p, 1));
        Assert.Equal(new Rect(8, 524, 1904, 508), RectOf(p, 2));
    }

    [Fact]
    public void SharedRightEdge_StackPastTheEdge_EachWindowParkedWithItsOwnHeight()
    {
        var strip = Stacked(3, 1, 3); // [1*] [2 3]
        strip.Append(new Column(4, .5), focus: false);
        strip.StackIntoLeft(4);       // [1*] [2 3 4]
        strip.Insert(new Column(5, .5), 1, focus: false); // [1*] [5] [2 3 4]: the stack is past the right edge
        var p = Layout.Compute(strip, Work, S, RightShared);
        Assert.Equal(new WindowPlacement(2, new Rect(8, 1088, 948, 336), Parked: true), p.Single(x => x.Hwnd == 2));
        Assert.Equal(new WindowPlacement(4, new Rect(8, 1088, 948, 336), Parked: true), p.Single(x => x.Hwnd == 4));
        Assert.False(p.Single(x => x.Hwnd == 5).Parked);
    }

    // ---- The parked spot of a temporary layout: where a column past the LEFT edge would go ----

    [Fact]
    public void ParkedSpot_FreeLeftEdge_IsTheLeftSliver()
    {
        var spot = Layout.ParkedSpot(Work, S, null, 948);
        Assert.Equal(new WindowPlacement(7, new Rect(12 - 948, 8, 948, 1024)), spot with { Hwnd = 7 });
    }

    [Fact]
    public void ParkedSpot_SharedLeftEdge_MatchesAColumnParkedPastTheLeftEdge()
    {
        var strip = Make((1, 1, false), (3, 1, true));
        var column = Layout.Compute(strip, Work, S, LeftShared)[0];
        var spot = Layout.ParkedSpot(Work, S, LeftShared, 1904);
        Assert.True(spot.Parked);
        Assert.Equal(column.Rect, spot.Rect);
    }
}
