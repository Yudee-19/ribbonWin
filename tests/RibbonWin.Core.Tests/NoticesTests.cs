using RibbonWin.Core;
using RibbonWin.Core.Ui;
using Xunit;

namespace RibbonWin.Core.Tests;

public sealed class NoticesTests
{
    private static Hotkey P(string s)
    {
        Assert.True(HotkeyParser.TryParse(s, out var h, out _));
        return h;
    }

    [Fact]
    public void OneShortcutTaken_NamesTheKeyTheActionAndTheFix()
    {
        var n = Notices.ShortcutsTaken([(HotkeyAction.StackLeft, P("Ctrl+Alt+S"))]);
        Assert.Equal("Ctrl + Alt + S is taken", n.Title);
        Assert.Equal("Another app already uses it, so “Stack into the left column” has no shortcut. "
            + "Pick a different shortcut in Settings › Shortcuts.", n.Body);
    }

    [Fact]
    public void SeveralShortcutsTaken_ListsThemAll()
    {
        var n = Notices.ShortcutsTaken([(HotkeyAction.StackLeft, P("Ctrl+Alt+S")), (HotkeyAction.FocusUp, P("Ctrl+Alt+Up"))]);
        Assert.Equal("2 shortcuts are taken", n.Title);
        Assert.Equal("Other apps already use Ctrl + Alt + S and Ctrl + Alt + ↑. "
            + "Pick different shortcuts in Settings › Shortcuts.", n.Body);
    }

    [Fact]
    public void ThreeTaken_CommaList()
    {
        var n = Notices.ShortcutsTaken([(HotkeyAction.StackLeft, P("Ctrl+Alt+S")), (HotkeyAction.FocusUp, P("Ctrl+Alt+Up")),
            (HotkeyAction.FocusDown, P("Ctrl+Alt+Down"))]);
        Assert.Contains("Ctrl + Alt + S, Ctrl + Alt + ↑ and Ctrl + Alt + ↓", n.Body);
    }

    [Fact]
    public void NothingTaken_Throws() =>
        Assert.Throws<ArgumentException>(() => Notices.ShortcutsTaken([]));

    [Fact]
    public void UnreadableShortcut_NamesTheActionInPlainWords()
    {
        var one = Notices.ShortcutsUnreadable([("focusUp", "Ctrl+Upp")]);
        Assert.Equal("A shortcut in your settings can't be used", one.Title);
        Assert.Equal("“Move up in a stack” is set to “Ctrl+Upp”, which isn't a shortcut RibbonWin understands. "
            + "Set it again in Settings › Shortcuts.", one.Body);
    }

    [Fact]
    public void UnreadableShortcuts_ListsThemAll()
    {
        var two = Notices.ShortcutsUnreadable([("focusUp", "Ctrl+Upp"), ("STACKLEFT", "K")]);
        Assert.Equal("2 shortcuts in your settings can't be used", two.Title);
        Assert.Equal("“Move up in a stack” and “Stack into the left column” aren't set to shortcuts RibbonWin understands. "
            + "Set them again in Settings › Shortcuts.", two.Body);
    }

    [Fact]
    public void UnreadableShortcut_UnknownAction()
    {
        var n = Notices.ShortcutsUnreadable([("dance", "Ctrl+D")]);
        Assert.Equal("Your settings have a shortcut for “dance”, which isn't something RibbonWin does. "
            + "Use Reset all to defaults in Settings › Shortcuts to clear it.", n.Body);
    }

    [Fact]
    public void NothingUnreadable_Throws() =>
        Assert.Throws<ArgumentException>(() => Notices.ShortcutsUnreadable([]));

    [Fact]
    public void SettingsUnreadable_SaysWhatIsUsedAndTheFix()
    {
        var start = Notices.SettingsUnreadable("Invalid 'gap' (150): must be between 0 and 100.", keepingPrevious: false);
        Assert.Equal("Your settings couldn't be read", start.Title);
        Assert.Equal("The gap between windows in the settings file is out of range. RibbonWin is using the default settings for now. "
            + "Change them in Settings, or use Reset all settings in Settings › Help.", start.Body);

        var reload = Notices.SettingsUnreadable("Invalid 'gap' (150): must be between 0 and 100.", keepingPrevious: true);
        Assert.Contains("RibbonWin is keeping your previous settings for now.", reload.Body);
    }

