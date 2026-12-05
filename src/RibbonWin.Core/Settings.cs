using System.Text.Json;
using System.Text.Json.Serialization;

namespace RibbonWin.Core;

public sealed record Settings
{
    /// <summary>
    /// Settings file version: 1 (no field) and 2 used older default hotkeys (see <see cref="SettingsStore"/>'s
    /// migration); 3 is the current layout.
    /// </summary>
    public int Version { get; init; } = SettingsStore.CurrentVersion;
    public bool AltWheel { get; init; } = true;
    public int Gap { get; init; } = 8;
    public int EdgeSliver { get; init; } = 12;
    public double DefaultWidth { get; init; } = 0.5;
    public bool Gestures { get; init; } = true;
    public double GestureSensitivity { get; init; } = 1.5;
    public double[] WidthSteps { get; init; } = [1.0 / 3, 1.0 / 2, 2.0 / 3, 1.0];

    /// <summary>What three-finger swipes do while tiling is paused (Windows' own choices, see <see cref="Core.PausedSwipes"/>).</summary>
    [JsonConverter(typeof(PausedSwipesConverter))]
    public PausedSwipes PausedSwipes { get; init; } = PausedSwipes.SwitchApps;

    public Dictionary<string, string> Hotkeys { get; init; } = new()
    {
        ["focusLeft"] = "Ctrl+Alt+Left",
        ["focusRight"] = "Ctrl+Alt+Right",
        ["moveLeft"] = "Ctrl+Alt+Shift+Left",
        ["moveRight"] = "Ctrl+Alt+Shift+Right",
        ["cycleWidth"] = "Ctrl+Alt+R",
        ["sendToNextMonitor"] = "Ctrl+Alt+Shift+N",
        ["togglePause"] = "Ctrl+Alt+P",
        ["stackLeft"] = "Ctrl+Alt+K",
        ["unstack"] = "Ctrl+Alt+Shift+K",
        ["focusUp"] = "Ctrl+Alt+Shift+Up",
        ["focusDown"] = "Ctrl+Alt+Shift+Down",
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

/// <summary>
/// What three-finger swipes do while tiling is paused: the choices of Windows' "Three-finger gestures › Swipes" menu.
/// Stored camelCase ("nothing", "switchApps", "switchDesktops", "audio").
/// </summary>
public enum PausedSwipes { Nothing, SwitchApps, SwitchDesktops, Audio }

/// <summary>
/// Reads <see cref="PausedSwipes"/> by name (any case). Anything else (an unknown name, a number, null) reads as an
/// undefined value, so validation can name the field instead of the whole file failing to parse.
/// </summary>
internal sealed class PausedSwipesConverter : JsonConverter<PausedSwipes>
{
    public const PausedSwipes Invalid = (PausedSwipes)(-1);

    public override bool HandleNull => true;

    public override PausedSwipes Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        // Letters only: Enum.TryParse would also take "2" or "nothing, audio".
        if (reader.TokenType == JsonTokenType.String
            && reader.GetString() is { Length: > 0 } text && text.All(char.IsAsciiLetter)
            && Enum.TryParse<PausedSwipes>(text, ignoreCase: true, out var value) && Enum.IsDefined(value))
            return value;
        reader.Skip();
        return Invalid;
    }

    public override void Write(Utf8JsonWriter writer, PausedSwipes value, JsonSerializerOptions options) =>
        writer.WriteStringValue(JsonNamingPolicy.CamelCase.ConvertName(value.ToString()));
}

/// <summary>A shortcut a settings migration moved from an old default to the new one.</summary>
public sealed record MovedShortcut(HotkeyAction Action, Hotkey From, Hotkey To);

/// <param name="Moved">Shortcuts moved by a migration that was written back (so this is reported once).</param>
/// <param name="BackupPath">Where a file that couldn't be used was copied (settings.bad.json), when asked for.</param>
public sealed record SettingsLoad(Settings Settings, string? Error, IReadOnlyList<MovedShortcut>? Moved = null, string? BackupPath = null)
{
    public IReadOnlyList<MovedShortcut> Moved { get; init; } = Moved ?? [];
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

    public const int CurrentVersion = 3;

    /// <summary>The name of the copy kept of a settings file that couldn't be used.</summary>
    public const string BadFileName = "settings.bad.json";

    public static (Settings Settings, string? Error) Load(string path, Settings fallback)
    {
        var r = LoadDetailed(path, fallback);
        return (r.Settings, r.Error);
    }

