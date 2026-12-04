using System.Globalization;

namespace RibbonWin.Core.Ui;

public enum ShortcutProblem { None, NoModifier, UsedByRibbonWin, KnownAppClash }

/// <param name="UsedBy">Set for <see cref="ShortcutProblem.UsedByRibbonWin"/>.</param>
/// <param name="AppName">Set for <see cref="ShortcutProblem.KnownAppClash"/> (with <paramref name="What"/>).</param>
public sealed record ShortcutCheck(bool Ok, ShortcutProblem Problem, HotkeyAction? UsedBy = null, string? AppName = null, string? What = null);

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
        (new(CA, 0x2E), "Windows", "Ctrl+Alt+Del (reserved by Windows)"),
        (new(KeyModifiers.Win, 'L'), "Windows", "Lock the PC (reserved by Windows)"),
    ];

    public static ShortcutCheck Check(Hotkey candidate, HotkeyAction forAction, IReadOnlyDictionary<HotkeyAction, Hotkey> current)
    {
        if (candidate.Modifiers == KeyModifiers.None) return new(false, ShortcutProblem.NoModifier);
        foreach (var (action, key) in current)
            if (action != forAction && key == candidate)
                return new(false, ShortcutProblem.UsedByRibbonWin, UsedBy: action);
        foreach (var (key, app, what) in KnownClashes)
            if (key == candidate)
                return new(false, ShortcutProblem.KnownAppClash, AppName: app, What: what);
        return new(true, ShortcutProblem.None);
    }

    public static string Display(Hotkey hotkey)
    {
        var parts = new List<string>();
        if (hotkey.Modifiers.HasFlag(KeyModifiers.Ctrl)) parts.Add("Ctrl");
        if (hotkey.Modifiers.HasFlag(KeyModifiers.Alt)) parts.Add("Alt");
        if (hotkey.Modifiers.HasFlag(KeyModifiers.Shift)) parts.Add("Shift");
        if (hotkey.Modifiers.HasFlag(KeyModifiers.Win)) parts.Add("Win");
        parts.Add(KeyName(hotkey.VirtualKey));
        return string.Join(" + ", parts);
    }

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
