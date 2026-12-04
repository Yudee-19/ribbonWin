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
    public void UnreadableShortcuts_StatesTheFix()
    {
        var one = Notices.ShortcutsUnreadable(["focusUp: Unknown key 'Upp' in hotkey 'Ctrl+Upp'."]);
        Assert.Equal("A shortcut in your settings can't be used", one.Title);
        Assert.Equal("focusUp: Unknown key 'Upp' in hotkey 'Ctrl+Upp'. Set it again in Settings › Shortcuts.", one.Body);

        var two = Notices.ShortcutsUnreadable(["a.", "b."]);
        Assert.Equal("2 shortcuts in your settings can't be used", two.Title);
        Assert.Equal("a. b. Set them again in Settings › Shortcuts.", two.Body);
    }

    [Fact]
    public void SettingsUnreadable_SaysWhatIsUsedAndTheFix()
    {
        var start = Notices.SettingsUnreadable("Gap must be 0 to 200.", keepingPrevious: false);
        Assert.Equal("Your settings couldn't be read", start.Title);
        Assert.Equal("Gap must be 0 to 200. RibbonWin is using the default settings for now. "
            + "Change them in Settings, or use Reset all settings in Settings › Help.", start.Body);

        var reload = Notices.SettingsUnreadable("Gap must be 0 to 200.", keepingPrevious: true);
        Assert.Contains("RibbonWin is keeping your previous settings for now.", reload.Body);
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
