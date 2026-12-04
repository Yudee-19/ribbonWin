namespace RibbonWin.Core;

public readonly record struct StripKey(Guid Desktop, string Monitor);

public sealed record Located(StripKey Key, Strip Strip, Column Column);

/// <summary>Where a minimized window was: its strip, width and maximized state.</summary>
public sealed record MinimizedSlot(StripKey Key, double Width, bool IsMaximized);

public sealed class Workspace
{
    private readonly Dictionary<StripKey, Strip> _strips = new();
    private readonly Dictionary<nint, (Guid Desktop, string Monitor, int Index)> _homes = new();
    private readonly Dictionary<nint, MinimizedSlot> _minimized = new();
    /// <summary>
    /// Per strip, its order including minimized windows, as of the last minimize or restore. A minimized window stays
    /// anchored after the window that preceded it here, so restoring in any order rebuilds the original order.
    /// </summary>
    private readonly Dictionary<StripKey, List<nint>> _orders = new();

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
        _minimized.Remove(hwnd); // adopted anew: its old slot no longer applies
        var strip = GetOrCreate(key);
        var column = new Column(hwnd, width);
        if (afterFocused) strip.InsertAfterFocused(column);
        else strip.Append(column, focus: true);
    }

    public bool Remove(nint hwnd)
    {
        _minimized.Remove(hwnd);
        return RemoveColumn(hwnd);
    }

    /// <summary>
    /// Takes a window that was minimized out of its strip, remembering its slot (strip, place, width, maximized) until
    /// <see cref="TryRestore"/>, <see cref="Forget"/>, <see cref="Remove"/> or <see cref="Add"/>. False if unknown.
    /// </summary>
    public bool Minimize(nint hwnd)
    {
        if (Find(hwnd) is not { } found) return false;
        _orders[found.Key] = MergedOrder(found.Key, found.Strip);
        _minimized[hwnd] = new MinimizedSlot(found.Key, found.Column.Width, found.Column.IsMaximized);
        return RemoveColumn(hwnd);
    }

    public MinimizedSlot? SlotOf(nint hwnd) => _minimized.GetValueOrDefault(hwnd);

    /// <summary>Drops a minimized window's slot (destroyed, or its handle can't be trusted any more).</summary>
    public void Forget(nint hwnd) => _minimized.Remove(hwnd);

    /// <summary>
    /// Puts a restored window back into its remembered slot in <paramref name="key"/>, focused: after the nearest
    /// window that preceded it (minimized ones included), so any restore order gives back the original order. False,
    /// with the slot dropped, if it has none, it belongs to another strip, or that strip no longer exists; the caller
    /// then adds it like a new window. The column stays maximized only if it was and <paramref name="maximizedNow"/>.
    /// </summary>
    public bool TryRestore(nint hwnd, StripKey key, bool maximizedNow)
    {
        if (!_minimized.TryGetValue(hwnd, out var slot)) return false;
        if (Find(hwnd) is not null || slot.Key != key || !_strips.TryGetValue(key, out var strip))
        {
            _minimized.Remove(hwnd);
            return false;
        }
        var order = MergedOrder(key, strip);
        _orders[key] = order;
        _minimized.Remove(hwnd);
        var present = strip.Columns.Select(c => c.Hwnd).ToHashSet();
        int index = order.TakeWhile(h => h != hwnd).Count(present.Contains);
        strip.Insert(new Column(hwnd, slot.Width) { IsMaximized = slot.IsMaximized && maximizedNow }, index, focus: true);
        return true;
    }

    private bool RemoveColumn(nint hwnd)
    {
        _homes.Remove(hwnd);
        var found = Find(hwnd);
        return found is not null && found.Strip.Remove(hwnd);
    }

    /// <summary>
    /// The strip's columns in their current order, with this strip's minimized windows from the last remembered order
    /// put back right after the window that preceded them there (at the front if none did).
    /// </summary>
    private List<nint> MergedOrder(StripKey key, Strip strip)
    {
        var result = strip.Columns.Select(c => c.Hwnd).ToList();
        if (!_orders.TryGetValue(key, out var old)) return result;
        int insertAt = 0;
        foreach (var hwnd in old)
        {
            int at = result.IndexOf(hwnd);
            if (at < 0 && _minimized.TryGetValue(hwnd, out var slot) && slot.Key == key)
            {
                result.Insert(insertAt, hwnd);
                at = insertAt;
            }
            if (at >= 0) insertAt = at + 1;
        }
        return result;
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
