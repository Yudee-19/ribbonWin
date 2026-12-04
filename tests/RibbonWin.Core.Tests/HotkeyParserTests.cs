using RibbonWin.Core;
using Xunit;

namespace RibbonWin.Core.Tests;

public class HotkeyParserTests
{
    [Fact]
    public void Parse_CtrlAltRight()
    {
        Assert.True(HotkeyParser.TryParse("Ctrl+Alt+Right", out var hk, out var err));
        Assert.Null(err);
        Assert.Equal(new Hotkey(KeyModifiers.Ctrl | KeyModifiers.Alt, 0x27), hk);
    }

    [Fact]
    public void Parse_CaseInsensitiveWithSpaces()
    {
        Assert.True(HotkeyParser.TryParse(" ctrl + alt + r ", out var hk, out _));
        Assert.Equal(new Hotkey(KeyModifiers.Ctrl | KeyModifiers.Alt, 0x52), hk);
    }

    [Fact]
    public void Parse_NoModifier_Fails()
    {
        Assert.False(HotkeyParser.TryParse("Right", out _, out var err));
        Assert.False(string.IsNullOrEmpty(err));
    }

    [Fact]
    public void Parse_UnknownKey_Fails()
    {
        Assert.False(HotkeyParser.TryParse("Ctrl+Banana", out _, out var err));
        Assert.False(string.IsNullOrEmpty(err));
    }

    [Fact]
    public void Parse_TwoKeys_Fails()
    {
        Assert.False(HotkeyParser.TryParse("Ctrl+A+B", out _, out var err));
        Assert.False(string.IsNullOrEmpty(err));
    }

    [Theory]
    [InlineData("Win+Shift+F24", KeyModifiers.Win | KeyModifiers.Shift, 0x87u)]
    [InlineData("Control+5", KeyModifiers.Ctrl, 0x35u)]
    [InlineData("Alt+Down", KeyModifiers.Alt, 0x28u)]
    public void Parse_OtherForms(string text, KeyModifiers mods, uint vk)
    {
        Assert.True(HotkeyParser.TryParse(text, out var hk, out _));
        Assert.Equal(new Hotkey(mods, vk), hk);
    }

    [Fact]
    public void ParseAll_OneBadEntry_OthersStillParse()
    {
        var map = new Dictionary<string, string>
        {
            ["focusLeft"] = "Ctrl+Alt+Left",
            ["focusRight"] = "Nope",
            ["cycleWidth"] = "ctrl+alt+r",
            ["bogusAction"] = "Ctrl+Alt+X",
        };
        var (ok, errors) = HotkeyParser.ParseAll(map);
        Assert.Equal(2, ok.Count);
        Assert.Equal(new Hotkey(KeyModifiers.Ctrl | KeyModifiers.Alt, 0x25), ok[HotkeyAction.FocusLeft]);
        Assert.True(ok.ContainsKey(HotkeyAction.CycleWidth));
        Assert.Equal(2, errors.Count);
        Assert.Contains(errors, e => e.Contains("focusRight"));
        Assert.Contains(errors, e => e.Contains("bogusAction"));
    }

    [Fact]
    public void ParseAll_Defaults_AllParse()
    {
        var (ok, errors) = HotkeyParser.ParseAll(Settings.Defaults.Hotkeys);
        Assert.Empty(errors);
        Assert.Equal(Enum.GetValues<HotkeyAction>().Length, ok.Count);
    }

    [Fact]
    public void Parse_Brackets_Backspace()
    {
        Assert.True(HotkeyParser.TryParse("Ctrl+Alt+Shift+[", out var a, out _));
        Assert.Equal(0xDBu, a.VirtualKey);
        Assert.True(HotkeyParser.TryParse("Ctrl+Alt+Shift+]", out var b, out _));
        Assert.Equal(0xDDu, b.VirtualKey);
        Assert.True(HotkeyParser.TryParse("Ctrl+Alt+Shift+Backspace", out var c, out _));
        Assert.Equal(0x08u, c.VirtualKey);
    }

    [Fact]
    public void Defaults_ParseAll_NoDuplicates()
    {
        var (ok, errors) = HotkeyParser.ParseAll(Settings.Defaults.Hotkeys);
        Assert.Empty(errors);
        Assert.Equal(ok.Count, ok.Values.Distinct().Count());
        Assert.Equal(19, ok.Count);
    }
}
