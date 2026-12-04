using RibbonWin.Core;

namespace RibbonWin.Core.Tests;

public class KeyReleaseTests
{
    private const ushort Win = 0x5B, D = 0x44;

    // LWin down, D down, D up, LWin up.
    private static readonly KeyStroke[] WinD = [new(Win, false), new(D, false), new(D, true), new(Win, true)];

    [Fact]
    public void AllSent_NothingToRelease() => Assert.Empty(KeyRelease.StillDown(WinD, 4));

    [Fact]
    public void NoneSent_NothingToRelease() => Assert.Empty(KeyRelease.StillDown(WinD, 0));

    [Fact]
    public void OnlyWinDown_ReleasesWin() => Assert.Equal([Win], KeyRelease.StillDown(WinD, 1));

    [Fact]
    public void WinAndKeyDown_ReleasesKeyThenWin() => Assert.Equal([D, Win], KeyRelease.StillDown(WinD, 2));

    [Fact]
    public void KeyAlreadyUp_ReleasesWinOnly() => Assert.Equal([Win], KeyRelease.StillDown(WinD, 3));

    [Fact]
    public void SentCountOutOfRange_Clamped()
    {
        Assert.Empty(KeyRelease.StillDown(WinD, -1));
        Assert.Empty(KeyRelease.StillDown(WinD, 9));
    }
}
