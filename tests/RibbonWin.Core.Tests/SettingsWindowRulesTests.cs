using RibbonWin.Core;
using RibbonWin.Core.Ui;
using Xunit;

namespace RibbonWin.Core.Tests;

/// <summary>The pure rules behind the Settings window (Task 3).</summary>
public sealed class SettingsWindowRulesTests
{
    private static Dictionary<HotkeyAction, Hotkey> Current() => HotkeyParser.ParseAll(Settings.Defaults.Hotkeys).Ok;

    private static Hotkey P(string s)
    {
        Assert.True(HotkeyParser.TryParse(s, out var h, out _));
        return h;
    }

    // ---- recording: Hotkey → settings text ----

    [Theory]
    [InlineData("Ctrl+Alt+K")]
    [InlineData("Ctrl+Alt+Shift+Up")]
    [InlineData("Ctrl+Alt+Shift+[")]
    [InlineData("Ctrl+Alt+Shift+]")]
    [InlineData("Ctrl+Alt+Shift+Backspace")]
    [InlineData("Win+Alt+F12")]
    [InlineData("Ctrl+7")]
    public void Format_RoundTrips(string text)
    {
        var key = P(text);
        var formatted = HotkeyParser.Format(key);
        Assert.NotNull(formatted);
        Assert.Equal(key, P(formatted!));
    }

    [Fact]
    public void Format_UsesTheSettingsSpelling() =>
        Assert.Equal("Ctrl+Alt+Shift+Win+Left", HotkeyParser.Format(new Hotkey(KeyModifiers.Win | KeyModifiers.Shift | KeyModifiers.Alt | KeyModifiers.Ctrl, 0x25)));

    [Fact]
    public void Format_RefusesKeysTheParserCantRead()
    {
        Assert.Null(HotkeyParser.Format(new Hotkey(KeyModifiers.Ctrl, 0x20))); // Space
        Assert.Null(HotkeyParser.Format(new Hotkey(KeyModifiers.Ctrl, 0x2E))); // Del
        Assert.Null(HotkeyParser.Format(new Hotkey(KeyModifiers.None, 'K')));
    }

    [Fact]
    public void Defaults_AllFormat() =>
        Assert.All(Current().Values, k => Assert.NotNull(HotkeyParser.Format(k)));

    [Fact]
    public void Unreadable_ListsBadEntriesWithTheirValues()
    {
        var map = new Dictionary<string, string> { ["focusUp"] = "Ctrl+Upp", ["focusLeft"] = "Ctrl+Alt+Left", ["dance"] = "Ctrl+D" };
        var bad = HotkeyParser.Unreadable(map);
        Assert.Equal([("focusUp", "Ctrl+Upp"), ("dance", "Ctrl+D")], bad);
        Assert.Empty(HotkeyParser.Unreadable(Settings.Defaults.Hotkeys));
    }

    // ---- recording: what the row says ----

    [Fact]
    public void ProblemText_NoModifier() =>
        Assert.Equal("Add Ctrl, Alt or Win. A shortcut needs at least one of them, so it doesn't get in the way of typing.",
            ShortcutRules.ProblemText(ShortcutRules.Check(P("Shift+K"), HotkeyAction.StackLeft, Current()), P("Shift+K")));

    [Fact]
    public void ProblemText_UsedByRibbonWin_NamesTheOtherAction() =>
        Assert.Equal("Ctrl + Alt + R is already used for “Change the width”. Pick a different shortcut, or change that one first.",
            ShortcutRules.ProblemText(ShortcutRules.Check(P("Ctrl+Alt+R"), HotkeyAction.StackLeft, Current()), P("Ctrl+Alt+R")));

    [Fact]
    public void ProblemText_WindowsReserved() =>
        Assert.Equal("Windows keeps Win + L for itself. Pick a different shortcut.",
            ShortcutRules.ProblemText(ShortcutRules.Check(P("Win+L"), HotkeyAction.StackLeft, Current()), P("Win+L")));

