using RibbonWin.Core;
using Xunit;

namespace RibbonWin.Core.Tests;

public class ContactIdTrackerTests
{
    [Fact]
    public void FirstFrame_IsNotABreak() => Assert.False(new ContactIdTracker().IsBreak([1, 2, 3]));

    [Fact]
    public void SameIds_AnyOrder_IsNotABreak()
    {
        var t = new ContactIdTracker();
        t.IsBreak([1, 2, 3]);
        Assert.False(t.IsBreak([3, 1, 2]));
    }

    [Fact]
    public void DifferentIds_SameCount_IsABreak()
    {
        var t = new ContactIdTracker();
        t.IsBreak([1, 2, 3]);
        Assert.True(t.IsBreak([1, 2, 4]));
        // The new set is now the baseline.
        Assert.False(t.IsBreak([4, 2, 1]));
    }

    [Fact]
    public void CountChange_IsNotABreak()
    {
        // A count change already ends the gesture in the recognizer.
        var t = new ContactIdTracker();
        t.IsBreak([1, 2, 3]);
        Assert.False(t.IsBreak([1, 2]));
        Assert.False(t.IsBreak([1, 2, 5]));
    }

    [Fact]
    public void NoContacts_IsNotABreak()
    {
        var t = new ContactIdTracker();
        t.IsBreak([]);
        Assert.False(t.IsBreak([]));
    }

    [Fact]
    public void Reset_ForgetsTheLastSet()
    {
        var t = new ContactIdTracker();
        t.IsBreak([1, 2, 3]);
        t.Reset();
        Assert.False(t.IsBreak([7, 8, 9]));
    }
}
