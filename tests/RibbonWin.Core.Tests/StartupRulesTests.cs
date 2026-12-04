using RibbonWin.Core.Ui;
using Xunit;

namespace RibbonWin.Core.Tests;

public sealed class StartupRulesTests
{
    [Theory]
    [InlineData(StartupState.Disabled, false)]
    [InlineData(StartupState.DisabledByUser, false)]
    [InlineData(StartupState.DisabledByPolicy, false)]
    [InlineData(StartupState.Enabled, true)]
    [InlineData(StartupState.EnabledByPolicy, true)]
    public void IsOn_OnlyForTheEnabledStates(StartupState state, bool on) => Assert.Equal(on, StartupRules.IsOn(state));

    [Theory]
    // Turning on.
    [InlineData(StartupState.Disabled, true, StartupStep.Enable)]
    [InlineData(StartupState.DisabledByUser, true, StartupStep.TurnOnInTaskManager)]
    [InlineData(StartupState.DisabledByPolicy, true, StartupStep.SetByPolicy)]
    [InlineData(StartupState.Enabled, true, StartupStep.None)]
    [InlineData(StartupState.EnabledByPolicy, true, StartupStep.None)]
    // Turning off.
    [InlineData(StartupState.Enabled, false, StartupStep.Disable)]
    [InlineData(StartupState.EnabledByPolicy, false, StartupStep.SetByPolicy)]
    [InlineData(StartupState.Disabled, false, StartupStep.None)]
    [InlineData(StartupState.DisabledByUser, false, StartupStep.None)]
    [InlineData(StartupState.DisabledByPolicy, false, StartupStep.None)]
    public void Plan_PicksTheStepWindowsAllows(StartupState state, bool want, StartupStep step) =>
        Assert.Equal(step, StartupRules.Plan(state, want));

    [Fact]
    public void States_MatchWindowsStartupTaskStateValues()
    {
        // Windows.ApplicationModel.StartupTaskState: the packaged code casts between the two.
        Assert.Equal(0, (int)StartupState.Disabled);
        Assert.Equal(1, (int)StartupState.DisabledByUser);
        Assert.Equal(2, (int)StartupState.Enabled);
        Assert.Equal(3, (int)StartupState.DisabledByPolicy);
        Assert.Equal(4, (int)StartupState.EnabledByPolicy);
    }

    [Fact]
    public void TurnedOffInTaskManager_SaysWhereToTurnItOn()
    {
        var n = Notices.StartWithWindowsOffInTaskManager;
        Assert.Equal("Start with Windows is off in Task Manager", n.Title);
        Assert.Equal("Only you can turn it back on there: open Task Manager › Startup apps, select RibbonWin and choose "
            + "Enable.", n.Body);
    }

    [Theory]
    [InlineData(true, "Your organization's policy starts RibbonWin with Windows, so it can't be turned off here.")]
    [InlineData(false, "Your organization's policy doesn't let RibbonWin start with Windows, so it can't be turned on here.")]
    public void SetByPolicy_SaysWhoDecides(bool on, string body)
    {
        var n = Notices.StartWithWindowsSetByPolicy(on);
        Assert.Equal("Start with Windows is set by your organization", n.Title);
        Assert.Equal(body, n.Body);
    }
}
