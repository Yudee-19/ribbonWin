using System.Globalization;

namespace RibbonWin.Core.Ui;

public enum ShortcutProblem { None, NoModifier, UsedByRibbonWin, KnownAppClash, WindowsReserved }

/// <param name="UsedBy">Set for <see cref="ShortcutProblem.UsedByRibbonWin"/>.</param>
/// <param name="AppName">Set for <see cref="ShortcutProblem.KnownAppClash"/> (with <paramref name="What"/>).</param>
/// <param name="Blocking">True when the key must be refused (NoModifier, UsedByRibbonWin, WindowsReserved); false for a KnownAppClash, which is only a warning the user may accept.</param>
public sealed record ShortcutCheck(bool Ok, ShortcutProblem Problem, bool Blocking = false, HotkeyAction? UsedBy = null, string? AppName = null, string? What = null);

public static class ShortcutRules
{
    private const KeyModifiers CA = KeyModifiers.Ctrl | KeyModifiers.Alt;
    private const KeyModifiers CAS = CA | KeyModifiers.Shift;

    private static readonly (Hotkey Key, string App, string What)[] KnownClashes =
    [
        (new(CA, 0x26), "VS Code", "Add cursor above"),
        (new(CA, 0x28), "VS Code", "Add cursor below"),
        (new(CA, 'S'), "JetBrains IDEs", "Settings"),
        (new(CAS, 'S'), "JetBrains IDEs", "Project Structure"),
    ];

    private static readonly (Hotkey Key, string What)[] WindowsReserved =
    [
        (new(CA, 0x2E), "Ctrl+Alt+Del"),
        (new(KeyModifiers.Win, 'L'), "Win+L (lock the PC)"),
    ];

    public static ShortcutCheck Check(Hotkey candidate, HotkeyAction forAction, IReadOnlyDictionary<HotkeyAction, Hotkey> current)
    {
        // Shift alone is not enough: Shift+K would fire while typing a capital letter.
        if ((candidate.Modifiers & (KeyModifiers.Ctrl | KeyModifiers.Alt | KeyModifiers.Win)) == 0)
            return new(false, ShortcutProblem.NoModifier, Blocking: true);
        foreach (var (key, what) in WindowsReserved)
            if (key == candidate)
                return new(false, ShortcutProblem.WindowsReserved, Blocking: true, What: what);
        foreach (var (action, key) in current)
            if (action != forAction && key == candidate)
                return new(false, ShortcutProblem.UsedByRibbonWin, Blocking: true, UsedBy: action);
        foreach (var (key, app, what) in KnownClashes)
            if (key == candidate)
                return new(false, ShortcutProblem.KnownAppClash, Blocking: false, AppName: app, What: what);
        return new(true, ShortcutProblem.None);
    }

    /// <summary>What a recorded shortcut's row says about a problem from <see cref="Check"/>; null when there is none.</summary>
    public static string? ProblemText(ShortcutCheck check, Hotkey key) => check.Problem switch
    {
        ShortcutProblem.None => null,
        ShortcutProblem.NoModifier =>
            "Add Ctrl, Alt or Win. A shortcut needs at least one of them, so it doesn't get in the way of typing.",
        ShortcutProblem.WindowsReserved => $"Windows keeps {Display(key)} for itself. Pick a different shortcut.",
        ShortcutProblem.UsedByRibbonWin =>
            $"{Display(key)} is already used for “{FriendlyName(check.UsedBy ?? default)}”. Pick a different shortcut, or change that one first.",
        ShortcutProblem.KnownAppClash =>
            $"{check.AppName} {(check.AppName?.EndsWith('s') == true ? "use" : "uses")} this for “{check.What}”. RibbonWin will take it while it runs.",
        _ => null,
    };

    /// <summary>
    /// Ctrl + Alt + a key, nothing else: what AltGr + that key is on keyboards with an AltGr key (Windows sends AltGr as
    /// Ctrl + Alt). With Shift or Win added it is checked as any other shortcut.
    /// </summary>
    public static bool IsAltGrCombo(Hotkey key) => key.Modifiers == CA;

    /// <summary>
    /// The warning for an AltGr combo that types <paramref name="typed"/> on the active keyboard layout; null when it
    /// types nothing or isn't an AltGr combo. A warning only: the shortcut is kept.
    /// </summary>
    public static string? AltGrText(Hotkey key, string? typed) =>
        IsAltGrCombo(key) && !string.IsNullOrEmpty(typed)
            ? $"On your keyboard, {Display(key)} types {typed}. RibbonWin will take it while it runs."
            : null;

