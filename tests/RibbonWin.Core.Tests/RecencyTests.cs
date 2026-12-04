using RibbonWin.Core;
using Xunit;

namespace RibbonWin.Core.Tests;

public class RecencyTests
{
    private static readonly nint[] Strip = [1, 2, 3, 4, 5, 6, 7];

    [Fact]
    public void Pick_FocusedFirst_ThenRecent_ThenNearest()
    {
        var r = new Recency();
        r.Touch(7); r.Touch(1); r.Touch(4); // 4 newest
        // focused 4 (index 3); touched newest first: 1, 7; then never-touched by distance: 3 (d1), 5 (d1)->right first
        var pick = r.Pick(4, Strip, 3, _ => true, 6);
        Assert.Equal([4, 1, 7, 5, 3, 6], pick);
    }

    [Fact]
    public void Pick_NeverTouched_RightBeforeLeft()
    {
        var pick = new Recency().Pick(4, Strip, 3, _ => true, 5);
        Assert.Equal([4, 5, 3, 6, 2], pick);
    }

    [Fact]
    public void Pick_SkipsIneligible()
    {
        var r = new Recency();
        r.Touch(1); r.Touch(2);
        var pick = r.Pick(4, Strip, 3, h => h != 2 && h != 4, 3);
        Assert.Equal([1, 5, 3], pick);
    }

    [Fact]
    public void Pick_FewerThanCount()
    {
        var pick = new Recency().Pick(1, [1, 2], 0, _ => true, 5);
        Assert.Equal([1, 2], pick);
    }

    [Fact]
    public void Forget_Removes()
    {
        var r = new Recency();
        r.Touch(7); r.Touch(1);
        r.Forget(7);
        var pick = r.Pick(4, Strip, 3, _ => true, 3);
        Assert.Equal([4, 1, 5], pick);
    }
}
