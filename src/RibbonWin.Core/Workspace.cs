namespace RibbonWin.Core;

public readonly record struct StripKey(Guid Desktop, string Monitor);

public sealed record Located(StripKey Key, Strip Strip, Column Column);

public sealed class Workspace
{
    private readonly Dictionary<StripKey, Strip> _strips = new();
    private readonly Dictionary<nint, (Guid Desktop, string Monitor, int Index)> _homes = new();

    public IReadOnlyDictionary<StripKey, Strip> Strips => _strips;

    public Strip GetOrCreate(StripKey key)
    {
        if (!_strips.TryGetValue(key, out var strip))
            _strips[key] = strip = new Strip();
        return strip;
    }

    public Located? Find(nint hwnd)
    {
        foreach (var (key, strip) in _strips)
        {
            int i = strip.IndexOf(hwnd);
            if (i >= 0) return new Located(key, strip, strip.Columns[i]);
        }
        return null;
    }

    public void Add(nint hwnd, StripKey key, double width, bool afterFocused)
    {
        if (Find(hwnd) is not null) return;
        var strip = GetOrCreate(key);
        var column = new Column(hwnd, width);
        if (afterFocused) strip.InsertAfterFocused(column);
        else strip.Append(column, focus: true);
    }

    public bool Remove(nint hwnd)
    {
        _homes.Remove(hwnd);
        var found = Find(hwnd);
        return found is not null && found.Strip.Remove(hwnd);
    }

    public void MoveToStrip(nint hwnd, StripKey target)
    {
        _homes.Remove(hwnd);
        var found = Find(hwnd);
        if (found is null || found.Key == target) return;
        found.Strip.Remove(hwnd);
        GetOrCreate(target).Append(found.Column, focus: true);
    }

    /// <summary>
    /// Restores a remembered home (from the crash state file): when <paramref name="monitor"/> returns, the window
    /// goes back to it, ordered by <paramref name="index"/>. Ignored for unknown windows or their current monitor.
    /// </summary>
    public void SeedHome(nint hwnd, string monitor, int index)
    {
        if (Find(hwnd) is not { } found || found.Key.Monitor == monitor) return;
        _homes[hwnd] = (found.Key.Desktop, monitor, index);
    }

    public string? HomeMonitorOf(nint hwnd) =>
        _homes.TryGetValue(hwnd, out var home) ? home.Monitor : null;

    public IEnumerable<StripKey> KeysForDesktop(Guid desktop) =>
        _strips.Keys.Where(k => k.Desktop == desktop);

    /// <param name="present">Device paths of the monitors that exist now.</param>
    /// <param name="primary">Must be one of <paramref name="present"/>: removed monitors' windows move there.</param>
    public IReadOnlyList<StripKey> OnMonitorsChanged(IReadOnlyCollection<string> present, string primary)
    {
        if (!present.Contains(primary))
            throw new ArgumentException($"Primary monitor '{primary}' is not among the present monitors.", nameof(primary));

        var changed = new List<StripKey>();
        void Mark(StripKey key) { if (!changed.Contains(key)) changed.Add(key); }

        var removed = _strips.Keys
            .Where(k => !present.Contains(k.Monitor))
            .OrderBy(k => k.Desktop)
            .ThenBy(k => k.Monitor, StringComparer.Ordinal)
            .ToList();

        foreach (var key in removed)
        {
            var strip = _strips[key];
            var destKey = new StripKey(key.Desktop, primary);
            var dest = GetOrCreate(destKey);
            for (int k = 0; k < strip.Columns.Count; k++)
            {
                var column = strip.Columns[k];
                dest.Append(column, focus: false);
                _homes.TryAdd(column.Hwnd, (key.Desktop, key.Monitor, k));
            }
            if (strip.Columns.Count > 0) Mark(destKey);
            _strips.Remove(key);
        }

        var returning = _homes
            .Where(h => present.Contains(h.Value.Monitor))
            .OrderBy(h => h.Value.Monitor, StringComparer.Ordinal)
            .ThenBy(h => h.Value.Index)
            .ToList();

        foreach (var (hwnd, home) in returning)
        {
            _homes.Remove(hwnd);
            var found = Find(hwnd);
            if (found is null || found.Key.Desktop != home.Desktop) continue;
            var homeKey = new StripKey(home.Desktop, home.Monitor);
            if (found.Key == homeKey) continue;
            found.Strip.Remove(hwnd);
            GetOrCreate(homeKey).Append(found.Column, focus: false);
            Mark(found.Key);
            Mark(homeKey);
        }

        changed.RemoveAll(k => !_strips.ContainsKey(k));
        return changed;
    }
}
