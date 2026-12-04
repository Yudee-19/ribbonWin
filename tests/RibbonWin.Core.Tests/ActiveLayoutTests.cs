using RibbonWin.Core;
using Xunit;

namespace RibbonWin.Core.Tests;

public class ActiveLayoutTests
{
    private static readonly Rect Work = new(0, 0, 1920, 1040);
    private static readonly Rect Spot = new(-1000, 8, 960, 1024);

    [Fact]
    public void FewerWindowsThanCells_PadsWithEmptyCells()
    {
        var l = new ActiveLayout(LayoutShape.Four, [1, 2, 3], Work);
        Assert.Equal([1, 2, 3, 0], l.CellWindows);
    }

    [Fact]
    public void Placements_CellWindowsInCells_OthersShareTheParkedSpot()
    {
        var l = new ActiveLayout(LayoutShape.Two, [2, 1], Work);
        var p = l.Placements([1, 2, 3, 4], 8, Spot, parked: true);
        var cells = Presets.CellRects(LayoutShape.Two, Work, 8);
        Assert.Equal([new WindowPlacement(1, cells[1]), new WindowPlacement(2, cells[0]),
            new WindowPlacement(3, Spot, true), new WindowPlacement(4, Spot, true)], p);
    }

    [Fact]
    public void Placements_CellWindowNoLongerInStrip_LeavesItsCellEmpty()
    {
        var l = new ActiveLayout(LayoutShape.Two, [1, 2], Work);
        var p = l.Placements([2], 8, Spot, parked: false);
        Assert.Equal([new WindowPlacement(2, Presets.CellRects(LayoutShape.Two, Work, 8)[1])], p);
    }

    [Fact]
    public void Vacate_EmptiesTheCell_OthersDontMove_AndStartsTheGrace()
    {
        var l = new ActiveLayout(LayoutShape.Three, [1, 2, 3], Work);
        Assert.False(l.InGrace(1000));
        Assert.True(l.Vacate(2, 1000));
        Assert.Equal([1, 0, 3], l.CellWindows);
        Assert.True(l.InGrace(1000 + ActiveLayout.GraceMs));
        Assert.False(l.InGrace(1001 + ActiveLayout.GraceMs));
        Assert.False(l.Vacate(9, 2000)); // not a cell window: no new grace
        Assert.False(l.InGrace(2000));
    }

    [Fact]
    public void Release_LeavesTheCell_WindowIsNeitherPlacedNorParked()
    {
        var l = new ActiveLayout(LayoutShape.Two, [1, 2], Work);
        Assert.True(l.Release(1));
        Assert.Equal([0, 2], l.CellWindows);
        Assert.False(l.IsParked(1));
        Assert.False(l.InGrace(0));
        Assert.DoesNotContain(l.Placements([1, 2, 3], 8, Spot, true), p => p.Hwnd == 1);
        Assert.True(l.IsParked(3));
        Assert.False(l.IsParked(2));
    }

    [Fact]
    public void UpDown_MovesBetweenCellsOfTheSameColumn()
    {
        var l = new ActiveLayout(LayoutShape.StackLeft, [1, 2, 3], Work);
        Assert.Equal(2, l.UpDown(1, 1));
        Assert.Equal(1, l.UpDown(2, -1));
        Assert.Equal(0, l.UpDown(1, -1));
        Assert.Equal(0, l.UpDown(3, 1));
        Assert.Equal(0, l.UpDown(9, 1));
    }

    [Fact]
    public void UpDown_EmptyNeighborCell_GoesNowhere()
    {
        var l = new ActiveLayout(LayoutShape.Four, [1, 2, 3, 4], Work);
        l.Vacate(3, 0);
        Assert.Equal(0, l.UpDown(1, 1));
        Assert.Equal(2, l.UpDown(4, -1));
    }

    [Fact]
    public void UpDown_NeighborNoLongerInTheStrip_GoesNowhere()
    {
        var l = new ActiveLayout(LayoutShape.StackLeft, [1, 2, 3], Work);
        Assert.Equal(0, l.UpDown(1, 1, h => h != 2));
        Assert.Equal(2, l.UpDown(1, 1, h => true));
    }

    [Fact]
    public void HasCellWindowIn_FalseOnceEveryCellIsEmptyOrGone()
    {
        var l = new ActiveLayout(LayoutShape.Two, [1, 2], Work);
        Assert.True(l.HasCellWindowIn(h => true));
        Assert.False(l.HasCellWindowIn(h => false));
        l.Vacate(1, 0);
        Assert.True(l.HasCellWindowIn(h => h == 2));
        l.Release(2);
        Assert.False(l.HasCellWindowIn(h => true)); // a released window doesn't count
    }

    [Fact]
    public void StartGrace_WithoutEmptyingACell()
    {
        var l = new ActiveLayout(LayoutShape.Two, [1, 2], Work);
        l.StartGrace(100);
        Assert.True(l.InGrace(100 + ActiveLayout.GraceMs));
        Assert.Equal([1, 2], l.CellWindows);
    }
    [Fact]
    public void Release_InStrip_TellsWhenNoCellWindowIsLeft()
    {
        var l = new ActiveLayout(LayoutShape.Three, [1, 2, 3], Work);
        Assert.Equal(ReleaseResult.NotACellWindow, l.Release(9, h => true));
        Assert.Equal(ReleaseResult.Released, l.Release(1, h => true));
        l.Vacate(2, 0);
        Assert.Equal(ReleaseResult.NoCellWindowLeft, l.Release(3, h => true));
        Assert.Equal([0, 0, 0], l.CellWindows);
        Assert.False(l.IsParked(3));
    }

    [Fact]
    public void Release_InStrip_CellWindowsNoLongerInTheStripDontCount()
    {
        var l = new ActiveLayout(LayoutShape.Two, [1, 2], Work);
        Assert.Equal(ReleaseResult.NoCellWindowLeft, l.Release(1, h => h != 2));
    }

    [Fact]
    public void EndedByDisplayChange_OnlyGoneMonitorsChangedWorkAreasAndRekeyedStrips()
    {
        var other = new Rect(0, 0, 1920, 1000);
        var layouts = new Dictionary<string, ActiveLayout>
        {
            ["same"] = new(LayoutShape.Two, [1, 2], Work),
            ["gone"] = new(LayoutShape.Two, [3, 4], Work),
            ["taskbar"] = new(LayoutShape.Two, [5, 6], Work),
            ["rekeyed"] = new(LayoutShape.Two, [7, 8], Work),
        };
        Rect? WorkAreaOf(string k) => k switch { "gone" => null, "taskbar" => other, _ => Work };
        var ended = ActiveLayout.EndedByDisplayChange(layouts, WorkAreaOf, ["rekeyed", "elsewhere"]);
        Assert.Equal(["gone", "taskbar", "rekeyed"], ended);
    }

    [Fact]
    public void EndedByDisplayChange_NothingChanged_KeepsEveryLayout()
    {
        var layouts = new Dictionary<string, ActiveLayout> { ["a"] = new(LayoutShape.Four, [1], Work) };
        Assert.Empty(ActiveLayout.EndedByDisplayChange(layouts, _ => Work, []));
    }
}
