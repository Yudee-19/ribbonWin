using RibbonWin.Core;
using Xunit;

namespace RibbonWin.Core.Tests;

/// <summary>
/// Where a column past a shared monitor edge is parked: on no monitor, and nearer its own monitor than any other,
/// so MonitorFromWindow (and so the DPI) stays its own.
/// </summary>
public class ParkingTests
{
    private const int Gap = 8, Height = 1024, Half = 948, Full = 1904;

    private static Parking For(Rect monitor, params Rect[] all) => new(monitor, all, Gap, Parking.DefaultFrameAllowance);

    private static Rect WorkOf(Rect monitor) => monitor with { Height = monitor.Height - 40 };

    /// <summary>
    /// Independent oracle for MonitorFromRect(NEAREST) on the window's outer rect (visible + a 7 px invisible border
    /// on the left, right and bottom, as at 100 % DPI): the largest intersection, else the nearest by Euclidean
    /// distance. Null when two monitors tie.
    /// </summary>
    private static Rect? Nearest(Rect visible, Rect[] all)
    {
        var outer = new Rect(visible.X - 7, visible.Y, visible.Width + 14, visible.Height + 7);
        Rect? best = null;
        long bestArea = 0;
        foreach (var m in all)
        {
            long w = Math.Max(0, Math.Min(outer.Right, m.Right) - Math.Max(outer.X, m.X));
            long h = Math.Max(0, Math.Min(outer.Bottom, m.Bottom) - Math.Max(outer.Y, m.Y));
            if (w * h > bestArea) (best, bestArea) = (m, w * h);
        }
        if (best is not null) return best;

        long bestDist = long.MaxValue;
        bool tie = false;
        foreach (var m in all)
        {
            long dx = Math.Max(0, Math.Max(m.X - outer.Right, outer.X - m.Right));
            long dy = Math.Max(0, Math.Max(m.Y - outer.Bottom, outer.Y - m.Bottom));
            long d = dx * dx + dy * dy;
            if (d < bestDist) (best, bestDist, tie) = (m, d, false);
            else if (d == bestDist) tie = true;
        }
        return tie ? null : best;
    }

    private static void AssertParkedOnOwn(Rect parked, Rect own, Rect[] all)
    {
        Assert.All(all, m => Assert.False(Geometry.Intersects(parked, m), $"{parked} overlaps monitor {m}"));
        Assert.Equal(own, Nearest(parked, all));
    }

    // Laptop 1920x1080 with a monitor of the same size to its right.
    private static readonly Rect A = new(0, 0, 1920, 1080);
    private static readonly Rect RightOfA = new(1920, 0, 1920, 1080);
    private static readonly Rect LeftOfA = new(-1920, 0, 1920, 1080);

    [Fact]
    public void EqualHeights_HalfColumn_ParkedAtFarSideJustBelowOwnMonitor()
    {
        Rect[] all = [A, RightOfA];
        // A's right edge is shared: columns past it go to A's left side.
        var onA = For(A, all).Find(pastLeftEdge: false, Half, Height, WorkOf(A));
        Assert.Equal(new Rect(8, 1088, Half, Height), onA);
        AssertParkedOnOwn(onA!.Value, A, all);

        // The right monitor's left edge is shared: columns past it go to its right side.
        var onB = For(RightOfA, all).Find(pastLeftEdge: true, Half, Height, WorkOf(RightOfA));
        Assert.Equal(new Rect(3840 - 8 - Half, 1088, Half, Height), onB);
        AssertParkedOnOwn(onB!.Value, RightOfA, all);
    }

    [Fact]
    public void EqualHeights_FullWidthColumn_FlushToFarBoundAndOnePixelBelow()
    {
        Rect[] all = [A, RightOfA];
        // With the gap the column (plus its invisible border) would reach the neighbor: flush to A's left bound,
        // and only 1 px below A so A stays strictly nearer than the neighbor 8+ px to the right.
        var p = For(A, all).Find(pastLeftEdge: false, Full, Height, WorkOf(A));
        Assert.Equal(new Rect(0, 1081, Full, Height), p);
        AssertParkedOnOwn(p!.Value, A, all);
    }