    /// <summary>The shortcuts that are AltGr combos typing a character, per <paramref name="typedBy"/> (the layout probe).</summary>
    public static List<(HotkeyAction Action, Hotkey Key, string Typed)> AltGrClashes(
        IReadOnlyDictionary<HotkeyAction, Hotkey> map, Func<Hotkey, string?> typedBy)
    {
        var result = new List<(HotkeyAction, Hotkey, string)>();
        foreach (var (action, key) in map.OrderBy(kv => kv.Key))
            if (IsAltGrCombo(key) && typedBy(key) is { Length: > 0 } typed)
                result.Add((action, key, typed));
        return result;
    }

    /// <summary>How a clash is remembered in ui-state.json, so its notice shows once: "Ctrl+Alt+R=®".</summary>
    public static string AltGrId(Hotkey key, string typed) => $"{HotkeyParser.Format(key) ?? Display(key)}={typed}";

    /// <summary>True when a clash in <paramref name="current"/> wasn't noticed before (a new shortcut or keyboard).</summary>
    public static bool HasNewAltGrClash(IEnumerable<string> current, IEnumerable<string> noticed)
    {
        var seen = new HashSet<string>(noticed, StringComparer.Ordinal);
        return current.Any(c => !seen.Contains(c));
    }

    /// <summary>A newly recorded shortcut Windows refused: the previous one was kept.</summary>
    public static string TakenText(Hotkey key) => $"{Display(key)} is taken by another app. Your previous shortcut still works.";

    /// <summary>A saved shortcut Windows refused at registration: the action has no working shortcut.</summary>
    public static string InactiveText(Hotkey key) =>
        $"{Display(key)} is taken by another app, so this shortcut doesn't work. Click to pick a different one.";

    /// <summary>A key <see cref="HotkeyParser"/> can't store.</summary>
    public const string UnsupportedKeyText =
        "That key can't be used in a shortcut. Use a letter, a number, an arrow, F1 to F24, [, ] or Backspace.";

    public static string Display(Hotkey hotkey) => string.Join(" + ", Keys(hotkey));

    /// <summary>The keycaps of a shortcut, in <see cref="Display"/>'s order: ["Ctrl", "Alt", "→"].</summary>
    public static IReadOnlyList<string> Keys(Hotkey hotkey)
    {
        var parts = new List<string>();
        if (hotkey.Modifiers.HasFlag(KeyModifiers.Ctrl)) parts.Add("Ctrl");
        if (hotkey.Modifiers.HasFlag(KeyModifiers.Alt)) parts.Add("Alt");
        if (hotkey.Modifiers.HasFlag(KeyModifiers.Shift)) parts.Add("Shift");
        if (hotkey.Modifiers.HasFlag(KeyModifiers.Win)) parts.Add("Win");
        parts.Add(KeyName(hotkey.VirtualKey));
        return parts;
    }

    /// <summary><see cref="Display"/> for a screen reader: arrows by name ("Ctrl + Alt + Right arrow").</summary>
    public static string Spoken(Hotkey hotkey) => string.Join(" + ", Keys(hotkey).Select(k => k switch
    {
        "←" => "Left arrow",
        "→" => "Right arrow",
        "↑" => "Up arrow",
        "↓" => "Down arrow",
        _ => k,
    }));

    private static string KeyName(uint vk) => vk switch
    {
        0x25 => "←",
        0x26 => "↑",
        0x27 => "→",
        0x28 => "↓",
        0x08 => "Backspace",
        0x2E => "Del",
        0xDB => "[",
        0xDD => "]",
        >= 'A' and <= 'Z' or >= '0' and <= '9' => ((char)vk).ToString(),
        >= 0x70 and <= 0x87 => "F" + (vk - 0x70 + 1).ToString(CultureInfo.InvariantCulture),
        _ => "Key " + vk.ToString("X2", CultureInfo.InvariantCulture),
    };

    public static string FriendlyName(HotkeyAction action) => action switch
    {
        HotkeyAction.FocusLeft => "Move to the previous window",
        HotkeyAction.FocusRight => "Move to the next window",
        HotkeyAction.FocusUp => "Move up in a stack",
        HotkeyAction.FocusDown => "Move down in a stack",
        HotkeyAction.MoveLeft => "Move the window left",
        HotkeyAction.MoveRight => "Move the window right",
        HotkeyAction.CycleWidth => "Change the width",
        HotkeyAction.StackLeft => "Stack into the left column",
        HotkeyAction.Unstack => "Unstack",
        HotkeyAction.SendToNextMonitor => "Send to the next monitor",
        HotkeyAction.TogglePause => "Pause or resume",
        HotkeyAction.LayoutTwo => "Two side by side",
        HotkeyAction.LayoutThree => "Three in a row",
        HotkeyAction.LayoutStackLeft => "Two stacked + one",
        HotkeyAction.LayoutStackRight => "One + two stacked",
        HotkeyAction.LayoutFour => "Grid of four",
        HotkeyAction.LayoutFive => "Grid of five",
        HotkeyAction.LayoutSix => "Grid of six",
        HotkeyAction.LayoutBack => "Back to the strip",
        _ => action.ToString(),
    };
}
