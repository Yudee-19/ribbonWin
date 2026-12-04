using RibbonWin.Core.Ui;
using Xunit;

namespace RibbonWin.Core.Tests;

public sealed class WelcomeTourTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ribbonwin-tests-" + Guid.NewGuid().ToString("N"));
    private string StatePath => Path.Combine(_dir, "ui-state.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    // ---- ui-state.json ----

    [Fact]
    public void UiState_Missing_IsTourNotSeen_WithoutError()
    {
        var (state, error, missing) = UiStateStore.Load(StatePath);
        Assert.False(state.TourSeen);
        Assert.Null(error);
        Assert.True(missing); // the only case that is a first run
        Assert.False(File.Exists(StatePath)); // loading writes nothing
    }

    [Fact]
    public void UiState_SaveThenLoad_RoundTrips()
    {
        UiStateStore.Save(StatePath, new UiState { TourSeen = true });
        var (state, error, missing) = UiStateStore.Load(StatePath);
        Assert.True(state.TourSeen);
        Assert.Null(error);
        Assert.False(missing);
        Assert.Contains("\"tourSeen\": true", File.ReadAllText(StatePath));
        Assert.False(File.Exists(StatePath + ".tmp")); // atomic: the temp file was moved into place
    }

    [Fact]
    public void UiState_SaveOverwrites()
    {
        UiStateStore.Save(StatePath, new UiState { TourSeen = true });
        UiStateStore.Save(StatePath, new UiState { TourSeen = false });
        Assert.False(UiStateStore.Load(StatePath).State.TourSeen);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[1, 2]")]
    [InlineData("{ \"tourSeen\": \"yes\" }")]
    public void UiState_Corrupt_IsTourNotSeen_WithAnError_AndNeverThrows(string text)
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(StatePath, text);
        var (state, error, missing) = UiStateStore.Load(StatePath);
        Assert.False(state.TourSeen);
        Assert.NotNull(error);
        Assert.False(missing); // shows the tour, but isn't a first run
    }

    [Fact]
    public void UiState_SaveThatFailsToMove_LeavesNoTempFile()
    {
        Directory.CreateDirectory(StatePath); // a folder where the file goes: the final move fails
        var ex = Record.Exception(() => UiStateStore.Save(StatePath, new UiState { TourSeen = true }));
        Assert.True(ex is IOException or UnauthorizedAccessException, ex?.GetType().Name);
        Assert.False(File.Exists(StatePath + ".tmp"));
    }

    [Fact]
    public void UiState_UnknownFields_AreIgnored_AndCaseDoesNotMatter()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(StatePath, "{ \"TourSeen\": true, \"somethingLater\": 3 }");
        var (state, error, missing) = UiStateStore.Load(StatePath);
        Assert.True(state.TourSeen);
        Assert.Null(error);
    }

    [Fact]
    public void UiState_PathIsADirectory_IsTourNotSeen_WithAnError()
    {
        Directory.CreateDirectory(StatePath);
        var (state, error, missing) = UiStateStore.Load(StatePath);
        Assert.False(state.TourSeen);
        Assert.NotNull(error);
        Assert.False(missing);
    }

    // ---- Step 2: the shortcut rows ----

    [Fact]
    public void ShortcutRows_Defaults_AreTheMockupsFour_InOrder()
    {
        var rows = WelcomeTour.ShortcutRows(Settings.Defaults.Hotkeys);
        Assert.Equal([HotkeyAction.FocusRight, HotkeyAction.CycleWidth, HotkeyAction.LayoutFour, HotkeyAction.TogglePause],
            rows.Select(r => r.Action));
        Assert.Equal(["Ctrl", "Alt", "→"], rows[0].Keys);
        Assert.Equal("Move to the next window. The strip slides with you.", rows[0].Text);
        Assert.Equal(["Ctrl", "Alt", "R"], rows[1].Keys);
        Assert.Equal("Make the window narrower or wider.", rows[1].Text);
        Assert.Equal(["Ctrl", "Alt", "Shift", "4"], rows[2].Keys);
        Assert.Equal("Put four windows in a grid. Ctrl + Alt + Shift + Backspace brings the strip back.", rows[2].Text);
        Assert.Equal(["Ctrl", "Alt", "P"], rows[3].Keys);
        Assert.Equal("Pause. Every window goes back to where it was.", rows[3].Text);
    }

    [Fact]
    public void ShortcutRows_ShowTheUsersCurrentShortcuts()
    {
        var hotkeys = Settings.Defaults.Hotkeys;
        hotkeys["focusRight"] = "Win+Alt+L";
        hotkeys["layoutBack"] = "Ctrl+Alt+B";
        var rows = WelcomeTour.ShortcutRows(hotkeys);
        Assert.Equal(["Alt", "Win", "L"], rows[0].Keys);
        Assert.Equal("Put four windows in a grid. Ctrl + Alt + B brings the strip back.", rows[2].Text);
    }

    [Fact]
    public void ShortcutRows_SkipUnboundAndUnreadableActions()
    {
        var hotkeys = Settings.Defaults.Hotkeys;
        hotkeys["cycleWidth"] = "";
        hotkeys["togglePause"] = "Ctrl+Alt+NotAKey";
        var rows = WelcomeTour.ShortcutRows(hotkeys);
        Assert.Equal([HotkeyAction.FocusRight, HotkeyAction.LayoutFour], rows.Select(r => r.Action));
    }

    [Fact]
    public void ShortcutRows_WithoutABackShortcut_TheGridRowDropsThatSentence()
    {
        var hotkeys = Settings.Defaults.Hotkeys;
        hotkeys["layoutBack"] = "";
        var row = WelcomeTour.ShortcutRows(hotkeys).Single(r => r.Action == HotkeyAction.LayoutFour);
        Assert.Equal("Put four windows in a grid.", row.Text);
    }

    [Fact]
    public void ShortcutRows_KeyNamesMatchTheCaseOfTheFile()
    {
        var hotkeys = new Dictionary<string, string> { ["FocusRight"] = "ctrl+alt+right" };
        var row = Assert.Single(WelcomeTour.ShortcutRows(hotkeys));
        Assert.Equal(["Ctrl", "Alt", "→"], row.Keys);
    }

    [Fact]
    public void ShortcutRows_HaveSpokenNames_ForScreenReaders()
    {
        var rows = WelcomeTour.ShortcutRows(Settings.Defaults.Hotkeys);
        Assert.Equal("Ctrl + Alt + Right arrow: Move to the next window. The strip slides with you.", rows[0].Spoken);
    }

    [Fact]
    public void KeysLead_SaysWhereToChangeThem_OrThatThereAreNone()
    {
        Assert.Equal("You can change any of these later in Settings.", WelcomeTour.KeysLead(4));
        Assert.Equal("You have no shortcuts set for these yet. Pick your own in Settings › Shortcuts.", WelcomeTour.KeysLead(0));
    }

    [Fact]
    public void Keys_SplitDisplay()
    {
        HotkeyParser.TryParse("Ctrl+Alt+Shift+Backspace", out var key, out _);
        Assert.Equal(["Ctrl", "Alt", "Shift", "Backspace"], ShortcutRules.Keys(key));
        Assert.Equal("Ctrl + Alt + Shift + Backspace", ShortcutRules.Display(key));
    }

    // ---- Step 3: the swipes check ----

    [Fact]
    public void Swipes_WindowsSwipesOn_IsTheMockupsWarning()
    {
        var (title, text) = WelcomeTour.Swipes(ReadinessState.WindowsSwipesOn, wasWarning: false, altWheel: true);
        Assert.Equal("Windows is using three-finger swipes", title);
        Assert.Equal("Set Swipes to Nothing so RibbonWin can use them. Your four-finger gestures stay as they are.", text);
    }

    [Fact]
    public void Swipes_Ready_AfterTheFix_SaysAnyMore()
    {
        Assert.Equal(("Three-finger swipes are ready", "Windows isn't using them any more, so RibbonWin can."),
            WelcomeTour.Swipes(ReadinessState.Ready, wasWarning: true, altWheel: true));
        Assert.Equal(("Three-finger swipes are ready", "Windows isn't using them, so RibbonWin can."),
            WelcomeTour.Swipes(ReadinessState.Ready, wasWarning: false, altWheel: true));
    }

    [Fact]
    public void Swipes_NoTouchpad_SaysSoAndThatTheStepCanBeSkipped()
    {
        var (title, text) = WelcomeTour.Swipes(ReadinessState.NoTouchpad, wasWarning: false, altWheel: true);
        Assert.Equal("No Precision Touchpad found", title);
        Assert.Equal("Three-finger swipes need one, so you can skip this step. With a mouse, Alt + mouse wheel slides the strip.", text);
        var (_, off) = WelcomeTour.Swipes(ReadinessState.NoTouchpad, wasWarning: false, altWheel: false);
        Assert.Equal("Three-finger swipes need one, so you can skip this step. With a mouse, turn on Alt + mouse wheel in Settings › Gestures.", off);
    }

    // ---- Step 4 and finishing ----

    [Fact]
    public void Footer_LabelsFollowTheStep()
    {
        Assert.Equal(4, WelcomeTour.StepCount);
        Assert.Equal("Step 1 of 4", WelcomeTour.StepLabel(0));
        Assert.Equal("Step 4 of 4", WelcomeTour.StepLabel(3));
        Assert.Equal("Next", WelcomeTour.NextLabel(0));
        Assert.Equal("Next", WelcomeTour.NextLabel(2));
        Assert.Equal("Start tiling", WelcomeTour.NextLabel(3));
    }

    [Theory]
    [InlineData(2, ReadinessState.NoTouchpad, "Skip")]
    [InlineData(2, ReadinessState.WindowsSwipesOn, "Next")]
    [InlineData(2, ReadinessState.Ready, "Next")]
    [InlineData(1, ReadinessState.NoTouchpad, "Next")]
    [InlineData(3, ReadinessState.NoTouchpad, "Start tiling")]
    public void NextLabel_IsSkip_OnTheSwipesStepWithoutATouchpad(int step, ReadinessState readiness, string expected) =>
        Assert.Equal(expected, WelcomeTour.NextLabel(step, readiness));

    [Theory]
    [InlineData(true, true, true, true)]    // first run: always applied (creates or refreshes the shortcut)
    [InlineData(true, false, false, true)]
    [InlineData(false, true, true, false)]  // reopened, unchanged: left alone
    [InlineData(false, false, false, false)]
    [InlineData(false, true, false, true)]  // reopened, changed: applied
    [InlineData(false, false, true, true)]
    public void SetStartWithWindows_OnlyOnAFirstRunOrAChange(bool firstRun, bool chosen, bool current, bool expected) =>
        Assert.Equal(expected, WelcomeTour.ShouldSetStartWithWindows(firstRun, chosen, current));

    [Fact]
    public void TileNowText_NamesThePauseShortcut_WhenThereIsOne()
    {
        Assert.Equal("Or leave them where they are and start paused. Resume from the tray or with Ctrl + Alt + P.",
            WelcomeTour.TileNowText("Ctrl + Alt + P"));
        Assert.Equal("Or leave them where they are and start paused. Resume from the tray.", WelcomeTour.TileNowText(null));
    }

    [Theory]
    // first run: both switches start on (the mockup)
    [InlineData(true, false, false, true, true)]
    // reopened from Help: they show how things are now
    [InlineData(false, false, false, false, true)]
    [InlineData(false, true, true, true, false)]
    public void Toggles_StartFrom(bool firstRun, bool startWithWindows, bool paused, bool expectStart, bool expectTile)
    {
        Assert.Equal(expectStart, WelcomeTour.StartWithWindowsDefault(firstRun, startWithWindows));
        Assert.Equal(expectTile, WelcomeTour.TileNowDefault(firstRun, paused));
    }

    [Theory]
    [InlineData(true, false, PauseChange.None)]   // tiling, keep tiling
    [InlineData(false, false, PauseChange.Pause)] // decision 1: switched off = start paused
    [InlineData(true, true, PauseChange.Resume)]  // reopened while paused: Start tiling tiles
    [InlineData(false, true, PauseChange.None)]
    public void Finish_PausesOnlyWhenTileNowIsOff(bool tileNow, bool paused, PauseChange expected) =>
        Assert.Equal(expected, WelcomeTour.Finish(tileNow, paused));

    [Fact]
    public void DoneNotice_SaysWhereRibbonWinIs_AndHowToResume()
    {
        Assert.Equal(new Notice("RibbonWin is on", "Your windows are in the strip. Find RibbonWin in the tray next to the clock."),
            Notices.TourDone(paused: false, pauseShortcut: "Ctrl + Alt + P"));
        Assert.Equal(new Notice("RibbonWin is paused",
                "Your windows stay where they are. To start tiling, click RibbonWin in the tray next to the clock, or press Ctrl + Alt + P."),
            Notices.TourDone(paused: true, pauseShortcut: "Ctrl + Alt + P"));
        Assert.Equal(new Notice("RibbonWin is paused",
                "Your windows stay where they are. To start tiling, click RibbonWin in the tray next to the clock."),
            Notices.TourDone(paused: true, pauseShortcut: null));
    }
}
