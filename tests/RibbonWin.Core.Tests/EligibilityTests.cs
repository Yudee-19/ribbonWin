using RibbonWin.Core;
using Xunit;

namespace RibbonWin.Core.Tests;

public class EligibilityTests
{
    private static readonly Guid Desk = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Other = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly IgnoreList Ignore = new(["Taskmgr", "WorkerW"]);

    private static WindowFacts Normal() => new(
        Hwnd: 1, Visible: true, Minimized: false, Cloak: CloakKind.None,
        HasCaption: true, IsToolWindow: false, HasOwner: false, IsPopup: false,
        Resizable: true, Fullscreen: false, ProcessName: "notepad", ClassName: "Notepad",
        Elevated: false, DesktopId: Desk, CurrentDesktopId: Desk, OnCurrentDesktop: true);

    private static bool Check(WindowFacts f, bool selfElevated = false) =>
        Eligibility.IsManageable(f, Ignore, selfElevated);

    [Fact] public void NormalWindow_IsManageable() => Assert.True(Check(Normal()));
    [Fact] public void Invisible_No() => Assert.False(Check(Normal() with { Visible = false }));
    [Fact] public void Minimized_No() => Assert.False(Check(Normal() with { Minimized = true }));
    [Fact] public void ToolWindow_No() => Assert.False(Check(Normal() with { IsToolWindow = true }));
    [Fact] public void Owned_No() => Assert.False(Check(Normal() with { HasOwner = true }));
    [Fact] public void NotResizable_No() => Assert.False(Check(Normal() with { Resizable = false }));
    [Fact] public void Fullscreen_No() => Assert.False(Check(Normal() with { Fullscreen = true }));
    [Fact] public void NoCaption_No() => Assert.False(Check(Normal() with { HasCaption = false }));
    [Fact] public void PopupWithoutCaption_No() => Assert.False(Check(Normal() with { IsPopup = true, HasCaption = false }));

    [Fact] public void IgnoredByProcess_No() => Assert.False(Check(Normal() with { ProcessName = "taskmgr" }));
    [Fact] public void IgnoredByClass_No() => Assert.False(Check(Normal() with { ClassName = "WorkerW" }));

    [Fact] public void ElevatedWhenWeAreNot_No() => Assert.False(Check(Normal() with { Elevated = true }, selfElevated: false));
    [Fact] public void ElevatedWhenWeAre_Yes() => Assert.True(Check(Normal() with { Elevated = true }, selfElevated: true));

    [Fact] public void PinnedEmptyDesktop_No() => Assert.False(Check(Normal() with { DesktopId = Guid.Empty }));

    [Fact] public void ShellCloakedOnOtherDesktop_Yes() =>
        Assert.True(Check(Normal() with { Cloak = CloakKind.Shell, DesktopId = Other, OnCurrentDesktop = false }));
    [Fact] public void ShellCloakedOnCurrentDesktop_No() =>
        Assert.False(Check(Normal() with { Cloak = CloakKind.Shell }));
    [Fact] public void AppCloaked_No() =>
        Assert.False(Check(Normal() with { Cloak = CloakKind.App, DesktopId = Other }));
    [Fact] public void ShellAndInheritedCloak_No() =>
        Assert.False(Check(Normal() with { Cloak = CloakKind.Shell | CloakKind.Inherited, DesktopId = Other }));

    // Pinned ("show on all desktops"): Windows says it is on the current desktop, but its desktop id is another one.
    [Fact] public void PinnedOnCurrentDesktopWithOtherId_No() =>
        Assert.False(Check(Normal() with { DesktopId = Other }));

    [Theory]
    [InlineData("22222222-2222-2222-2222-222222222222", true, true)]  // other id, on current: pinned
    [InlineData("00000000-0000-0000-0000-000000000000", true, true)]  // no id, on current: pinned
    [InlineData("11111111-1111-1111-1111-111111111111", true, false)] // its own desktop is current: normal
    [InlineData("22222222-2222-2222-2222-222222222222", false, false)] // on another desktop: normal
    public void IsPinned(string desktopId, bool onCurrentDesktop, bool expected) =>
        Assert.Equal(expected, Eligibility.IsPinned(Guid.Parse(desktopId), Desk, onCurrentDesktop));

    // Single-desktop logon: the registry has no current desktop yet, so nothing can be told apart as pinned.
    [Theory]
    [InlineData("11111111-1111-1111-1111-111111111111")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public void IsPinned_UnknownCurrentDesktop_No(string desktopId) =>
        Assert.False(Eligibility.IsPinned(Guid.Parse(desktopId), Guid.Empty, onCurrentDesktop: true));

    [Fact]
    public void UnknownCurrentDesktop_NormalWindowIsManageable() =>
        Assert.True(Check(Normal() with { CurrentDesktopId = Guid.Empty }));
}
