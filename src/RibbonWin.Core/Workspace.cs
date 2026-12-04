namespace RibbonWin.Core;

public readonly record struct StripKey(Guid Desktop, string Monitor);

public sealed record Located(StripKey Key, Strip Strip, Column Column);

/// <summary>Where a minimized window was: its strip, width, maximized state and stack.</summary>
/// <param name="Stacked">It was stacked under the window before it.</param>
/// <param name="Anchor">Its stack's first remaining window (the top, or the next window if it was the top); null if it
/// was a plain column.</param>
public sealed record MinimizedSlot(StripKey Key, double Width, bool IsMaximized, bool Stacked = false, nint? Anchor = null);

public sealed class Workspace
{
    private readonly Dictionary<StripKey, Strip> _strips = new();
    private readonly Dictionary<nint, (Guid Desktop, string Monitor, int Index)> _homes = new();
    private readonly Dictionary<nint, MinimizedSlot> _minimized = new();
    /// <summary>
    /// Per strip, its order including minimized windows, as of the last minimize or restore, with each window's
    /// "stacked on previous" flag. A minimized window stays anchored after the window that preceded it here, and its
    /// flag says whether it joins that window's stack, so restoring in any order rebuilds the original order and stacks.
    /// </summary>
    private readonly Dictionary<StripKey, List<OrderEntry>> _orders = new();

