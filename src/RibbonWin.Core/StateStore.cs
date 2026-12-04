using System.Text.Json;

namespace RibbonWin.Core;

/// <param name="Tiled">False for a known window that was not in a strip (minimized or hidden): only its
/// <paramref name="Original"/> and <paramref name="WasMaximized"/> matter; its strip fields are placeholders.</param>
public sealed record WindowState(
    long Hwnd,
    string ProcessName,
    string ClassName,
    Rect Original,
    bool WasMaximized,
    Guid Desktop,
    string Monitor,
    string? HomeMonitor,
    int Order,
    double Width,
    bool Tiled = true)
{
    /// <summary>Stacked under the window before it in its strip (see <see cref="Column.StackedOnPrevious"/>). Files
    /// written before stacks have no such field and load as false: plain columns.</summary>
    public bool StackedOnPrevious { get; init; }
}

public static class StateStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    /// <summary>Writes to a temp file then moves it over the target, so a crash never leaves a half-written file.</summary>
    public static void Save(string path, IReadOnlyList<WindowState> states)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(dir);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(states, Options));
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>Returns empty for a missing, corrupt, or unreadable file.</summary>
    public static IReadOnlyList<WindowState> Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return [];
            return JsonSerializer.Deserialize<List<WindowState>>(File.ReadAllText(path), Options) ?? [];
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return [];
        }
    }

    public static void Delete(string path) => File.Delete(path);

    public static WindowState? Match(IReadOnlyList<WindowState> states, long hwnd, string processName, string className) =>
        states.FirstOrDefault(s =>
            s.Hwnd == hwnd
            && string.Equals(s.ProcessName, processName, StringComparison.OrdinalIgnoreCase)
            && string.Equals(s.ClassName, className, StringComparison.OrdinalIgnoreCase));
}
