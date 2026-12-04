using System.Text.Json;

namespace RibbonWin.Core;

public sealed record Settings
{
    public int Gap { get; init; } = 8;
    public int EdgeSliver { get; init; } = 12;
    public double DefaultWidth { get; init; } = 0.5;
    public bool Gestures { get; init; } = true;
    public double GestureSensitivity { get; init; } = 1.5;
    public double[] WidthSteps { get; init; } = [1.0 / 3, 1.0 / 2, 2.0 / 3, 1.0];

    public Dictionary<string, string> Hotkeys { get; init; } = new()
    {
        ["focusLeft"] = "Ctrl+Alt+Left",
        ["focusRight"] = "Ctrl+Alt+Right",
        ["moveLeft"] = "Ctrl+Alt+Shift+Left",
        ["moveRight"] = "Ctrl+Alt+Shift+Right",
        ["cycleWidth"] = "Ctrl+Alt+R",
        ["sendToNextMonitor"] = "Ctrl+Alt+N",
        ["togglePause"] = "Ctrl+Alt+P",
        ["stackLeft"] = "Ctrl+Alt+S",
        ["unstack"] = "Ctrl+Alt+Shift+S",
        ["focusUp"] = "Ctrl+Alt+Up",
        ["focusDown"] = "Ctrl+Alt+Down",
        ["layoutTwo"] = "Ctrl+Alt+Shift+2",
        ["layoutThree"] = "Ctrl+Alt+Shift+3",
        ["layoutStackLeft"] = "Ctrl+Alt+Shift+[",
        ["layoutStackRight"] = "Ctrl+Alt+Shift+]",
        ["layoutFour"] = "Ctrl+Alt+Shift+4",
        ["layoutFive"] = "Ctrl+Alt+Shift+5",
        ["layoutSix"] = "Ctrl+Alt+Shift+6",
        ["layoutBack"] = "Ctrl+Alt+Shift+Backspace",
    };

    public string[] Ignore { get; init; } =
    [
        "RibbonWin", "Taskmgr", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost", "LockApp",
        "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Progman", "WorkerW",
    ];

    /// <summary>A fresh defaults instance on every access, so callers cannot mutate shared arrays.</summary>
    public static Settings Defaults => new();
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    public static string Serialize(Settings s) => JsonSerializer.Serialize(s, Options);

    public static (Settings Settings, string? Error) Load(string path, Settings fallback)
    {
        if (!File.Exists(path))
        {
            var defaults = Settings.Defaults;
            try
            {
                var dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(path, Serialize(defaults));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return (defaults, $"Could not write default settings to {path}: {ex.Message}");
            }
            return (defaults, null);
        }

        Settings? loaded;
        try
        {
            loaded = JsonSerializer.Deserialize<Settings>(File.ReadAllText(path), Options);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return (fallback, $"Could not read settings file {path}: {ex.Message}");
        }
        if (loaded is null) return (fallback, $"Settings file {path} is empty or null.");

        var merged = loaded with
        {
            Hotkeys = MergeHotkeys(loaded.Hotkeys),
            WidthSteps = loaded.WidthSteps ?? Settings.Defaults.WidthSteps,
            Ignore = loaded.Ignore ?? Settings.Defaults.Ignore,
        };

        var error = Validate(merged);
        return error is null ? (merged, null) : (fallback, error);
    }

    private static Dictionary<string, string> MergeHotkeys(Dictionary<string, string>? supplied)
    {
        var result = Settings.Defaults.Hotkeys;
        if (supplied is null) return result;
        foreach (var (key, value) in supplied)
        {
            // Map a differently-cased action name onto the canonical default key.
            var canonical = result.Keys.FirstOrDefault(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase)) ?? key;
            result[canonical] = value;
        }
        return result;
    }

    private static string? Validate(Settings s)
    {
        if (s.Gap is < 0 or > 100) return $"Invalid 'gap' ({s.Gap}): must be between 0 and 100.";
        if (s.EdgeSliver is < 1 or > 200) return $"Invalid 'edgeSliver' ({s.EdgeSliver}): must be between 1 and 200.";
        if (s.WidthSteps.Length == 0) return "Invalid 'widthSteps': must not be empty.";
        if (s.WidthSteps.Any(w => !(w > 0 && w <= 1))) return "Invalid 'widthSteps': each value must be greater than 0 and at most 1.";
        for (var i = 1; i < s.WidthSteps.Length; i++)
            if (s.WidthSteps[i] < s.WidthSteps[i - 1]) return "Invalid 'widthSteps': values must be sorted ascending.";
        if (!(s.DefaultWidth > 0 && s.DefaultWidth <= 1)) return $"Invalid 'defaultWidth' ({s.DefaultWidth}): must be greater than 0 and at most 1.";
        if (!(s.GestureSensitivity >= 0.25 && s.GestureSensitivity <= 5)) return $"Invalid 'gestureSensitivity' ({s.GestureSensitivity}): must be between 0.25 and 5.";
        return null;
    }
}
