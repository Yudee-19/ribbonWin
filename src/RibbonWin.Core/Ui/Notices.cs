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

    /// <summary>
    /// Shortcuts in settings.json that can't be used (<see cref="HotkeyParser.Unreadable"/>): named in plain words,
    /// never with the parser's text.
    /// </summary>
    public static Notice ShortcutsUnreadable(IReadOnlyList<(string Name, string Value)> entries)
    {
        if (entries.Count == 0) throw new ArgumentException("Nothing is unreadable.", nameof(entries));
        if (entries.Count == 1)
        {
            var (name, value) = entries[0];
            return Action(name) is { } action
                ? new("A shortcut in your settings can't be used",
                    $"“{ShortcutRules.FriendlyName(action)}” is set to “{value}”, which isn't a shortcut RibbonWin understands. "
                    + "Set it again in Settings › Shortcuts.")
                : new("A shortcut in your settings can't be used",
                    $"Your settings have a shortcut for “{name}”, which isn't something RibbonWin does. "
                    + "Use Reset all to defaults in Settings › Shortcuts to clear it.");
        }
        var names = entries.Select(e => "“" + (Action(e.Name) is { } a ? ShortcutRules.FriendlyName(a) : e.Name) + "”").ToList();
        return new($"{entries.Count} shortcuts in your settings can't be used",
            $"{JoinAnd(names)} aren't set to shortcuts RibbonWin understands. Set them again in Settings › Shortcuts.");
    }

    /// <param name="error">An error from <see cref="SettingsStore.Load"/>; only its kind is shown, in plain words.</param>
    /// <param name="keepingPrevious">True on a reload (the previous settings stay); false at startup (defaults).</param>
    /// <param name="backupName">The file the unusable settings were copied to (settings.bad.json), if they were.</param>
    public static Notice SettingsUnreadable(string error, bool keepingPrevious, string? backupName = null) => new(
        "Your settings couldn't be read",
        $"{SettingsCause(error)} RibbonWin is {(keepingPrevious ? "keeping your previous" : "using the default")} settings for now. "
        + (backupName is null ? "" : $"Your file was copied to {backupName}. ")
        + "Change them in Settings, or use Reset all settings in Settings › Help.");

    /// <summary>After a settings migration: the shortcuts that moved to new defaults (shown once).</summary>
    public static Notice ShortcutsMoved(IReadOnlyList<MovedShortcut> moved)
    {
        if (moved.Count == 0) throw new ArgumentException("Nothing moved.", nameof(moved));
        var lines = moved.Select(m => $"{ShortcutRules.FriendlyName(m.Action)} is now {ShortcutRules.Display(m.To)}").ToList();
        return new("Some shortcuts changed",
            $"Some shortcuts changed to avoid clashes with other apps: {JoinAnd(lines)}. "
            + (moved.Count == 1 ? "You can change it in Settings › Shortcuts." : "You can change them in Settings › Shortcuts."));
    }

    /// <summary>
    /// Shortcuts that are Ctrl + Alt + a key which types a character on the active keyboard layout (AltGr is Ctrl + Alt):
    /// RibbonWin takes the key, so the character can't be typed while it runs.
    /// </summary>
    public static Notice AltGrShortcuts(IReadOnlyList<(HotkeyAction Action, Hotkey Key, string Typed)> clashes)
    {
        if (clashes.Count == 0) throw new ArgumentException("No clash.", nameof(clashes));
        if (clashes.Count == 1)
        {
            var (action, key, typed) = clashes[0];
            return new("A shortcut types a character on your keyboard",
                $"{ShortcutRules.AltGrText(key, typed)} To type it, pick a different shortcut for “{ShortcutRules.FriendlyName(action)}” "
                + "in Settings › Shortcuts.");
        }
        var parts = clashes.Select(c => $"{ShortcutRules.Display(c.Key)} types {c.Typed}").ToList();
        return new($"{clashes.Count} shortcuts type characters on your keyboard",
            $"On your keyboard, {JoinAnd(parts)}. RibbonWin will take them while it runs. "
            + "To type them, pick different shortcuts in Settings › Shortcuts.");
    }

    public static Notice SettingsFileDidNotOpen(string path) =>
        new("The settings file didn't open", $"Windows couldn't open it. You can open it yourself: {path}");

    /// <param name="folder">The settings folder.</param>
    public static Notice SettingsNotSaved(string folder) => new("Your change couldn't be saved",
        $"It applies until RibbonWin quits. Check that you can write to {folder}, then change the setting again.");

    public static Notice StartWithWindowsFailed(string reason) =>
        new("Start with Windows didn't change", $"{Sentence(reason)} Try again in Settings.");

    /// <summary>Packaged: the user turned RibbonWin off in Task Manager › Startup apps; Windows lets only them undo it.</summary>
    public static Notice StartWithWindowsOffInTaskManager { get; } = new("Start with Windows is off in Task Manager",
        "Only you can turn it back on there: open Task Manager › Startup apps, select RibbonWin and choose Enable.");

    /// <param name="on">What the policy holds it at.</param>
    public static Notice StartWithWindowsSetByPolicy(bool on) => new("Start with Windows is set by your organization",
        on
            ? "Your organization's policy starts RibbonWin with Windows, so it can't be turned off here."
            : "Your organization's policy doesn't let RibbonWin start with Windows, so it can't be turned on here.");

    private static HotkeyAction? Action(string name) =>
        Enum.TryParse<HotkeyAction>(name, ignoreCase: true, out var a) && Enum.IsDefined(a) ? a : null;

    /// <summary>
    /// Where to find RibbonWin: Windows 11 puts a new tray icon in the overflow (^), and a second launch from Start opens
    /// Settings (decision 4).
    /// </summary>
    public const string FindTheIcon =
        "Click ^ next to the clock if you don't see the RibbonWin icon — or open RibbonWin from Start (it opens Settings).";

    /// <summary>
    /// The welcome tour's Start tiling (mockup toast). Paused when "Tile the windows that are open now" was off.
    /// </summary>
    /// <param name="pauseShortcut">The pause shortcut's display text, or null when it has none.</param>
    public static Notice TourDone(bool paused, string? pauseShortcut) => paused
        ? new("RibbonWin is paused",
            "Your windows stay where they are. To start tiling, click the RibbonWin icon in the tray"
            + (pauseShortcut is null ? ". " : $" or press {pauseShortcut}. ") + FindTheIcon)
        : new("RibbonWin is on", "Your windows are in the strip. " + FindTheIcon);

    /// <summary>The SettingsStore error kinds: "Invalid 'field'..." (validation), could not write, could not read.</summary>
    private static string SettingsCause(string error)
    {
        var field = System.Text.RegularExpressions.Regex.Match(error, @"^Invalid '(\w+)'");
        if (field.Success)
        {
            return field.Groups[1].Value switch
            {
                "gap" => "The gap between windows in the settings file is out of range.",
                "edgeSliver" => "The edge sliver in the settings file is out of range.",
                "widthSteps" => "The widths for the resize shortcut in the settings file aren't valid.",
                "defaultWidth" => "The new window width in the settings file is out of range.",
                "gestureSensitivity" => "The slide distance in the settings file is out of range.",
                _ => "A value in the settings file is out of range.",
            };
        }
        return error.StartsWith("Could not write", StringComparison.Ordinal)
            ? "The settings file couldn't be created."
            : "The settings file has a mistake, or another app is holding it.";
    }

    private static string Sentence(string s)
    {
        s = s.Trim();
        return s.Length == 0 || s[^1] is '.' or '!' or '?' ? s : s + ".";
    }

    private static string JoinAnd(IReadOnlyList<string> items) =>
        items.Count == 1 ? items[0] : string.Join(", ", items.Take(items.Count - 1)) + " and " + items[^1];
}