    [Fact]
    public void ProblemText_KnownAppClash_IsTheMockupWarning()
    {
        Assert.Equal("VS Code uses this for “Add cursor above”. RibbonWin will take it while it runs.",
            ShortcutRules.ProblemText(ShortcutRules.Check(P("Ctrl+Alt+Up"), HotkeyAction.FocusUp, Current()), P("Ctrl+Alt+Up")));
        Assert.Equal("JetBrains IDEs use this for “Settings”. RibbonWin will take it while it runs.",
            ShortcutRules.ProblemText(ShortcutRules.Check(P("Ctrl+Alt+S"), HotkeyAction.StackLeft, Current()), P("Ctrl+Alt+S")));
    }

    [Fact]
    public void ProblemText_None_IsNull() =>
        Assert.Null(ShortcutRules.ProblemText(ShortcutRules.Check(P("Ctrl+Alt+J"), HotkeyAction.StackLeft, Current()), P("Ctrl+Alt+J")));

    [Fact]
    public void TakenText_KeepsThePreviousShortcut()
    {
        Assert.Equal("Ctrl + Alt + X is taken by another app. Your previous shortcut still works.", ShortcutRules.TakenText(P("Ctrl+Alt+X")));
        Assert.Equal("Ctrl + Alt + X is taken by another app, so this shortcut doesn't work. Click to pick a different one.",
            ShortcutRules.InactiveText(P("Ctrl+Alt+X")));
        Assert.Contains("Use a letter, a number, an arrow, F1 to F24, [, ] or Backspace.", ShortcutRules.UnsupportedKeyText);
    }

    // ---- controls: labels and custom values ----

    [Fact]
    public void SlideDistance_NamesAndCustom()
    {
        Assert.Equal(["Short", "A bit short", "Normal", "A bit far", "Far"], Enumerable.Range(1, 5).Select(SettingsUi.SlideDistanceName));
        Assert.Equal("Normal", SettingsUi.SlideDistanceLabel(1.5));
        Assert.Equal("Custom (0.4)", SettingsUi.SlideDistanceLabel(0.4));
        Assert.Throws<ArgumentOutOfRangeException>(() => SettingsUi.SlideDistanceName(0));
    }

    [Fact]
    public void Gap_LabelAndCustom()
    {
        Assert.Equal(24, SettingsUi.GapMax);
        Assert.Equal("0 px", SettingsUi.GapLabel(0));
        Assert.Equal("24 px", SettingsUi.GapLabel(24));
        Assert.Equal("Custom (40 px)", SettingsUi.GapLabel(40));
        Assert.False(SettingsUi.GapIsCustom(24));
        Assert.True(SettingsUi.GapIsCustom(25));
    }

    [Fact]
    public void NewWindowWidth_OptionsAndCustom()
    {
        Assert.Equal([1.0 / 3, 0.5, 2.0 / 3, 1.0], SettingsUi.NewWidthValues);
        Assert.Null(SettingsUi.CustomLabel(0.5, SettingsUi.NewWidthValues));
        Assert.Equal("Custom (0.4)", SettingsUi.CustomLabel(0.4, SettingsUi.NewWidthValues));
        Assert.Equal("Custom (0.25)", SettingsUi.CustomLabel(0.25, SettingsUi.NewWidthValues)); // ¼ is a step chip, not a new-width option
    }

    [Fact]
    public void FractionNames()
    {
        Assert.Equal(["¼", "⅓", "½", "⅔", "¾", "Full"], SettingsUi.ChipValues.Select(SettingsUi.FractionName));
        Assert.Equal("0.6", SettingsUi.FractionName(0.6));
    }

    [Fact]
    public void CustomSteps_Label()
    {
        Assert.Null(SettingsUi.CustomStepsLabel([0.5, 1.0]));
        Assert.Equal("Custom (0.6)", SettingsUi.CustomStepsLabel([0.5, 0.6]));
        Assert.Equal("Custom (0.4, 0.6)", SettingsUi.CustomStepsLabel([0.4, 0.5, 0.6]));
    }

