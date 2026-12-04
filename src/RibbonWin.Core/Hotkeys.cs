namespace RibbonWin.Core;

public enum HotkeyAction { FocusLeft, FocusRight, MoveLeft, MoveRight, CycleWidth, SendToNextMonitor, TogglePause,
    StackLeft, Unstack, FocusUp, FocusDown, LayoutTwo, LayoutThree, LayoutStackLeft, LayoutStackRight,
    LayoutFour, LayoutFive, LayoutSix, LayoutBack }

/// <summary>Values match the Win32 MOD_* constants.</summary>
[Flags]
public enum KeyModifiers : uint { None = 0, Alt = 1, Ctrl = 2, Shift = 4, Win = 8 }

public readonly record struct Hotkey(KeyModifiers Modifiers, uint VirtualKey);

public static class HotkeyParser
{
    public static bool TryParse(string text, out Hotkey hotkey, out string? error)
    {
        hotkey = default;
        var mods = KeyModifiers.None;
        uint? vk = null;

        foreach (var raw in (text ?? "").Split('+'))
        {
            var part = raw.Trim();
            if (part.Length == 0) { error = $"Empty part in hotkey '{text}'."; return false; }

            var mod = ParseModifier(part);
            if (mod != KeyModifiers.None) { mods |= mod; continue; }

            if (vk is not null) { error = $"Hotkey '{text}' has more than one key."; return false; }
            vk = ParseKey(part);
            if (vk is null) { error = $"Unknown key '{part}' in hotkey '{text}'."; return false; }
        }

        if (vk is null) { error = $"Hotkey '{text}' has no key."; return false; }
        if (mods == KeyModifiers.None) { error = $"Hotkey '{text}' needs at least one modifier (Ctrl, Alt, Shift or Win)."; return false; }

        hotkey = new Hotkey(mods, vk.Value);
        error = null;
        return true;
    }

    public static (Dictionary<HotkeyAction, Hotkey> Ok, List<string> Errors) ParseAll(Dictionary<string, string> map)
    {
        var ok = new Dictionary<HotkeyAction, Hotkey>();
        var errors = new List<string>();
        foreach (var (name, text) in map)
        {
            if (!Enum.TryParse<HotkeyAction>(name, ignoreCase: true, out var action) || !Enum.IsDefined(action))
            {
                errors.Add($"Unknown hotkey action '{name}'.");
                continue;
            }
            if (TryParse(text, out var hk, out var err)) ok[action] = hk;
            else errors.Add($"{name}: {err}");
        }
        return (ok, errors);
    }

    private static KeyModifiers ParseModifier(string part) => part.ToLowerInvariant() switch
    {
        "ctrl" or "control" => KeyModifiers.Ctrl,
        "alt" => KeyModifiers.Alt,
        "shift" => KeyModifiers.Shift,
        "win" => KeyModifiers.Win,
        _ => KeyModifiers.None,
    };

    private static uint? ParseKey(string part)
    {
        var p = part.ToUpperInvariant();
        switch (p)
        {
            case "LEFT": return 0x25;
            case "UP": return 0x26;
            case "RIGHT": return 0x27;
            case "DOWN": return 0x28;
            case "[": return 0xDB;
            case "]": return 0xDD;
            case "BACKSPACE": return 0x08;
        }
        if (p.Length == 1 && p[0] is >= 'A' and <= 'Z') return p[0];
        if (p.Length == 1 && p[0] is >= '0' and <= '9') return p[0];
        if (p[0] == 'F' && p.Length <= 3 && int.TryParse(p.AsSpan(1), out var n) && n is >= 1 and <= 24 && p.Skip(1).All(char.IsAsciiDigit))
            return (uint)(0x70 + n - 1);
        return null;
    }
}
