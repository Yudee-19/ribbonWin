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

    /// <summary>
    /// Crash recovery: which re-adopted windows rejoin a stack, and the window right above each one. Per strip (desktop
    /// and monitor) in saved order, a matched window flagged <see cref="WindowState.StackedOnPrevious"/> stacks under
    /// the nearest matched window before it in the same saved stack; windows that are gone are skipped. If a stack's
    /// top is gone, the next matched window becomes the top. Untiled entries are ignored.
    /// </summary>
    /// <param name="matched">The hwnds of the saved windows that were matched and are adopted now.</param>
    public static Dictionary<long, long> StacksToRestore(IReadOnlyList<WindowState> saved, IReadOnlyCollection<long> matched)
    {
        var present = matched.ToHashSet();
        var result = new Dictionary<long, long>();
        foreach (var strip in saved.Where(s => s.Tiled).GroupBy(s => (s.Desktop, s.Monitor)))
        {
            // Assumes every in-strip column has an entry (SaveState writes them all, Order = index): a stack top with
            // no entry at all would let the window under it join the stack before it.
            var order = strip.OrderBy(s => s.Order).ToList();
            for (int i = 0; i < order.Count; i++)
            {
                if (!order[i].StackedOnPrevious || !present.Contains(order[i].Hwnd)) continue;
                for (int j = i - 1; j >= 0; j--)
                {
                    if (present.Contains(order[j].Hwnd))
                    {
                        result[order[i].Hwnd] = order[j].Hwnd;
                        break;
                    }
                    if (!order[j].StackedOnPrevious) break; // its stack's top is gone, and nothing above is here
                }
            }
        }
        return result;
    }

    public static WindowState? Match(IReadOnlyList<WindowState> states, long hwnd, string processName, string className) =>
        states.FirstOrDefault(s =>
            s.Hwnd == hwnd
            && string.Equals(s.ProcessName, processName, StringComparison.OrdinalIgnoreCase)
            && string.Equals(s.ClassName, className, StringComparison.OrdinalIgnoreCase));
}