    [Fact]
    public void SettingsUnreadable_NoRawParserText()
    {
        var parse = Notices.SettingsUnreadable(
            @"Could not read settings file C:\x\settings.json: 'i' is an invalid start of a value. LineNumber: 3 | BytePositionInLine: 9.",
            keepingPrevious: false);
        Assert.StartsWith("The settings file has a mistake, or another app is holding it. ", parse.Body);
        Assert.DoesNotContain("LineNumber", parse.Body);

        Assert.StartsWith("The settings file couldn't be created. ",
            Notices.SettingsUnreadable(@"Could not write default settings to C:\x\settings.json: denied", false).Body);
        Assert.StartsWith("The widths for the resize shortcut in the settings file aren't valid. ",
            Notices.SettingsUnreadable("Invalid 'widthSteps': must not be empty.", false).Body);
        Assert.StartsWith("The slide distance in the settings file is out of range. ",
            Notices.SettingsUnreadable("Invalid 'gestureSensitivity' (9): must be between 0.25 and 5.", false).Body);
        Assert.StartsWith("The new window width in the settings file is out of range. ",
            Notices.SettingsUnreadable("Invalid 'defaultWidth' (2): must be greater than 0 and at most 1.", false).Body);
        Assert.StartsWith("The edge sliver in the settings file is out of range. ",
            Notices.SettingsUnreadable("Invalid 'edgeSliver' (0): must be between 1 and 200.", false).Body);
    }

    [Fact]
    public void SettingsUnreadable_CoversEveryStoreError()
    {
        // Every error SettingsStore can return gets plain words: no file path, no exception or validator text.
        var dir = Path.Combine(Path.GetTempPath(), "rw-notice-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            foreach (var json in new[] { "{ nope", "null", "{\"gap\": 500}", "{\"widthSteps\": [0.5, 0.3]}" })
            {
                var path = Path.Combine(dir, "settings.json");
                File.WriteAllText(path, json);
                var (_, error) = SettingsStore.Load(path, Settings.Defaults);
                Assert.NotNull(error);
                var body = Notices.SettingsUnreadable(error!, false).Body;
                Assert.DoesNotContain(dir, body);
                Assert.DoesNotContain("Invalid", body);
                Assert.DoesNotContain("must be", body);
            }
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void SettingsFileDidNotOpen_GivesThePath()
    {
        var n = Notices.SettingsFileDidNotOpen(@"C:\x\settings.json");
        Assert.Equal("The settings file didn't open", n.Title);
        Assert.Equal(@"Windows couldn't open it. You can open it yourself: C:\x\settings.json", n.Body);
    }

    [Fact]
    public void SettingsNotSaved_StatesTheFix()
    {
        var n = Notices.SettingsNotSaved(@"C:\x");
        Assert.Equal("Your change couldn't be saved", n.Title);
        Assert.Equal(@"It applies until RibbonWin quits. Check that you can write to C:\x, then change the setting again.", n.Body);
    }

    [Fact]
    public void WindowsSwipes_StatesTheWindowsSettingToChange()
    {
        var n = Notices.WindowsSwipesOn;
        Assert.Equal("Windows' three-finger swipes are on", n.Title);
        Assert.Equal("They would fire along with RibbonWin's. Turn them off in Windows Settings › Bluetooth & devices › "
            + "Touchpad › Three-finger gestures › Swipes: Nothing.", n.Body);
    }

    [Fact]
    public void StartWithWindowsFailed_StatesTheFix()
    {
        var n = Notices.StartWithWindowsFailed("Access is denied.");
        Assert.Equal("Start with Windows didn't change", n.Title);
        Assert.Equal("Access is denied. Try again in Settings.", n.Body);
    }

    [Fact]
    public void MissingFullStop_IsAdded()
    {
        var n = Notices.StartWithWindowsFailed("Access is denied");
        Assert.Equal("Access is denied. Try again in Settings.", n.Body);
    }
}
