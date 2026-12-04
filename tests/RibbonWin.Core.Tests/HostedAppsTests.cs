using RibbonWin.Core;
using Xunit;

namespace RibbonWin.Core.Tests;

public sealed class HostedAppsTests
{
    private const string Frame = "ApplicationFrameWindow";
    private static readonly IgnoreList Ignore = new(["CalculatorApp", "notepad"]);

    [Fact]
    public void OnlyUnresolvedFramesAreResolvedOnEvents()
    {
        Assert.True(HostedApps.ShouldResolve("ApplicationFrameHost", Frame));
        Assert.True(HostedApps.ShouldResolve("applicationframehost", Frame));
        Assert.False(HostedApps.ShouldResolve("CalculatorApp", Frame)); // already resolved
        Assert.False(HostedApps.ShouldResolve("ApplicationFrameHost", "Chrome_WidgetWin_1"));
        Assert.True(HostedApps.IsFrame(Frame));
        Assert.False(HostedApps.IsFrame("Notepad"));
    }

    [Fact]
    public void Check_NewNameNotIgnored_IsRenamed() =>
        Assert.Equal(NameUpdate.Renamed, HostedApps.Check("ApplicationFrameHost", "Microsoft.Photos", Frame, Ignore));

    [Fact]
    public void Check_NewNameIgnored_MustBeReleased() =>
        Assert.Equal(NameUpdate.RenamedAndIgnored, HostedApps.Check("ApplicationFrameHost", "CalculatorApp", Frame, Ignore));

    [Fact]
    public void Check_SameOrUnknown_IsNoChange()
    {
        Assert.Equal(NameUpdate.Same, HostedApps.Check("CalculatorApp", "calculatorapp", Frame, Ignore));
        Assert.Equal(NameUpdate.Same, HostedApps.Check("ApplicationFrameHost", "", Frame, Ignore));
        // A detached CoreWindow falls back to the frame host: never "rename" a resolved app back to it.
        Assert.Equal(NameUpdate.Same, HostedApps.Check("CalculatorApp", "ApplicationFrameHost", Frame, Ignore));
    }
}