    [Fact]
    public void TallerMonitorOnTheRight_LaptopColumnsStayNearestTheLaptop()
    {
        var laptop = A;
        var external = new Rect(1920, 0, 2560, 1440);
        Rect[] all = [laptop, external];

        // The case that used to fail: parked below the virtual screen next to the external, 8 px from it.
        foreach (int w in new[] { Half, Full })
        {
            var p = For(laptop, all).Find(pastLeftEdge: false, w, Height, WorkOf(laptop));
            Assert.NotNull(p);
            Assert.True(p!.Value.X <= 8, "parked at the laptop's far (left) side");
            AssertParkedOnOwn(p.Value, laptop, all);
        }

        var onExternal = For(external, all).Find(pastLeftEdge: true, 1264, 1384, WorkOf(external));
        Assert.Equal(new Rect(4480 - 8 - 1264, 1448, 1264, 1384), onExternal);
        AssertParkedOnOwn(onExternal!.Value, external, all);
    }

    [Fact]
    public void TallerMonitorOnTheLeft_LaptopColumnsStayNearestTheLaptop()
    {
        var external = new Rect(-2560, 0, 2560, 1440);
        var laptop = A;
        Rect[] all = [external, laptop];

        var half = For(laptop, all).Find(pastLeftEdge: true, Half, Height, WorkOf(laptop));
        Assert.Equal(new Rect(1920 - 8 - Half, 1088, Half, Height), half);
        AssertParkedOnOwn(half!.Value, laptop, all);

        var full = For(laptop, all).Find(pastLeftEdge: true, Full, Height, WorkOf(laptop));
        Assert.Equal(new Rect(16, 1081, Full, Height), full);
        AssertParkedOnOwn(full!.Value, laptop, all);

        var onExternal = For(external, all).Find(pastLeftEdge: false, 1264, 1384, WorkOf(external));
        Assert.Equal(new Rect(-2560 + 8, 1448, 1264, 1384), onExternal);
        AssertParkedOnOwn(onExternal!.Value, external, all);
    }

    [Fact]
    public void MonitorStackedBelow_ParkedAboveInstead()
    {
        var below = new Rect(0, 1080, 1920, 1080);
        Rect[] all = [A, RightOfA, below];

        var p = For(A, all).Find(pastLeftEdge: false, Half, Height, WorkOf(A));
        Assert.Equal(new Rect(8, -8 - Height, Half, Height), p);
        AssertParkedOnOwn(p!.Value, A, all);

        var full = For(A, all).Find(pastLeftEdge: false, Full, Height, WorkOf(A));
        Assert.NotNull(full);
        Assert.True(full!.Value.Bottom <= 0, "above A, never on the monitor below");
        AssertParkedOnOwn(full.Value, A, all);
    }

    [Fact]
    public void ThreeInARow_MiddleMonitor_HalfColumnCenteredBelowIt()
    {
        Rect[] all = [LeftOfA, A, RightOfA];
        // Both edges are shared, so either far side is next to a neighbor: centered is the spot nearest A.
        foreach (bool pastLeft in new[] { true, false })
        {
            var p = For(A, all).Find(pastLeft, Half, Height, WorkOf(A));
            Assert.Equal(new Rect((1920 - Half) / 2, 1088, Half, Height), p);
            AssertParkedOnOwn(p!.Value, A, all);
        }
    }

    [Fact]
    public void ThreeInARow_MiddleMonitor_FullWidthColumn_HasNoSafeSpot()
    {
        // 8 px from each neighbor wherever it goes: no spot is provably nearer A.
        Rect[] all = [LeftOfA, A, RightOfA];
        Assert.Null(For(A, all).Find(pastLeftEdge: true, Full, Height, WorkOf(A)));
    }

    [Fact]
    public void ColumnWiderThanItsMonitor_HasNoSafeSpot()
    {
        Rect[] all = [A, RightOfA];
        Assert.Null(For(A, all).Find(pastLeftEdge: false, 2000, Height, WorkOf(A)));
    }

    [Fact]
    public void SingleMonitor_AnyColumnFits()
    {
        Assert.Equal(new Rect(8, 1088, Full, Height), For(A, A).Find(false, Full, Height, WorkOf(A)));
    }
}
