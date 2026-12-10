using System.Text.Json;

namespace RibbonWin.Core.Ui;

/// <summary>
/// What the UI remembers between runs, in <c>%APPDATA%\RibbonWin\ui-state.json</c> (decision 5): kept apart from
/// settings.json, so Reset all settings never touches it.
/// </summary>
public sealed record UiState
{
    /// <summary>The welcome tour was finished or closed; it isn't shown at startup again.</summary>
    public bool TourSeen { get; init; }

    /// <summary>
    /// The AltGr clashes already notified (<see cref="ShortcutRules.AltGrId"/>), so their notice shows once; a new
    /// shortcut or keyboard layout notifies again.
    /// </summary>
    public string[] AltGrNoticed { get; init; } = [];

    /// <summary>
    /// The user paused tiling (tray, shortcut, Settings, the tour) and hasn't resumed: RibbonWin starts paused next time
    /// (<see cref="PauseMemory"/>). Pauses RibbonWin makes itself (quit, logoff, a crash) don't change it.
    /// </summary>
    public bool Paused { get; init; }
}

public static class UiStateStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    /// <summary>
    /// Never throws. A missing file is a fresh state with no error, and <c>Missing</c> (a first run). A file that can't
    /// be read or parsed is also a fresh state (the tour shows again) with an error for the log, but not Missing: the
    /// user may have run RibbonWin before. Loading writes nothing.
    /// </summary>
    public static (UiState State, string? Error, bool Missing) Load(string path)
    {
        try
        {
            if (Directory.Exists(path)) return (new UiState(), $"{path} is a folder.", false);
            if (!File.Exists(path)) return (new UiState(), null, true);
            var state = JsonSerializer.Deserialize<UiState>(File.ReadAllText(path), Options);
            return state is null ? (new UiState(), $"{path} is empty.", false) : (state, null, false);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException
                                       or System.Security.SecurityException)
        {
            return (new UiState(), $"Could not read {path}: {ex.Message}", false);
        }
    }

    /// <summary>
    /// Writes atomically (a temp file, then a replace); a failed write leaves no temp file behind. Throws IOException /
    /// UnauthorizedAccessException.
    /// </summary>
    public static void Save(string path, UiState state)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = path + ".tmp";
        try
        {
            File.WriteAllText(tmp, JsonSerializer.Serialize(state, Options));
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(tmp); }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }
}
