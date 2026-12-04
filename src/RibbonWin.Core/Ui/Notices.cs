namespace RibbonWin.Core.Ui;

/// <summary>A notification: a short title, then a body in plain words that always ends with the fix.</summary>
public sealed record Notice(string Title, string Body);

/// <summary>The copy of every notification RibbonWin shows.</summary>
public static class Notices
{
    public static readonly Notice WindowsSwipesOn = new(
        "Windows' three-finger swipes are on",
        "They would fire along with RibbonWin's. Turn them off in Windows Settings › Bluetooth & devices › "
        + "Touchpad › Three-finger gestures › Swipes: Nothing.");

    /// <summary>Shortcuts Windows refused because another app registered them first.</summary>
    public static Notice ShortcutsTaken(IReadOnlyList<(HotkeyAction Action, Hotkey Key)> taken)
    {
        if (taken.Count == 0) throw new ArgumentException("Nothing is taken.", nameof(taken));
        if (taken.Count == 1)
        {
            var (action, key) = taken[0];
            return new($"{ShortcutRules.Display(key)} is taken",
                $"Another app already uses it, so “{ShortcutRules.FriendlyName(action)}” has no shortcut. "
                + "Pick a different shortcut in Settings › Shortcuts.");
        }
        return new($"{taken.Count} shortcuts are taken",
            $"Other apps already use {JoinAnd(taken.Select(t => ShortcutRules.Display(t.Key)).ToList())}. "
            + "Pick different shortcuts in Settings › Shortcuts.");
    }

    /// <summary>Shortcuts in settings.json that don't parse (each error names the action and the value).</summary>
    public static Notice ShortcutsUnreadable(IReadOnlyList<string> errors)
    {
        if (errors.Count == 0) throw new ArgumentException("No errors.", nameof(errors));
        var text = string.Join(" ", errors.Select(Sentence));
        return errors.Count == 1
            ? new("A shortcut in your settings can't be used", $"{text} Set it again in Settings › Shortcuts.")
            : new($"{errors.Count} shortcuts in your settings can't be used", $"{text} Set them again in Settings › Shortcuts.");
    }

    /// <param name="keepingPrevious">True on a reload (the previous settings stay); false at startup (defaults).</param>
    public static Notice SettingsUnreadable(string error, bool keepingPrevious) => new(
        "Your settings couldn't be read",
        $"{Sentence(error)} RibbonWin is {(keepingPrevious ? "keeping your previous" : "using the default")} settings for now. "
        + "Change them in Settings, or use Reset all settings in Settings › Help.");

    public static Notice StartWithWindowsFailed(string reason) =>
        new("Start with Windows didn't change", $"{Sentence(reason)} Try again in Settings.");

    private static string Sentence(string s)
    {
        s = s.Trim();
        return s.Length == 0 || s[^1] is '.' or '!' or '?' ? s : s + ".";
    }

    private static string JoinAnd(IReadOnlyList<string> items) =>
        items.Count == 1 ? items[0] : string.Join(", ", items.Take(items.Count - 1)) + " and " + items[^1];
}
