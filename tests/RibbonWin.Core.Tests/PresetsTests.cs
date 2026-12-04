using RibbonWin.Core;
using Xunit;

namespace RibbonWin.Core.Tests;

public class PresetsTests
{
    private static readonly Rect Area = new(0, 0, 1920, 1040);

    [Fact]
    public void CellRects_Four()
    {
        var r = Presets.CellRects(LayoutShape.Four, Area, 8);
        Assert.Equal([new Rect(8, 8, 948, 508), new Rect(964, 8, 948, 508),
                      new Rect(8, 524, 948, 508), new Rect(964, 524, 948, 508)], r);
    }

    [Fact]
    public void CellRects_StackLeft_Order()
    {
        var r = Presets.CellRects(LayoutShape.StackLeft, Area, 8);
        Assert.Equal(3, r.Count);
        Assert.Equal(new Rect(8, 8, 948, 508), r[0]);      // left top
        Assert.Equal(new Rect(8, 524, 948, 508), r[1]);    // left bottom
        Assert.Equal(new Rect(964, 8, 948, 1024), r[2]);   // right, full height
        var right = Presets.CellRects(LayoutShape.StackRight, Area, 8);
        Assert.Equal(new Rect(8, 8, 948, 1024), right[0]);
        Assert.Equal(new Rect(964, 8, 948, 508), right[1]);
        Assert.Equal(new Rect(964, 524, 948, 508), right[2]);
    }

    [Fact]
    public void CellRects_Five_TopThreeBottomTwo()
    {
        var r = Presets.CellRects(LayoutShape.Five, Area, 8);
        Assert.Equal(5, r.Count);
        Assert.All(r.Take(3), c => Assert.Equal(8, c.Y));
        Assert.All(r.Skip(3), c => Assert.Equal(524, c.Y));
        Assert.All(r, c => Assert.Equal(508, c.Height));
        Assert.True(Math.Abs(r[0].Width - r[1].Width) <= 1 && Math.Abs(r[1].Width - r[2].Width) <= 1);
        Assert.Equal(8, r[3].X);
        Assert.Equal(1912, r[4].Right);
        Assert.Equal(8, r[0].X);
        Assert.Equal(1912, r[2].Right);
        Assert.True(Math.Abs(r[3].Width - r[4].Width) <= 1);
    }

    [Fact]
    public void CellRects_Six()
    {
        var r = Presets.CellRects(LayoutShape.Six, Area, 8);
        Assert.Equal(6, r.Count);
        Assert.All(r.Take(3), c => Assert.Equal(8, c.Y));
        Assert.All(r.Skip(3), c => Assert.Equal(524, c.Y));
        Assert.Equal(8, r[0].X);
        Assert.Equal(1912, r[5].Right);
        Assert.Equal(r[0].X, r[3].X);
    }

    [Fact]
    public void FitFor_Counts()
    {
        Assert.Equal(LayoutShape.Four, Presets.FitFor(LayoutShape.Four, 4));
        Assert.Equal(LayoutShape.Four, Presets.FitFor(LayoutShape.Four, 9));
        Assert.Equal(LayoutShape.Full, Presets.FitFor(LayoutShape.Six, 1));
        Assert.Equal(LayoutShape.Two, Presets.FitFor(LayoutShape.Six, 2));
        Assert.Equal(LayoutShape.StackLeft, Presets.FitFor(LayoutShape.Six, 3));
        Assert.Equal(LayoutShape.Four, Presets.FitFor(LayoutShape.Six, 4));
        Assert.Equal(LayoutShape.Five, Presets.FitFor(LayoutShape.Six, 5));
        Assert.Equal(LayoutShape.StackRight, Presets.FitFor(LayoutShape.StackRight, 3));
    }

    [Fact]
    public void UpDownNeighbors_Four()
    {
        Assert.Equal([-1, 2], Presets.UpDownNeighbors(LayoutShape.Four, 0));
        Assert.Equal([-1, 3], Presets.UpDownNeighbors(LayoutShape.Four, 1));
        Assert.Equal([0, -1], Presets.UpDownNeighbors(LayoutShape.Four, 2));
        Assert.Equal([1, -1], Presets.UpDownNeighbors(LayoutShape.Four, 3));
        Assert.Equal([-1, 1], Presets.UpDownNeighbors(LayoutShape.StackLeft, 0));
        Assert.Equal([-1, -1], Presets.UpDownNeighbors(LayoutShape.StackLeft, 2));
    }
}