    // ---- status wording ----

    [Fact]
    public void Status_NoWindowsYet()
    {
        Assert.Equal("No windows tiled yet", StatusText.Summary(0, 0));
        Assert.Equal("No windows tiled yet", StatusText.Summary(0, 1));
        Assert.Equal("No windows tiled yet", StatusText.FlyoutSubtitle(paused: false, windows: 0));
        Assert.Equal("RibbonWin · No windows tiled yet", StatusText.Tooltip(paused: false, windows: 0, monitors: 0));
    }

    [Fact]
    public void Status_Banner()
    {
        Assert.Equal("5 windows on 1 monitor", StatusText.BannerSubtitle(paused: false, windows: 5, monitors: 1));
        Assert.Equal("Your windows are back where they were", StatusText.BannerSubtitle(paused: true, windows: 5, monitors: 1));
        Assert.Equal("Pause and put windows back", StatusText.PauseButton(paused: false));
        Assert.Equal("Resume tiling", StatusText.PauseButton(paused: true));
    }

    // ---- Apps page ----

    private static WindowFacts Facts(string process = "notepad", bool visible = true, bool caption = true, bool tool = false,
        bool owner = false, bool resizable = true, bool elevated = false, CloakKind cloak = CloakKind.None,
        bool pinned = false, bool minimized = false)
    {
        var desk = Guid.NewGuid();
        return new WindowFacts(1, visible, minimized, cloak, caption, tool, owner, false, resizable, false, process, "Cls",
            elevated, pinned ? Guid.Empty : desk, desk, true);
    }

    [Fact]
    public void IsAppWindow_OnlyVisibleCaptionedUnownedTitledWindows()
    {
        Assert.True(AppsList.IsAppWindow(Facts(), hasTitle: true));
        Assert.True(AppsList.IsAppWindow(Facts(minimized: true), hasTitle: true));
        Assert.False(AppsList.IsAppWindow(Facts(), hasTitle: false));
        Assert.False(AppsList.IsAppWindow(Facts(visible: false), hasTitle: true));
        Assert.False(AppsList.IsAppWindow(Facts(caption: false), hasTitle: true));
        Assert.False(AppsList.IsAppWindow(Facts(owner: true), hasTitle: true));
        Assert.False(AppsList.IsAppWindow(Facts(cloak: CloakKind.App), hasTitle: true));
        Assert.False(AppsList.IsAppWindow(Facts(process: ""), hasTitle: true));
    }

    [Fact]
    public void ReasonFor_TheEligibilityFacts()
    {
        Assert.Equal(CantTileReason.None, AppsList.ReasonFor(Facts(), selfElevated: false));
        Assert.Equal(CantTileReason.None, AppsList.ReasonFor(Facts(minimized: true), selfElevated: false));
        Assert.Equal(CantTileReason.FixedSize, AppsList.ReasonFor(Facts(resizable: false), selfElevated: false));
        Assert.Equal(CantTileReason.ToolWindow, AppsList.ReasonFor(Facts(tool: true), selfElevated: false));
        Assert.Equal(CantTileReason.Admin, AppsList.ReasonFor(Facts(elevated: true, resizable: false), selfElevated: false));
        Assert.Equal(CantTileReason.None, AppsList.ReasonFor(Facts(elevated: true), selfElevated: true));
        Assert.Equal(CantTileReason.Pinned, AppsList.ReasonFor(Facts(pinned: true), selfElevated: false));
    }

