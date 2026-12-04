using RibbonWin.Core;
using RibbonWin.Core.Ui;

namespace RibbonWin.Ui.Preferences;

/// <summary>What happened to a recorded shortcut.</summary>
/// <param name="Saved">True when the new shortcut is in use; false when it was refused or Windows refused it.</param>
/// <param name="KeepListening">A problem the user can fix by pressing other keys right away.</param>
/// <param name="Message">What the row says (a warning even when saved, for a known app clash); null for nothing.</param>
internal sealed record RecordResult(bool Saved, bool KeepListening, string? Message);

/// <summary>
/// Settings › Shortcuts: every action in plain words, recording a new shortcut with <see cref="ShortcutRules"/>, and
/// keeping the previous shortcut when Windows refuses the new one.
/// </summary>
internal sealed class ShortcutsModel(SettingsSession session)
{
    /// <summary>The list order: moving around, moving windows, stacks, the rest, then the layouts.</summary>
    public static readonly HotkeyAction[] Order =
    [
        HotkeyAction.FocusLeft, HotkeyAction.FocusRight, HotkeyAction.FocusUp, HotkeyAction.FocusDown,
        HotkeyAction.MoveLeft, HotkeyAction.MoveRight, HotkeyAction.CycleWidth, HotkeyAction.StackLeft, HotkeyAction.Unstack,
        HotkeyAction.SendToNextMonitor, HotkeyAction.TogglePause,
        HotkeyAction.LayoutTwo, HotkeyAction.LayoutThree, HotkeyAction.LayoutStackLeft, HotkeyAction.LayoutStackRight,
        HotkeyAction.LayoutFour, HotkeyAction.LayoutFive, HotkeyAction.LayoutSix, HotkeyAction.LayoutBack,
    ];

    private IUiController C => session.Controller;
    private Settings S => session.Current;

    public Hotkey? KeyOf(HotkeyAction action) => SettingsSession.StoredShortcut(S, action);

    /// <summary>A lasting problem with the saved shortcut (unreadable, taken by another app, or a known app clash).</summary>
    public string? WarningFor(HotkeyAction action)
    {
        if (KeyOf(action) is not { } key) return "This shortcut can't be read. Click to set it again.";
        if (!C.IsShortcutActive(action)) return ShortcutRules.InactiveText(key);
        var check = ShortcutRules.Check(key, action, CurrentMap());
        return check.Problem == ShortcutProblem.KnownAppClash ? ShortcutRules.ProblemText(check, key) : null;
    }

    /// <summary>No shortcut fires while one is being recorded, so the keys reach the Settings window.</summary>
    public void StartRecording() => C.SuspendHotkeys(true);

    public void StopRecording() => C.SuspendHotkeys(false);

    /// <summary>
    /// The user pressed <paramref name="candidate"/> for <paramref name="action"/>. Blocking problems are refused (keep
    /// listening); a known app clash is saved with its warning. If Windows then refuses the new shortcut, the previous
    /// one is put back and kept working. Recording must already be stopped (hotkeys registered again).
    /// </summary>
    public RecordResult Record(HotkeyAction action, Hotkey candidate)
    {
        if (HotkeyParser.Format(candidate) is not { } text) return new(false, true, ShortcutRules.UnsupportedKeyText);
        var check = ShortcutRules.Check(candidate, action, CurrentMap());
        if (check.Blocking) return new(false, true, ShortcutRules.ProblemText(check, candidate));
        var warning = check.Problem == ShortcutProblem.KnownAppClash ? ShortcutRules.ProblemText(check, candidate) : null;
        if (KeyOf(action) == candidate) return new(true, false, warning);

        var name = KeyName(action);
        S.Hotkeys.TryGetValue(name, out var previous);
        var taken = session.Save(S with { Hotkeys = With(S.Hotkeys, name, text) });
        if (!taken.Any(t => t.Action == action)) return new(true, false, warning);

        session.Save(S with { Hotkeys = With(S.Hotkeys, name, previous) });
        Log.Info($"{text} for {action} is taken by another app; kept {previous ?? "no shortcut"}.");
        return new(false, false, ShortcutRules.TakenText(candidate));
    }

    public void ResetAll() => session.Save(S with { Hotkeys = Settings.Defaults.Hotkeys });

    private Dictionary<HotkeyAction, Hotkey> CurrentMap() => HotkeyParser.ParseAll(S.Hotkeys).Ok;

    /// <summary>The settings key of an action, as stored ("focusLeft"), so a differently-cased entry is replaced, not duplicated.</summary>
    private string KeyName(HotkeyAction action) =>
        S.Hotkeys.Keys.FirstOrDefault(k => string.Equals(k, action.ToString(), StringComparison.OrdinalIgnoreCase))
        ?? char.ToLowerInvariant(action.ToString()[0]) + action.ToString()[1..];

    private static Dictionary<string, string> With(Dictionary<string, string> hotkeys, string name, string? value)
    {
        var copy = new Dictionary<string, string>(hotkeys);
        if (value is null) copy.Remove(name); else copy[name] = value;
        return copy;
    }
}
