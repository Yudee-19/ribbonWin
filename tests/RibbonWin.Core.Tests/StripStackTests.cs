using RibbonWin.Core;
using Xunit;

namespace RibbonWin.Core.Tests;

public class StripStackTests
{
    /// <summary>Columns 1..n with the given widths (0.5 if none), focus on <paramref name="focus"/>.</summary>
    private static Strip Make(int count, nint focus, params double[] widths)
    {
        var s = new Strip();
        for (int i = 1; i <= count; i++)
            s.Append(new Column((nint)i, i <= widths.Length ? widths[i - 1] : 0.5), focus: false);
        s.Focus(focus);
        return s;
    }

    private static nint[] Handles(Strip s) => s.Columns.Select(c => c.Hwnd).ToArray();
    private static bool[] Flags(Strip s) => s.Columns.Select(c => c.StackedOnPrevious).ToArray();
    private static ColumnGroup[] Groups(Strip s) => s.Groups.ToArray();

    [Fact]
    public void Unstacked_EveryWindowIsItsOwnGroup()
    {
        var s = Make(3, 1);
        Assert.Equal([new(0, 1), new(1, 1), new(2, 1)], Groups(s));
        Assert.Equal(2, s.GroupIndexOf(3));
        Assert.Equal(-1, s.GroupIndexOf(99));
    }

    [Fact]
    public void StackIntoLeft_JoinsPreviousGroupBottom_TakesItsWidth()
    {
        var s = Make(3, 3, 0.5, 0.75, 1.0); // [1] [2] [3*]
        Assert.True(s.StackIntoLeft(3));     // [1] [2 3*]
        Assert.Equal(new nint[] { 1, 2, 3 }, Handles(s));
        Assert.Equal([false, false, true], Flags(s));
        Assert.Equal([new(0, 1), new(1, 2)], Groups(s));
        Assert.Equal(0.75, s.Columns[2].Width);
        Assert.Equal((nint)3, s.Focused!.Hwnd);

        Assert.True(s.StackIntoLeft(3));     // [1 3*] [2]: the column on its left is [1]
        Assert.Equal(new nint[] { 1, 3, 2 }, Handles(s));
        Assert.Equal([false, true, false], Flags(s));
        Assert.Equal([new(0, 2), new(2, 1)], Groups(s));
        Assert.Equal(0.5, s.Columns[1].Width);
        Assert.Equal(0.75, s.Columns[2].Width);
        Assert.Equal(1, s.FocusIndex);
        Assert.Equal((nint)3, s.Focused!.Hwnd);
    }

    [Fact]
    public void StackIntoLeft_TopOfAStack_NextBecomesTopThere()
    {
        var s = Make(3, 2);
        s.StackIntoLeft(3);                  // [1] [2 3]
        Assert.True(s.StackIntoLeft(2));     // [1 2] [3]
        Assert.Equal(new nint[] { 1, 2, 3 }, Handles(s));
        Assert.Equal([false, true, false], Flags(s));
    }

    [Fact]
    public void StackIntoLeft_FirstGroup_ReturnsFalse()
    {
        var s = Make(2, 1);
        Assert.False(s.StackIntoLeft(1));
        Assert.False(s.StackIntoLeft(99));
        Assert.True(s.StackIntoLeft(2));     // [1 2]
        Assert.False(s.StackIntoLeft(2));    // now in the first group
        Assert.False(s.StackIntoLeft(1));
        Assert.Equal(new nint[] { 1, 2 }, Handles(s));
        Assert.Equal([false, true], Flags(s));
    }

    [Fact]
    public void Unstack_PutsWindowRightOfGroup_SameWidth()
    {
        var s = Make(4, 2, 0.5, 0.75, 1.0, 1.0);
        s.StackIntoLeft(2);
        s.StackIntoLeft(3);                  // [1 2* 3] [4]
        Assert.Equal(0.5, s.Columns[2].Width);

        Assert.True(s.Unstack(2));           // [1 3] [2*] [4]
        Assert.Equal(new nint[] { 1, 3, 2, 4 }, Handles(s));
        Assert.Equal([false, true, false, false], Flags(s));
        Assert.Equal(0.5, s.Columns[2].Width);
        Assert.Equal((nint)2, s.Focused!.Hwnd);
        // The stack's remembered focus is the window that was above it.
        Assert.Equal((nint)1, s.NeighborGroupWindow(-1));

        Assert.False(s.Unstack(4));
        Assert.False(s.Unstack(2));
        Assert.False(s.Unstack(99));
    }

