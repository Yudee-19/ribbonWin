using RibbonWin.Core;
using RibbonWin.Core.Ui;
using Xunit;

namespace RibbonWin.Core.Tests;

public sealed class UiRulesTests
{
    private static Dictionary<HotkeyAction, Hotkey> Current() =>
        HotkeyParser.ParseAll(Settings.Defaults.Hotkeys).Ok;

    private static Hotkey P(string s)
    {
        Assert.True(HotkeyParser.TryParse(s, out var h, out _));
        return h;
    }

    [Fact]
    public void Check_NoModifier()
    {
        var r = ShortcutRules.Check(new Hotkey(KeyModifiers.None, 'K'), HotkeyAction.StackLeft, Current());
        Assert.False(r.Ok);
        Assert.Equal(ShortcutProblem.NoModifier, r.Problem);
    }

    [Fact]
    public void Check_UsedByOtherAction()
    {
        var r = ShortcutRules.Check(P("Ctrl+Alt+R"), HotkeyAction.StackLeft, Current());
        Assert.Equal(ShortcutProblem.UsedByRibbonWin, r.Problem);
        Assert.Equal(HotkeyAction.CycleWidth, r.UsedBy);
        // Its own current key is fine.
        Assert.True(ShortcutRules.Check(P("Ctrl+Alt+R"), HotkeyAction.CycleWidth, Current()).Ok);
        Assert.True(ShortcutRules.Check(P("Ctrl+Alt+J"), HotkeyAction.CycleWidth, Current()).Ok);
    }

    [Fact]
    public void Check_VsCodeClash()
    {
        var r = ShortcutRules.Check(P("Ctrl+Alt+Up"), HotkeyAction.FocusUp, Current());
        Assert.False(r.Ok);
        Assert.Equal(ShortcutProblem.KnownAppClash, r.Problem);
        Assert.Equal("VS Code", r.AppName);
        Assert.Equal("Add cursor above", r.What);
        Assert.Equal("JetBrains IDEs", ShortcutRules.Check(P("Ctrl+Alt+S"), HotkeyAction.Unstack, Current()).AppName);
        Assert.Equal(ShortcutProblem.KnownAppClash, ShortcutRules.Check(new Hotkey(KeyModifiers.Ctrl | KeyModifiers.Alt, 0x2E), HotkeyAction.Unstack, Current()).Problem);
        Assert.Equal(ShortcutProblem.KnownAppClash, ShortcutRules.Check(P("Win+L"), HotkeyAction.Unstack, Current()).Problem);
    }

    [Fact]
    public void Display_And_FriendlyName()
    {
        Assert.Equal("Ctrl + Alt + Shift + ↑", ShortcutRules.Display(P("Ctrl+Alt+Shift+Up")));
        Assert.Equal("Ctrl + Alt + Shift + Backspace", ShortcutRules.Display(P("Ctrl+Alt+Shift+Backspace")));
        Assert.Equal("Ctrl + Alt + Shift + [", ShortcutRules.Display(P("Ctrl+Alt+Shift+[")));
        Assert.Equal("Ctrl + Alt + K", ShortcutRules.Display(P("Ctrl+Alt+K")));
        foreach (var a in Enum.GetValues<HotkeyAction>())
            Assert.False(string.IsNullOrWhiteSpace(ShortcutRules.FriendlyName(a)));
        Assert.Equal("Back to the strip", ShortcutRules.FriendlyName(HotkeyAction.LayoutBack));
    }

    [Fact]
    public void Sensitivity_RoundTrip_AndCustom()
    {
        for (var step = 1; step <= 5; step++)
            Assert.Equal(step, SettingsUi.StepForSensitivity(SettingsUi.SensitivityForStep(step)));
        Assert.Equal(1.5, SettingsUi.SensitivityForStep(3));
        Assert.Equal(0, SettingsUi.StepForSensitivity(1.3));
    }

    [Fact]
    public void WidthChips_ShowsStateAndCustom()
    {
        var c = SettingsUi.WidthChips([1.0 / 3, 0.5, 0.6, 1.0]);
        Assert.Equal([false, true, true, false, false, true], c.On);
        Assert.Equal([0.6], c.Custom);
    }

    [Fact]
    public void Toggle_LastChip_ReturnsNull()
    {
        Assert.Null(SettingsUi.Toggle([0.5], 0.5));
        Assert.Equal([0.25, 0.5], SettingsUi.Toggle([0.5], 0.25)!);
        Assert.Equal([0.5, 0.6], SettingsUi.Toggle([0.5, 0.6, 1.0], 1.0)!);
    }

    [Fact]
    public void CustomLabel()
    {
        Assert.Null(SettingsUi.CustomLabel(0.5, [0.25, 0.5]));
        Assert.Equal("Custom (0.6)", SettingsUi.CustomLabel(0.6, [0.25, 0.5]));
    }

    [Fact]
    public void SetTiled_AddsRemoves_CaseInsensitive()
    {
        var ign = new[] { "RibbonWin", "Taskmgr" };
        Assert.Equal(["RibbonWin", "Taskmgr", "notepad"], SettingsUi.SetTiled(ign, "notepad", false));
        Assert.Equal(ign, SettingsUi.SetTiled(ign, "TASKMGR", false)); // no duplicate
        Assert.Equal(["RibbonWin"], SettingsUi.SetTiled(ign, "taskmgr", true));
        Assert.Equal(ign, SettingsUi.SetTiled(ign, "notepad", true));
    }

    [Fact]
    public void Diagnostics_RedactsTitles()
    {
        var lines = new[]
        {
            "12:00:01 INFO managed hwnd=0x1A2B title=Inbox - secret@mail.com - Outlook  class=Chrome_WidgetWin_1",
            "12:00:02 INFO 0x00010A2C  chrome  [Chrome_WidgetWin_1]  \"Bank statement - Chrome\"  visible",
            "12:00:03 INFO title=Last field with spaces",
            "12:00:04 INFO Gestures on.",
        };
        var text = Diagnostics.Build(["1920x1080 primary"], "Precision Touchpad", "{ }", "1.2.3", lines);
        Assert.DoesNotContain("secret", text);
        Assert.DoesNotContain("Bank statement", text);
        Assert.DoesNotContain("Last field", text);
        Assert.Contains("title=[title]  class=Chrome_WidgetWin_1", text);
        Assert.Contains("[Chrome_WidgetWin_1]  [title]  visible", text);
        Assert.Contains("Gestures on.", text);
        Assert.Contains("1.2.3", text);
        Assert.Contains("1920x1080 primary", text);
    }

    [Fact]
    public void Readiness_States()
    {
        Assert.Equal(ReadinessState.Ready, Readiness.For(true, false));
        Assert.Equal(ReadinessState.WindowsSwipesOn, Readiness.For(true, true));
        Assert.Equal(ReadinessState.NoTouchpad, Readiness.For(false, false));
    }
}