    private readonly record struct OrderEntry(nint Hwnd, bool Stacked);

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
        var strip = found.Strip;
        _orders[found.Key] = MergedOrder(found.Key, strip);
        int i = strip.IndexOf(hwnd);
        var group = strip.Groups[strip.GroupIndexOf(hwnd)];
        nint? anchor = group.Count < 2 ? null : strip.Columns[i == group.Start ? i + 1 : group.Start].Hwnd;
        _minimized[hwnd] = new MinimizedSlot(
            found.Key, found.Column.Width, found.Column.IsMaximized, found.Column.StackedOnPrevious, anchor);
        return RemoveColumn(hwnd);
    }

    public MinimizedSlot? SlotOf(nint hwnd) => _minimized.GetValueOrDefault(hwnd);

    /// <summary>Drops a minimized window's slot (destroyed, or its handle can't be trusted any more).</summary>
    public void Forget(nint hwnd) => _minimized.Remove(hwnd);

    /// <summary>
    /// Puts a restored window back into its remembered slot in <paramref name="key"/>, focused: after the nearest
    /// window that preceded it (minimized ones included), so any restore order gives back the original order. Stacks
    /// are rebuilt the same way: it joins the stack of the window before it if that window is in its old stack, and
    /// windows of its old stack right after it join it. If that leaves it outside its stack while the stack's anchor
    /// (see <see cref="MinimizedSlot.Anchor"/>) is still a stack top in this strip, it goes to the bottom of that stack
    /// instead; if the stack is gone it is a plain column. False, with the slot dropped, if it has none, it belongs to
    /// another strip, or that strip no longer exists; the caller then adds it like a new window. The column stays
    /// maximized only if it was and <paramref name="maximizedNow"/>.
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
        bool anchorIsTop = slot.Anchor is { } anchor && strip.IndexOf(anchor) is var a && a >= 0
            && !strip.Columns[a].StackedOnPrevious;

        int at = order.FindIndex(e => e.Hwnd == hwnd);
        int index = at < 0 ? strip.Columns.Count : order.Take(at).Count(e => present.Contains(e.Hwnd));
        var column = new Column(hwnd, slot.Width)
        {
            IsMaximized = slot.IsMaximized && maximizedNow,
            StackedOnPrevious = at >= 0 && JoinsStackBefore(order, at, present),
        };
        strip.Insert(column, index, focus: true);
        if (at >= 0) RejoinStackAfter(strip, order, at, present);

        if (anchorIsTop && strip.GroupIndexOf(hwnd) != strip.GroupIndexOf(slot.Anchor!.Value))
        {
            strip.Remove(hwnd);
            column.StackedOnPrevious = true;
            strip.Insert(column, strip.Groups[strip.GroupIndexOf(slot.Anchor.Value)].End, focus: true);
        }
        return true;
    }

    /// <summary>
    /// Whether <c>order[at]</c>, stacked there, has a present window above it in its stack: the nearest present window
    /// before it, with only stacked entries in between.
    /// </summary>
    private static bool JoinsStackBefore(List<OrderEntry> order, int at, HashSet<nint> present)
    {
        if (!order[at].Stacked) return false;
        for (int j = at - 1; j >= 0; j--)
        {
            if (present.Contains(order[j].Hwnd)) return true;
            if (!order[j].Stacked) return false;
        }
        return false;
    }

    /// <summary>
    /// After <c>order[at]</c> was put back: the present windows stacked under it in the order (up to the next stack
    /// start) that now begin a stack right after its stack join its stack, in order.
    /// </summary>
    private static void RejoinStackAfter(Strip strip, List<OrderEntry> order, int at, HashSet<nint> present)
    {
        var hwnd = order[at].Hwnd;
        for (int j = at + 1; j < order.Count && order[j].Stacked; j++)
        {
            var next = order[j].Hwnd;
            if (!present.Contains(next)) continue;
            var group = strip.Groups[strip.GroupIndexOf(hwnd)];
            int i = strip.IndexOf(next);
            if (i >= group.Start && i < group.End) continue;
            if (i != group.End || strip.Columns[i].StackedOnPrevious) break;
            strip.StackIntoLeft(next);
        }
    }

    private bool RemoveColumn(nint hwnd)
    {
        _homes.Remove(hwnd);
        var found = Find(hwnd);
        return found is not null && found.Strip.Remove(hwnd);
    }

    /// <summary>
    /// The strip's columns in their current order and flags, with this strip's minimized windows from the last
    /// remembered order put back right after the window that preceded them there (at the front if none did).
    /// A minimized window stays stacked only if the window it is put after was in its old stack (windows that are gone
    /// are skipped, but a gone stack top ends the stack). A present window that is a stack top only because the windows
    /// above it are minimized keeps its old flag, so it rejoins them when they come back.
    /// </summary>
    private List<OrderEntry> MergedOrder(StripKey key, Strip strip)
    {
        var result = strip.Columns.Select(c => new OrderEntry(c.Hwnd, c.StackedOnPrevious)).ToList();
        if (!_orders.TryGetValue(key, out var old)) return result;
        var present = strip.Columns.Select(c => c.Hwnd).ToHashSet();
        int insertAt = 0;
        bool linked = false; // the last kept entry is in the stack of the current one, if that one is stacked
        nint? lastKept = null;
        foreach (var entry in old)
        {
            int at = result.FindIndex(e => e.Hwnd == entry.Hwnd);
            if (at < 0 && _minimized.TryGetValue(entry.Hwnd, out var slot) && slot.Key == key)
            {
                result.Insert(insertAt, entry with { Stacked = entry.Stacked && linked });
                at = insertAt;
            }
            else if (at > 0 && entry.Stacked && linked && !result[at].Stacked && lastKept is { } previous
                     && result[at - 1].Hwnd == previous && !present.Contains(previous)
                     && TopIsMinimized(result, at, present))
            {
                result[at] = result[at] with { Stacked = true };
            }

            if (at >= 0)
            {
                insertAt = at + 1;
                linked = true;
                lastKept = entry.Hwnd;
            }
            else if (!entry.Stacked)
            {
                linked = false;
            }
        }
        return result;
    }

    /// <summary>The entries right before <paramref name="at"/> are minimized, up to and including a stack top.</summary>
    private static bool TopIsMinimized(List<OrderEntry> order, int at, HashSet<nint> present)
    {
        int j = at - 1;
        while (j >= 0 && !present.Contains(order[j].Hwnd) && order[j].Stacked) j--;
        return j >= 0 && !present.Contains(order[j].Hwnd);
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

        // A stack goes where its first window goes: the others' homes are dropped.
        foreach (var (hwnd, home) in returning)
        {
            if (!_homes.Remove(hwnd)) continue; // went with its stack
            var found = Find(hwnd);
            if (found is null || found.Key.Desktop != home.Desktop || found.Column.StackedOnPrevious) continue;
            var homeKey = new StripKey(home.Desktop, home.Monitor);
            if (found.Key == homeKey) continue;
            var group = found.Strip.Groups[found.Strip.GroupIndexOf(hwnd)];
            var columns = found.Strip.Columns.Skip(group.Start).Take(group.Count).ToList();
            var dest = GetOrCreate(homeKey);
            for (int k = 0; k < columns.Count; k++)
            {
                _homes.Remove(columns[k].Hwnd);
                found.Strip.Remove(columns[k].Hwnd); // leaves it plain
                columns[k].StackedOnPrevious = k > 0;
                dest.Append(columns[k], focus: false);
            }
            Mark(found.Key);
            Mark(homeKey);
        }

        changed.RemoveAll(k => !_strips.ContainsKey(k));
        return changed;
    }
}
