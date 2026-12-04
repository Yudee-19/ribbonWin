using RibbonWin.Core;
using Xunit;

namespace RibbonWin.Core.Tests;

public class StripTests
{
    private static Strip Make(int count, int focusIdx)
    {
        var s = new Strip();
        for (int i = 1; i <= count; i++) s.Append(new Column((nint)i, 0.5), focus: false);
        if (focusIdx >= 0) s.Focus((nint)(focusIdx + 1));
        return s;
    }

    private static nint[] Handles(Strip s) => s.Columns.Select(c => c.Hwnd).ToArray();

    [Fact]
    public void InsertAfterFocused_PutsNewColumnRightOfFocusAndFocusesIt()
    {
        var s = Make(2, 0); // [1*, 2]
        s.InsertAfterFocused(new Column((nint)3, 0.5));
        Assert.Equal(new nint[] { 1, 3, 2 }, Handles(s));
        Assert.Equal(1, s.FocusIndex);
        Assert.Equal((nint)3, s.Focused!.Hwnd);
    }

    [Fact]
    public void InsertAfterFocused_OnEmpty_InsertsAtZero()
    {
        var s = new Strip();
        s.InsertAfterFocused(new Column((nint)1, 0.5));
        Assert.Equal(0, s.FocusIndex);
    }

    [Fact]
    public void Remove_FocusedMiddle_FocusesColumnNowAtSameIndex()
    {
        var s = Make(3, 1);
        Assert.True(s.Remove((nint)2));
        Assert.Equal(new nint[] { 1, 3 }, Handles(s));
        Assert.Equal(1, s.FocusIndex);
        Assert.Equal((nint)3, s.Focused!.Hwnd);
    }

    [Fact]
    public void Remove_FocusedLast_FocusesNewLast()
    {
        var s = Make(2, 1);
        s.Remove((nint)2);
        Assert.Equal(new nint[] { 1 }, Handles(s));
        Assert.Equal(0, s.FocusIndex);
    }

    [Fact]
    public void Remove_LeftOfFocus_KeepsSameColumnFocused()
    {
        var s = Make(3, 2);
        s.Remove((nint)1);
        Assert.Equal(new nint[] { 2, 3 }, Handles(s));
        Assert.Equal((nint)3, s.Focused!.Hwnd);
    }

    [Fact]
    public void Remove_Only_LeavesEmptyWithFocusMinusOne()
    {
        var s = Make(1, 0);
        Assert.True(s.Remove((nint)1));
        Assert.Empty(s.Columns);
        Assert.Equal(-1, s.FocusIndex);
        Assert.Null(s.Focused);
    }

    [Fact]
    public void Remove_Unknown_ReturnsFalse()
    {
        var s = Make(1, 0);
        Assert.False(s.Remove((nint)99));
    }

    [Fact]
    public void Neighbor_AtEdges_ReturnsNull()
    {
        var s = Make(2, 0);
        Assert.Null(s.Neighbor(-1));
        Assert.Equal((nint)2, s.Neighbor(1));
        s.Focus((nint)2);
        Assert.Null(s.Neighbor(1));
        Assert.Equal((nint)1, s.Neighbor(-1));
    }

    [Fact]
    public void Neighbor_OnEmptyStrip_ReturnsNull()
    {
        var s = new Strip();
        Assert.Null(s.Neighbor(1));
        Assert.Null(s.Neighbor(-1));
    }

    [Fact]
    public void MoveFocused_SwapsAndKeepsFocus()
    {
        var s = Make(3, 1);
        Assert.True(s.MoveFocused(-1));
        Assert.Equal(new nint[] { 2, 1, 3 }, Handles(s));
        Assert.Equal(0, s.FocusIndex);
        Assert.False(s.MoveFocused(-1));
    }

    [Fact]
    public void MoveTo_ClampsIndex()
    {
        var s = Make(3, 2);
        s.MoveTo((nint)1, 99);
        Assert.Equal(new nint[] { 2, 3, 1 }, Handles(s));
        Assert.Equal(2, s.FocusIndex);
        Assert.Equal((nint)1, s.Focused!.Hwnd);
    }

    [Fact]
    public void Insert_ClampsIndexAndHonorsFocusFlag()
    {
        var s = Make(2, 0);
        s.Insert(new Column((nint)3, 0.5), -5, focus: false);
        Assert.Equal(new nint[] { 3, 1, 2 }, Handles(s));
        Assert.Equal((nint)1, s.Focused!.Hwnd);
        s.Insert(new Column((nint)4, 0.5), 99, focus: true);
        Assert.Equal((nint)4, s.Focused!.Hwnd);
        Assert.Equal(3, s.FocusIndex);
    }
}