    [Fact]
    public void Unstack_Top_NewTopIsRemembered()
    {
        var s = Make(4, 1);
        s.StackIntoLeft(2);
        s.StackIntoLeft(3);                  // [1* 2 3] [4]
        s.Focus(3);
        s.Focus(1);
        Assert.True(s.Unstack(1));           // [2 3] [1*] [4]
        Assert.Equal(new nint[] { 2, 3, 1, 4 }, Handles(s));
        Assert.Equal([false, true, false, false], Flags(s));
        Assert.Equal((nint)2, s.NeighborGroupWindow(-1));
    }

    [Fact]
    public void Remove_TopOfStack_NextBecomesTop()
    {
        var s = Make(4, 4);
        s.StackIntoLeft(2);
        s.StackIntoLeft(3);                  // [1 2 3] [4*]
        var top = s.Columns[0];
        Assert.True(s.Remove(1));            // [2 3] [4*]
        Assert.Equal(new nint[] { 2, 3, 4 }, Handles(s));
        Assert.Equal([false, true, false], Flags(s));
        Assert.Equal([new(0, 2), new(2, 1)], Groups(s));
        Assert.Equal((nint)4, s.Focused!.Hwnd);
        Assert.False(top.StackedOnPrevious);
    }

    [Fact]
    public void Remove_FocusedStackMember_FocusesWindowAbove()
    {
        var s = Make(5, 4);
        s.StackIntoLeft(3);
        s.StackIntoLeft(4);                  // [1] [2 3 4*] [5]
        Assert.True(s.Remove(4));            // bottom: the one above, not the next column
        Assert.Equal((nint)3, s.Focused!.Hwnd);
        Assert.True(s.Remove(3));            // the last one under the top: the top
        Assert.Equal((nint)2, s.Focused!.Hwnd);
        Assert.Equal([false, false, false], Flags(s));
    }

    [Fact]
    public void Remove_FocusedMiddleOfStack_FocusesWindowAbove_GroupRemembersIt()
    {
        var s = Make(5, 3);
        s.StackIntoLeft(3);
        s.StackIntoLeft(4);                  // [1] [2 3* 4] [5]
        Assert.True(s.Remove(3));            // [1] [2* 4] [5]
        Assert.Equal((nint)2, s.Focused!.Hwnd);
        s.Focus(5);
        Assert.Equal((nint)2, s.NeighborGroupWindow(-1));
    }

    [Fact]
    public void Remove_FocusedTopOfStack_FocusesNewTop()
    {
        var s = Make(5, 2);
        s.StackIntoLeft(3);
        s.StackIntoLeft(4);                  // [1] [2* 3 4] [5]
        Assert.True(s.Remove(2));            // [1] [3* 4] [5]
        Assert.Equal((nint)3, s.Focused!.Hwnd);
        Assert.Equal([false, false, true, false], Flags(s));
    }

    [Fact]
    public void Remove_FocusedPlainColumn_KeepsExistingRule()
    {
        var s = Make(5, 1);
        s.StackIntoLeft(3);                  // [1*] [2 3] [4] [5]
        Assert.True(s.Remove(1));            // the column now at its index: the stack's top
        Assert.Equal((nint)2, s.Focused!.Hwnd);
        s.Focus(5);
        Assert.True(s.Remove(5));            // last: the new last
        Assert.Equal((nint)4, s.Focused!.Hwnd);
    }

    [Fact]
    public void Remove_DownToOne_IsPlainColumn()
    {
        var s = Make(3, 3);
        s.StackIntoLeft(2);                  // [1 2] [3*]
        var second = s.Columns[1];
        Assert.True(s.Remove(2));            // [1] [3*]
        Assert.Equal([false, false], Flags(s));
        Assert.Equal([new(0, 1), new(1, 1)], Groups(s));
        // A removed window carries no stale flag (e.g. appended to another strip).
        Assert.False(second.StackedOnPrevious);

        s.Append(second, focus: false);
        Assert.Equal([new(0, 1), new(1, 1), new(2, 1)], Groups(s));
    }

    [Fact]
    public void NeighborGroupWindow_SkipsWithinStack_UsesRememberedFocus()
    {
        var s = Make(5, 1);
        s.StackIntoLeft(3);
        s.StackIntoLeft(4);                  // [1*] [2 3 4] [5]
        Assert.Equal((nint)2, s.NeighborGroupWindow(1)); // nothing remembered yet: the top
        Assert.Null(s.NeighborGroupWindow(-1));

        s.Focus(3);
        Assert.Equal((nint)5, s.NeighborGroupWindow(1));  // skips 4
        Assert.Equal((nint)1, s.NeighborGroupWindow(-1));

        s.Focus(5);
        Assert.Equal((nint)3, s.NeighborGroupWindow(-1)); // remembered
        Assert.Null(s.NeighborGroupWindow(1));

        s.MoveFocused(-1);                   // [1] [5*] [2 3 4]: memory survives moves
        Assert.Equal((nint)3, s.NeighborGroupWindow(1));

        s.Remove(3);                         // the remembered window is gone: the top
        Assert.Equal((nint)2, s.NeighborGroupWindow(1));
    }