    [Fact]
    public void Build_GroupsByProcess_AndAddsIgnoredAppsThatAreNotRunning()
    {
        AppWindow W(string p, CantTileReason r = CantTileReason.None) => new(p, @"C:\x\" + p + ".exe", r);
        var rows = AppsList.Build(
            [W("chrome"), W("chrome"), W("chrome"), W("Code"), W("Spotify"), W("CalculatorApp", CantTileReason.FixedSize),
             W("RibbonWin"), W("explorer"), W("explorer", CantTileReason.ToolWindow)],
            ignore: ["spotify", "Slack", "Taskmgr", "Shell_TrayWnd", "RibbonWin"],
            hidden: ["RibbonWin"],
            system: ["Taskmgr", "Shell_TrayWnd", "RibbonWin"]);

        Assert.Equal(["chrome", "Code", "explorer", "Spotify", "Slack", "CalculatorApp"], rows.Select(r => r.ProcessName));
        var chrome = rows[0];
        Assert.Equal((AppRowKind.Running, 3, true, "3 windows"), (chrome.Kind, chrome.Windows, chrome.Tiled, chrome.Subtitle));
        Assert.Equal(@"C:\x\chrome.exe", chrome.ImagePath);
        Assert.Equal("1 window", rows[1].Subtitle);
        Assert.Equal(1, rows[2].Windows); // the tool window doesn't count
        var spotify = rows[3];
        Assert.Equal((AppRowKind.Running, false), (spotify.Kind, spotify.Tiled));
        var slack = rows[4];
        Assert.Equal((AppRowKind.NotRunning, false, "Not running", (string?)null), (slack.Kind, slack.Tiled, slack.Subtitle, slack.ImagePath));
        var calc = rows[5];
        Assert.Equal((AppRowKind.CantTile, CantTileReason.FixedSize, "Fixed size, never tiled"), (calc.Kind, calc.Reason, calc.Subtitle));
    }

    [Fact]
    public void ReasonText_AllReasons()
    {
        Assert.Equal("Fixed size, never tiled", AppsList.ReasonText(CantTileReason.FixedSize));
        Assert.Equal("Tool window, never tiled", AppsList.ReasonText(CantTileReason.ToolWindow));
        Assert.Equal("Runs as administrator, so it can't be tiled", AppsList.ReasonText(CantTileReason.Admin));
        Assert.Equal("Shown on all desktops, so it isn't tiled", AppsList.ReasonText(CantTileReason.Pinned));
    }

    // ---- an explicitly unbound shortcut ----

    [Fact]
    public void EmptyShortcut_IsNoShortcut_NotAnError_AndDefaultsDontRefillIt()
    {
        var dir = Path.Combine(Path.GetTempPath(), "rw-empty-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, "settings.json");
        try
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(path, "{\"version\": 2, \"hotkeys\": {\"stackLeft\": \"\"}}");
            var (loaded, error) = SettingsStore.Load(path, Settings.Defaults);
            Assert.Null(error);
            Assert.Equal("", loaded.Hotkeys["stackLeft"]); // kept unbound, not refilled with Ctrl+Alt+K
            var (ok, errors) = HotkeyParser.ParseAll(loaded.Hotkeys);
            Assert.False(ok.ContainsKey(HotkeyAction.StackLeft));
            Assert.Empty(errors);
            Assert.Empty(HotkeyParser.Unreadable(loaded.Hotkeys));
            Assert.True(HotkeyParser.IsUnbound("  "));
            Assert.False(HotkeyParser.IsUnbound("Ctrl+K"));

            SettingsStore.Save(path, loaded);
            Assert.Equal("", SettingsStore.Load(path, Settings.Defaults).Settings.Hotkeys["stackLeft"]);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void NotSavedText() =>
        Assert.Equal("This change couldn't be saved to the settings file. It applies until RibbonWin quits.", SettingsUi.NotSavedText);

    // ---- saving ----

    [Fact]
    public void Store_Save_ThenLoad_RoundTrips()
    {
        var dir = Path.Combine(Path.GetTempPath(), "rw-save-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, "settings.json");
        try
        {
            var s = Settings.Defaults with { Gap = 12, AltWheel = false, WidthSteps = [0.25, 0.5], Ignore = ["notepad"] };
            SettingsStore.Save(path, s);
            Assert.False(File.Exists(path + ".tmp"));
            var (loaded, error) = SettingsStore.Load(path, Settings.Defaults);
            Assert.Null(error);
            Assert.Equal(SettingsStore.Serialize(s), SettingsStore.Serialize(loaded));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}
