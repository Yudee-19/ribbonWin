using RibbonWin.Core;
using RibbonWin.Core.Ui;
using Xunit;

namespace RibbonWin.Core.Tests;

/// <summary>The user-ready UI's final review wave: first run, migration v3, AltGr, bad settings, restart, small rules.</summary>
public sealed class FinalFixTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ribbonwin-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private string WriteSettings(string json)
    {
        Directory.CreateDirectory(_dir);
        var p = Path.Combine(_dir, "settings.json");
        File.WriteAllText(p, json);
        return p;
    }

    private static Hotkey P(string s)
    {
        Assert.True(HotkeyParser.TryParse(s, out var h, out _));
        return h;
    }

    // ---- 1/2: the true first run ----

    [Theory]
    [InlineData(false, false, true)]  // nothing existed: a new user
    [InlineData(true, false, false)]  // settings.json existed (v1 or v2 user upgrading): not a first run
    [InlineData(false, true, false)]  // ui-state.json existed: the user ran RibbonWin before
    [InlineData(true, true, false)]
    public void FirstRun_OnlyWhenNeitherFileExisted(bool settingsExisted, bool uiStateExisted, bool expected) =>
        Assert.Equal(expected, WelcomeTour.IsFirstRun(settingsExisted, uiStateExisted));

    [Theory]
    [InlineData(true, true, PauseChange.Resume)]  // first run, closed early while still paused: the defaults (tiling)
    [InlineData(true, false, PauseChange.None)]   // already tiling (resumed from the tray meanwhile)
    [InlineData(false, true, PauseChange.None)]   // reopened from Help while paused: closing changes nothing
    [InlineData(false, false, PauseChange.None)]
    public void CloseEarly_ResumesOnlyAFirstRunThatStartedPaused(bool startedPaused, bool paused, PauseChange expected) =>
        Assert.Equal(expected, WelcomeTour.CloseEarly(startedPaused, paused));

    [Fact]
    public void Finish_OnAPausedFirstRun_ResumesWithTileNow_StaysPausedWithout()
    {
        Assert.Equal(PauseChange.Resume, WelcomeTour.Finish(tileNow: true, paused: true));
        // Already paused, yet still Pause: the user chose it, so it goes through the remembered pause (next sign-in
        // starts paused instead of tiling).
        Assert.Equal(PauseChange.Pause, WelcomeTour.Finish(tileNow: false, paused: true));
    }

    // ---- 4: where the tray icon is ----

    [Fact]
    public void TourDone_SaysWhereTheIconHides_AndThatStartOpensSettings()
    {
        var on = Notices.TourDone(paused: false, pauseShortcut: "Ctrl + Alt + P");
        Assert.Equal("RibbonWin is on", on.Title);
        Assert.Equal("Your windows are in the strip. " + Notices.FindTheIcon, on.Body);
        var paused = Notices.TourDone(paused: true, pauseShortcut: "Ctrl + Alt + P");
        Assert.Equal("Your windows stay where they are. To start tiling, click the RibbonWin icon in the tray or press "
            + "Ctrl + Alt + P. " + Notices.FindTheIcon, paused.Body);
        Assert.Equal("Your windows stay where they are. To start tiling, click the RibbonWin icon in the tray. "
            + Notices.FindTheIcon, Notices.TourDone(paused: true, pauseShortcut: null).Body);
        Assert.Equal("Click ^ next to the clock if you don't see the RibbonWin icon — or open RibbonWin from Start "
            + "(it opens Settings).", Notices.FindTheIcon);
    }

    // ---- 6: settings v3 ----

    [Fact]
    public void Defaults_SendToNextMonitor_HasShift_AndNoDefaultIsAPlainCtrlAltLetter()
    {
        Assert.Equal(3, Settings.Defaults.Version);
        Assert.Equal("Ctrl+Alt+Shift+N", Settings.Defaults.Hotkeys["sendToNextMonitor"]);
        var (ok, errors) = HotkeyParser.ParseAll(Settings.Defaults.Hotkeys);
        Assert.Empty(errors);
        Assert.Equal(ok.Count, ok.Values.Distinct().Count());
    }

    [Fact]
    public void LoadV2_MovesTheOldSendToNextMonitorDefault_AndReportsIt()
    {
        var path = WriteSettings("""{ "version": 2, "hotkeys": { "sendToNextMonitor": "Ctrl + Alt + N" } }""");
        var r = SettingsStore.LoadDetailed(path, Settings.Defaults);
        Assert.Null(r.Error);
        Assert.Equal(3, r.Settings.Version);
        Assert.Equal("Ctrl+Alt+Shift+N", r.Settings.Hotkeys["sendToNextMonitor"]);
        Assert.Equal([new MovedShortcut(HotkeyAction.SendToNextMonitor, P("Ctrl+Alt+N"), P("Ctrl+Alt+Shift+N"))], r.Moved);
        Assert.Contains("\"version\": 3", File.ReadAllText(path));
        // Once: loading again moves nothing.
        var again = SettingsStore.LoadDetailed(path, Settings.Defaults);
        Assert.Empty(again.Moved);
        Assert.Equal("Ctrl+Alt+Shift+N", again.Settings.Hotkeys["sendToNextMonitor"]);
    }

    [Fact]
    public void LoadV2_KeepsAChangedSendToNextMonitor()
    {
        var path = WriteSettings("""{ "version": 2, "hotkeys": { "sendToNextMonitor": "Ctrl+Alt+M" } }""");
        var r = SettingsStore.LoadDetailed(path, Settings.Defaults);
        Assert.Equal("Ctrl+Alt+M", r.Settings.Hotkeys["sendToNextMonitor"]);
        Assert.Empty(r.Moved);
    }

    [Fact]
    public void LoadV2_SkipsTheMoveThatWouldCollide()
    {
        var path = WriteSettings("""{ "version": 2, "hotkeys": { "sendToNextMonitor": "Ctrl+Alt+N", "cycleWidth": "Ctrl+Alt+Shift+N" } }""");
        var r = SettingsStore.LoadDetailed(path, Settings.Defaults);
        Assert.Equal("Ctrl+Alt+N", r.Settings.Hotkeys["sendToNextMonitor"]);
        Assert.Empty(r.Moved);
        Assert.Equal(3, r.Settings.Version);
    }

    [Fact]
    public void LoadV1_MovesBothGenerations_AndListsEveryMove()
    {
        var path = WriteSettings("""{ "hotkeys": { "stackLeft": "Ctrl+Alt+S", "sendToNextMonitor": "Ctrl+Alt+N" } }""");
        var r = SettingsStore.LoadDetailed(path, Settings.Defaults);
        Assert.Equal(3, r.Settings.Version);
        Assert.Equal("Ctrl+Alt+K", r.Settings.Hotkeys["stackLeft"]);
        Assert.Equal("Ctrl+Alt+Shift+N", r.Settings.Hotkeys["sendToNextMonitor"]);
        Assert.Contains(new MovedShortcut(HotkeyAction.StackLeft, P("Ctrl+Alt+S"), P("Ctrl+Alt+K")), r.Moved);
        Assert.Contains(new MovedShortcut(HotkeyAction.SendToNextMonitor, P("Ctrl+Alt+N"), P("Ctrl+Alt+Shift+N")), r.Moved);
    }

    [Fact]
    public void LoadV1_MissingKeysTakeTheNewDefaults_WithoutBeingListedAsMoved()
    {
        var path = WriteSettings("""{ "gap": 4 }""");
        var r = SettingsStore.LoadDetailed(path, Settings.Defaults);
        Assert.Equal("Ctrl+Alt+Shift+N", r.Settings.Hotkeys["sendToNextMonitor"]);
        Assert.Empty(r.Moved);
    }

    [Fact]
    public void ShortcutsMoved_ListsEachInPlainWords_WithTheFix()
    {
        var n = Notices.ShortcutsMoved([
            new(HotkeyAction.StackLeft, P("Ctrl+Alt+S"), P("Ctrl+Alt+K")),
            new(HotkeyAction.SendToNextMonitor, P("Ctrl+Alt+N"), P("Ctrl+Alt+Shift+N")),
        ]);
        Assert.Equal("Some shortcuts changed", n.Title);
        Assert.Equal("Some shortcuts changed to avoid clashes with other apps: Stack into the left column is now "
            + "Ctrl + Alt + K and Send to the next monitor is now Ctrl + Alt + Shift + N. "
            + "You can change them in Settings › Shortcuts.", n.Body);
        Assert.Throws<ArgumentException>(() => Notices.ShortcutsMoved([]));
    }

    // ---- 6: AltGr ----

    [Theory]
    [InlineData("Ctrl+Alt+N", true)]
    [InlineData("Ctrl+Alt+Shift+N", false)]
    [InlineData("Ctrl+Alt+Win+N", false)]
    [InlineData("Alt+N", false)]
    [InlineData("Ctrl+N", false)]
    public void AltGrCombo_IsExactlyCtrlAlt(string key, bool expected) =>
        Assert.Equal(expected, ShortcutRules.IsAltGrCombo(P(key)));

    [Fact]
    public void AltGrText_NamesTheCharacter()
    {
        Assert.Equal("On your keyboard, Ctrl + Alt + N types ń. RibbonWin will take it while it runs.",
            ShortcutRules.AltGrText(P("Ctrl+Alt+N"), "ń"));
        Assert.Null(ShortcutRules.AltGrText(P("Ctrl+Alt+N"), null));
        Assert.Null(ShortcutRules.AltGrText(P("Ctrl+Alt+N"), ""));
        Assert.Null(ShortcutRules.AltGrText(P("Ctrl+Alt+Shift+N"), "Ń")); // not an AltGr combo: never warned
    }

    [Fact]
    public void AltGrClashes_OnlyPlainCtrlAltKeysThatType()
    {
        var map = new Dictionary<HotkeyAction, Hotkey>
        {
            [HotkeyAction.CycleWidth] = P("Ctrl+Alt+R"),
            [HotkeyAction.TogglePause] = P("Ctrl+Alt+P"),
            [HotkeyAction.SendToNextMonitor] = P("Ctrl+Alt+Shift+N"),
            [HotkeyAction.FocusLeft] = P("Ctrl+Alt+Left"),
        };
        string? Probe(Hotkey k) => k.VirtualKey switch { 'R' => "®", 'N' => "ń", _ => null };
        var clashes = ShortcutRules.AltGrClashes(map, Probe);
        Assert.Equal([(HotkeyAction.CycleWidth, P("Ctrl+Alt+R"), "®")], clashes);
    }

    [Fact]
    public void AltGrNotice_OneAndMany_StateTheFix()
    {
        var one = Notices.AltGrShortcuts([(HotkeyAction.SendToNextMonitor, P("Ctrl+Alt+N"), "ń")]);
        Assert.Equal("A shortcut types a character on your keyboard", one.Title);
        Assert.Equal("On your keyboard, Ctrl + Alt + N types ń. RibbonWin will take it while it runs. "
            + "To type it, pick a different shortcut for “Send to the next monitor” in Settings › Shortcuts.", one.Body);
        var two = Notices.AltGrShortcuts([(HotkeyAction.CycleWidth, P("Ctrl+Alt+R"), "®"), (HotkeyAction.TogglePause, P("Ctrl+Alt+P"), "ö")]);
        Assert.Equal("2 shortcuts type characters on your keyboard", two.Title);
        Assert.Equal("On your keyboard, Ctrl + Alt + R types ® and Ctrl + Alt + P types ö. RibbonWin will take them while it runs. "
            + "To type them, pick different shortcuts in Settings › Shortcuts.", two.Body);
    }

    [Fact]
    public void AltGrNotice_ShownOnlyForClashesNotNoticedBefore()
    {
        Assert.True(ShortcutRules.HasNewAltGrClash(["Ctrl+Alt+R=®"], []));
        Assert.False(ShortcutRules.HasNewAltGrClash(["Ctrl+Alt+R=®"], ["Ctrl+Alt+R=®"]));
        Assert.True(ShortcutRules.HasNewAltGrClash(["Ctrl+Alt+R=®", "Ctrl+Alt+P=ö"], ["Ctrl+Alt+R=®"]));
        Assert.False(ShortcutRules.HasNewAltGrClash([], ["Ctrl+Alt+R=®"]));
        Assert.Equal("Ctrl+Alt+R=®", ShortcutRules.AltGrId(P("Ctrl+Alt+R"), "®"));
    }

    [Fact]
    public void UiState_KeepsTheNoticedAltGrClashes()
    {
        var path = Path.Combine(_dir, "ui-state.json");
        UiStateStore.Save(path, new UiState { TourSeen = true, AltGrNoticed = ["Ctrl+Alt+R=®"] });
        var (state, error, _) = UiStateStore.Load(path);
        Assert.Null(error);
        Assert.Equal(["Ctrl+Alt+R=®"], state.AltGrNoticed);
        Assert.Empty(new UiState().AltGrNoticed);
    }

    // ---- minor 2: a bad settings file is kept as settings.bad.json ----

    [Fact]
    public void BadFile_IsBackedUp_WhenAsked()
    {
        var path = WriteSettings("""{ "gap": 9999 }""");
        var r = SettingsStore.LoadDetailed(path, Settings.Defaults, backUpBadFile: true);
        Assert.NotNull(r.Error);
        Assert.Equal(Path.Combine(_dir, "settings.bad.json"), r.BackupPath);
        Assert.Equal("""{ "gap": 9999 }""", File.ReadAllText(r.BackupPath!));
        Assert.Equal("""{ "gap": 9999 }""", File.ReadAllText(path)); // the file itself is left for the user
    }

    [Fact]
    public void BrokenJson_IsBackedUp_ButAGoodOrMissingFileIsNot()
    {
        var path = WriteSettings("{ not json");
        Assert.NotNull(SettingsStore.LoadDetailed(path, Settings.Defaults, backUpBadFile: true).BackupPath);
        File.Delete(Path.Combine(_dir, "settings.bad.json"));
        File.WriteAllText(path, """{ "version": 3 }""");
        Assert.Null(SettingsStore.LoadDetailed(path, Settings.Defaults, backUpBadFile: true).BackupPath);
        File.Delete(path);
        Assert.Null(SettingsStore.LoadDetailed(path, Settings.Defaults, backUpBadFile: true).BackupPath);
        Assert.False(File.Exists(Path.Combine(_dir, "settings.bad.json")));
    }

    [Fact]
    public void BadFile_NotBackedUp_WithoutAsking()
    {
        var path = WriteSettings("""{ "gap": 9999 }""");
        Assert.Null(SettingsStore.LoadDetailed(path, Settings.Defaults).BackupPath);
        Assert.False(File.Exists(Path.Combine(_dir, "settings.bad.json")));
    }

    [Fact]
    public void SettingsUnreadable_SaysWhereTheCopyIs()
    {
        var n = Notices.SettingsUnreadable("Invalid 'gap' (9999): must be between 0 and 100.", keepingPrevious: false, backupName: "settings.bad.json");
        Assert.Equal("Your settings couldn't be read", n.Title);
        Assert.Equal("The gap between windows in the settings file is out of range. RibbonWin is using the default settings for now. "
            + "Your file was copied to settings.bad.json. Change them in Settings, or use Reset all settings in Settings › Help.", n.Body);
        Assert.DoesNotContain("copied", Notices.SettingsUnreadable("Invalid 'gap'", keepingPrevious: false).Body);
    }

    // ---- 5: restart after a Store update ----

    [Fact]
    public void Restart_AfterAnUpdate_NotAfterACrashHangOrReboot()
    {
        Assert.Equal(AppRestart.NoCrash | AppRestart.NoHang | AppRestart.NoReboot, AppRestart.Flags);
        Assert.Equal(0, AppRestart.Flags & AppRestart.NoPatch);
        Assert.Equal("--restarted", AppRestart.Argument);
        Assert.True(AppRestart.IsRestart(["--restarted"]));
        Assert.False(AppRestart.IsRestart([]));
    }

    // ---- minor 6: the old Startup-folder shortcut ----

    [Theory]
    [InlineData(@"D:\Tools\RibbonWin\RibbonWin.exe", @"C:\Program Files\WindowsApps\RibbonWin_1.0.0.0_x64__abc\RibbonWin.exe", true)]
    [InlineData(@"D:\Tools\RibbonWin\ribbonwin.EXE", @"C:\Program Files\WindowsApps\x\RibbonWin.exe", true)]
    [InlineData(@"C:\Program Files\WindowsApps\x\RibbonWin.exe", @"C:\Program Files\WindowsApps\x\RibbonWin.exe", false)]
    [InlineData(@"D:\Tools\Other.exe", @"C:\Program Files\WindowsApps\x\RibbonWin.exe", false)]
    [InlineData("", @"C:\x\RibbonWin.exe", false)]
    [InlineData(null, @"C:\x\RibbonWin.exe", false)]
    public void OldStartupShortcut_PointsAtAnotherRibbonWinExe(string? target, string current, bool expected) =>
        Assert.Equal(expected, StartupRules.IsOldStartupShortcut(target, current));

    // ---- minor 5: the version line ----

    [Fact]
    public void VersionLine_StoreOnlyWhenPackaged()
    {
        Assert.Equal("Version 1.2.3 · Updates come from the Microsoft Store", SettingsUi.VersionLine("1.2.3", packaged: true));
        Assert.Equal("Version 1.2.3 · Built from source", SettingsUi.VersionLine("1.2.3", packaged: false));
    }
}