    /// <summary>
    /// Loads settings.json: a missing file is written with the defaults; an older version is migrated (shortcuts still
    /// on an old default move to the new one, see <see cref="MovedShortcut"/>) and written back. A file that can't be
    /// read or used gives <paramref name="fallback"/> and an error; with <paramref name="backUpBadFile"/> it is first
    /// copied to settings.bad.json next to it, so a later save can't lose it.
    /// </summary>
    public static SettingsLoad LoadDetailed(string path, Settings fallback, bool backUpBadFile = false)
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
                return new(defaults, $"Could not write default settings to {path}: {ex.Message}");
            }
            return new(defaults, null);
        }

        SettingsLoad Bad(string error) => new(fallback, error, BackupPath: backUpBadFile ? BackUp(path) : null);

        Settings? loaded;
        int version;
        try
        {
            var text = File.ReadAllText(path);
            loaded = JsonSerializer.Deserialize<Settings>(text, Options);
            using var doc = JsonDocument.Parse(text);
            version = 1;
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
                foreach (var p in doc.RootElement.EnumerateObject())
                    if (string.Equals(p.Name, "version", StringComparison.OrdinalIgnoreCase))
                        version = p.Value.TryGetInt32(out var v) ? v : CurrentVersion;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // An IOException may be another app holding the file: a copy is still worth trying.
            return Bad($"Could not read settings file {path}: {ex.Message}");
        }
        if (loaded is null) return Bad($"Settings file {path} is empty or null.");

        var merged = loaded with
        {
            Hotkeys = MergeHotkeys(loaded.Hotkeys),
            WidthSteps = loaded.WidthSteps ?? Settings.Defaults.WidthSteps,
            Ignore = loaded.Ignore ?? Settings.Defaults.Ignore,
        };

        var error = Validate(merged);
        if (error is not null) return Bad(error);

        if (version >= CurrentVersion) return new(merged, null);

        // Only keys the file really had can "move": a key it lacked already got the new default from MergeHotkeys.
        var stored = loaded.Hotkeys ?? [];
        var moved = new List<MovedShortcut>();
        var hotkeys = merged.Hotkeys;
        if (version < 2) hotkeys = Migrate(hotkeys, V1Defaults, stored, moved);
        hotkeys = Migrate(hotkeys, V2Defaults, stored, moved);
        merged = merged with { Version = CurrentVersion, Hotkeys = hotkeys };
        var migratedError = Validate(merged);
        if (migratedError is not null) return Bad(migratedError);
        try
        {
            WriteAtomic(path, Serialize(merged));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The migrated values still apply this run; the next load migrates (and reports the moves) again.
            return new(merged, null);
        }
        return new(merged, null, moved);
    }

    /// <summary>Copies a settings file that couldn't be used to settings.bad.json; null if that failed too.</summary>
    private static string? BackUp(string path)
    {
        var backup = Path.Combine(Path.GetDirectoryName(path) ?? ".", BadFileName);
        try
        {
            File.Copy(path, backup, overwrite: true);
            return backup;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Writes the settings atomically (a temp file, then a replace). Throws IOException / UnauthorizedAccessException.</summary>
    public static void Save(string path, Settings settings)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        WriteAtomic(path, Serialize(settings));
    }

    /// <summary>v1 → v2: only values still equal to the OLD defaults move to the new defaults; user-changed ones stay.</summary>
    private static readonly (string Key, string Old)[] V1Defaults =
    [
        ("focusUp", "Ctrl+Alt+Up"), ("focusDown", "Ctrl+Alt+Down"),
        ("stackLeft", "Ctrl+Alt+S"), ("unstack", "Ctrl+Alt+Shift+S"),
    ];

    /// <summary>v2 → v3: Ctrl+Alt+letter is AltGr+letter on many keyboards (Polish AltGr+N types "ń").</summary>
    private static readonly (string Key, string Old)[] V2Defaults = [("sendToNextMonitor", "Ctrl+Alt+N")];

    private static Dictionary<string, string> Migrate(Dictionary<string, string> hotkeys, (string Key, string Old)[] olds,
        Dictionary<string, string> stored, List<MovedShortcut> moved)
    {
        var fresh = Settings.Defaults.Hotkeys;
        var result = new Dictionary<string, string>(hotkeys);
        foreach (var (key, old) in olds)
        {
            if (!stored.Keys.Any(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase))) continue;
            // Compare parsed keys, so "Ctrl + Alt + Up", "Alt+Ctrl+Up" and "Control+Alt+Up" all count as the old default.
            if (!result.TryGetValue(key, out var value)) continue;
            if (!HotkeyParser.TryParse(value, out var storedKey, out _)) continue;
            if (!HotkeyParser.TryParse(old, out var oldKey, out _) || storedKey != oldKey) continue;
            if (!HotkeyParser.TryParse(fresh[key], out var newKey, out _)) continue;
            // Never create a collision: if another action already holds the new key, keep the old one.
            var taken = result.Any(kv => kv.Key != key && HotkeyParser.TryParse(kv.Value, out var k, out _) && k == newKey);
            if (taken) continue;
            result[key] = fresh[key];
            if (Enum.TryParse<HotkeyAction>(key, ignoreCase: true, out var action)) moved.Add(new(action, oldKey, newKey));
        }
        return result;
    }

    private static void WriteAtomic(string path, string content)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, content);
        File.Move(tmp, path, overwrite: true);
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
        if (!Enum.IsDefined(s.PausedSwipes))
            return "Invalid 'pausedSwipes': must be \"nothing\", \"switchApps\", \"switchDesktops\" or \"audio\".";
        return null;
    }
}
