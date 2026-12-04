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
    /// Never throws. A missing file is a fresh state (no error). A file that can't be read or parsed is also a fresh
    /// state (the tour shows again), with an error for the log. Loading writes nothing.
    /// </summary>
    public static (UiState State, string? Error) Load(string path)
    {
        try
        {
            if (Directory.Exists(path)) return (new UiState(), $"{path} is a folder.");
            if (!File.Exists(path)) return (new UiState(), null);
            var state = JsonSerializer.Deserialize<UiState>(File.ReadAllText(path), Options);
            return state is null ? (new UiState(), $"{path} is empty.") : (state, null);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException
                                       or System.Security.SecurityException)
        {
            return (new UiState(), $"Could not read {path}: {ex.Message}");
        }
    }

    /// <summary>Writes atomically (a temp file, then a replace). Throws IOException / UnauthorizedAccessException.</summary>
    public static void Save(string path, UiState state)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(state, Options));
        File.Move(tmp, path, overwrite: true);
    }
}
