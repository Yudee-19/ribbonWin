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
internal sealed class ShortcutsModel(SettingsSession session, Func<Hotkey, string?>? typedBy = null)
{
    /// <summary>What a Ctrl + Alt key types on the active keyboard layout (AltGr), or null.</summary>
    private readonly Func<Hotkey, string?> _typedBy = typedBy ?? Win32.KeyboardLayout.TypedBy;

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

    /// <summary>The action has no shortcut on purpose (an empty value; shown as "Not set", no warning).</summary>
    public bool IsUnbound(HotkeyAction action) => HotkeyParser.IsUnbound(StoredText(action));

    /// <summary>
    /// A lasting problem with the saved shortcut (unreadable, taken by another app, a known app clash, or a character
    /// it types on this keyboard).
    /// </summary>
    public string? WarningFor(HotkeyAction action)
    {
        if (IsUnbound(action)) return null;
        if (KeyOf(action) is not { } key) return "This shortcut can't be read. Click to set it again.";
        if (!C.IsShortcutActive(action)) return ShortcutRules.InactiveText(key);
        return Warnings(ShortcutRules.Check(key, action, CurrentMap()), key);
    }

    /// <summary>The non-blocking warnings for a shortcut: a known app clash and an AltGr character, or null.</summary>
    private string? Warnings(ShortcutCheck check, Hotkey key)
    {
        var clash = check.Problem == ShortcutProblem.KnownAppClash ? ShortcutRules.ProblemText(check, key) : null;
        var altGr = ShortcutRules.IsAltGrCombo(key) ? ShortcutRules.AltGrText(key, _typedBy(key)) : null;
        return clash is null ? altGr : altGr is null ? clash : clash + " " + altGr;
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
        var warning = Warnings(check, candidate);
        if (KeyOf(action) == candidate) return new(true, false, warning);

        var name = KeyName(action);
        // No previous value: keep it explicitly unbound (""), so the defaults don't refill it on the next load.
        var previous = S.Hotkeys.GetValueOrDefault(name) ?? "";
        var result = session.Save(S with { Hotkeys = With(S.Hotkeys, name, text) });
        if (!result.Taken.Any(t => t.Action == action))
            return result.Saved ? new(true, false, warning) : new(true, false, SettingsUi.NotSavedText);

        session.Save(S with { Hotkeys = With(S.Hotkeys, name, previous) });
        Log.Info($"{text} for {action} is taken by another app; kept {(previous.Length > 0 ? previous : "no shortcut")}.");
        return new(false, false, ShortcutRules.TakenText(candidate));
    }

    /// <summary>False when settings.json couldn't be written (the defaults still apply this run).</summary>
    public bool ResetAll() => session.Save(S with { Hotkeys = Settings.Defaults.Hotkeys }).Saved;

    private string? StoredText(HotkeyAction action) => S.Hotkeys.GetValueOrDefault(KeyName(action));

    private Dictionary<HotkeyAction, Hotkey> CurrentMap() => HotkeyParser.ParseAll(S.Hotkeys).Ok;

    /// <summary>The settings key of an action, as stored ("focusLeft"), so a differently-cased entry is replaced, not duplicated.</summary>
    private string KeyName(HotkeyAction action) =>
        S.Hotkeys.Keys.FirstOrDefault(k => string.Equals(k, action.ToString(), StringComparison.OrdinalIgnoreCase))
        ?? char.ToLowerInvariant(action.ToString()[0]) + action.ToString()[1..];

    private static Dictionary<string, string> With(Dictionary<string, string> hotkeys, string name, string value) =>
        new(hotkeys) { [name] = value };
}