    [Fact]
    public void NeighborGroupWindow_EmptyStrip_IsNull() => Assert.Null(new Strip().NeighborGroupWindow(1));

    [Fact]
    public void NeighborInGroup_UpDown_NoWrap()
    {
        var s = Make(4, 2);
        s.StackIntoLeft(3);
        s.StackIntoLeft(4);                  // [1] [2* 3 4]
        Assert.Null(s.NeighborInGroup(-1));
        Assert.Equal((nint)3, s.NeighborInGroup(1));
        s.Focus(4);
        Assert.Null(s.NeighborInGroup(1));
        Assert.Equal((nint)3, s.NeighborInGroup(-1));
        s.Focus(1);
        Assert.Null(s.NeighborInGroup(1));
        Assert.Null(s.NeighborInGroup(-1));
        Assert.Null(new Strip().NeighborInGroup(1));
    }

    [Fact]
    public void MoveFocused_MovesWholeGroup()
    {
        var s = Make(4, 3);
        s.StackIntoLeft(3);                  // [1] [2 3*] [4]
        Assert.True(s.MoveFocused(-1));      // [2 3*] [1] [4]
        Assert.Equal(new nint[] { 2, 3, 1, 4 }, Handles(s));
        Assert.Equal([false, true, false, false], Flags(s));
        Assert.Equal(1, s.FocusIndex);
        Assert.Equal((nint)3, s.Focused!.Hwnd);
        Assert.False(s.MoveFocused(-1));

        Assert.True(s.MoveFocused(1));
        Assert.True(s.MoveFocused(1));       // [1] [4] [2 3*]
        Assert.Equal(new nint[] { 1, 4, 2, 3 }, Handles(s));
        Assert.Equal([false, false, false, true], Flags(s));
        Assert.Equal(3, s.FocusIndex);
        Assert.False(s.MoveFocused(1));
    }

    [Fact]
    public void MoveTo_MovesWholeGroup_IndexIsAGroupIndex()
    {
        var s = Make(4, 1);
        s.StackIntoLeft(3);                  // [1*] [2 3] [4]
        s.MoveTo(3, 2);                      // [1] [4] [2 3*]
        Assert.Equal(new nint[] { 1, 4, 2, 3 }, Handles(s));
        Assert.Equal([false, false, false, true], Flags(s));
        Assert.Equal((nint)3, s.Focused!.Hwnd);

        s.MoveTo(2, 0);                      // [2* 3] [1] [4]
        Assert.Equal(new nint[] { 2, 3, 1, 4 }, Handles(s));
        Assert.Equal([false, true, false, false], Flags(s));
        Assert.Equal(0, s.FocusIndex);
    }

    [Fact]
    public void SetGroupWidth_AppliesToAll()
    {
        var s = Make(3, 1);
        s.StackIntoLeft(2);                  // [1 2] [3]
        Assert.True(s.SetGroupWidth(2, 0.75));
        Assert.Equal([0.75, 0.75, 0.5], s.Columns.Select(c => c.Width).ToArray());

        s.Columns[1].Width = 1.0;            // through Column.Width: the whole group
        Assert.Equal([1.0, 1.0, 0.5], s.Columns.Select(c => c.Width).ToArray());

        s.Columns[2].Width = 0.25;
        Assert.Equal([1.0, 1.0, 0.25], s.Columns.Select(c => c.Width).ToArray());
        Assert.False(s.SetGroupWidth(99, 0.5));
    }

    [Fact]
    public void Insert_InsideAStack_GoesAfterIt_StackedInsertJoins()
    {
        var s = Make(3, 1);
        s.StackIntoLeft(2);                  // [1* 2] [3]
        s.InsertAfterFocused(new Column(4, 0.5)); // never splits the stack
        Assert.Equal(new nint[] { 1, 2, 4, 3 }, Handles(s));
        Assert.Equal((nint)4, s.Focused!.Hwnd);

        s.Insert(new Column(5, 1.0) { StackedOnPrevious = true }, 2, focus: false); // joins [1 2] at the bottom
        Assert.Equal(new nint[] { 1, 2, 5, 4, 3 }, Handles(s));
        Assert.Equal([new(0, 3), new(3, 1), new(4, 1)], Groups(s));
        Assert.Equal(0.5, s.Columns[2].Width);
        Assert.Equal((nint)4, s.Focused!.Hwnd);

        s.Insert(new Column(6, 0.5) { StackedOnPrevious = true }, 0, focus: false); // nothing to stack on
        Assert.False(s.Columns[0].StackedOnPrevious);
    }
}
