namespace RibbonWin.Core;

public sealed class Column(nint hwnd, double width)
{
    private double _width = width;

    public nint Hwnd { get; } = hwnd;

    /// <summary>The column's width step. Setting it on a column in a strip sets its whole group (stack).</summary>
    public double Width
    {
        get => _width;
        set
        {
            if (Owner is not { } strip || !strip.SetGroupWidth(Hwnd, value)) _width = value;
        }
    }

    public bool IsMaximized { get; set; }

    /// <summary>
    /// Stacked under the column before it: it belongs to that column's group (stack). Never set on a strip's first
    /// column. <see cref="Strip.Insert"/> and <see cref="Strip.StackIntoLeft"/> keep the group's width equal; prefer
    /// them to setting this on a column already in a strip.
    /// </summary>
    public bool StackedOnPrevious { get; set; }

    /// <summary>The strip holding this column, for <see cref="Width"/>; null when in none.</summary>
    internal Strip? Owner { get; set; }

    /// <summary>When it was last focused (0: not since it joined its group); a group remembers its newest.</summary>
    internal long FocusStamp { get; set; }

    internal void SetOwnWidth(double width) => _width = width;
}

/// <summary>A group (stack) of columns <c>Start..Start+Count-1</c>: one column and the ones stacked under it.</summary>
public readonly record struct ColumnGroup(int Start, int Count)
{
    public int End => Start + Count;
}

/// <summary>
/// The windows of one strip, left to right. A group (stack) is a column with <see cref="Column.StackedOnPrevious"/>
/// false followed by the flagged columns under it; an unstacked strip has groups of 1. <see cref="FocusIndex"/> is a
/// column (window) index.
/// </summary>
public sealed class Strip
{
    private static long _stampCounter;
    private readonly List<Column> _columns = new();

    public IReadOnlyList<Column> Columns => _columns;
    public int FocusIndex { get; private set; } = -1;
    public Column? Focused => FocusIndex >= 0 ? _columns[FocusIndex] : null;
    public int ScrollOffset { get; set; }

    /// <summary>The groups (stacks), left to right.</summary>
    public IReadOnlyList<ColumnGroup> Groups
    {
        get
        {
            var groups = new List<ColumnGroup>();
            for (int i = 0; i < _columns.Count;)
            {
                int end = GroupEnd(i);
                groups.Add(new ColumnGroup(i, end - i));
                i = end;
            }
            return groups;
        }
    }

    /// <summary>The index of the window's group in <see cref="Groups"/>, or -1 if it isn't in this strip.</summary>
    public int GroupIndexOf(nint hwnd)
    {
        int i = IndexOf(hwnd);
        return i < 0 ? -1 : GroupIndexAt(i);
    }

    /// <summary>The group's remembered focus: its last-focused window, else its first. Null if out of range.</summary>
    public nint? RememberedWindow(int groupIndex)
    {
        var groups = Groups;
        if (groupIndex < 0 || groupIndex >= groups.Count) return null;
        var g = groups[groupIndex];
        return _columns[RememberedIndex(g.Start, g.End)].Hwnd;
    }

    /// <summary>Inserts right of the focused window's group (never into a stack) and focuses it.</summary>
    public void InsertAfterFocused(Column c) => Insert(c, FocusIndex + 1, focus: true);

    public void Append(Column c, bool focus) => Insert(c, _columns.Count, focus);

    /// <summary>
    /// Inserts at a column index. A plain column landing inside a stack goes right after that stack; a column with
    /// <see cref="Column.StackedOnPrevious"/> joins the group before <paramref name="index"/> and takes its width (at
    /// index 0 it becomes plain).
    /// </summary>
    public void Insert(Column c, int index, bool focus)
    {
        index = Math.Clamp(index, 0, _columns.Count);
        if (index == 0) c.StackedOnPrevious = false;
        if (c.StackedOnPrevious) c.SetOwnWidth(_columns[GroupStart(index - 1)].Width);
        else while (index < _columns.Count && _columns[index].StackedOnPrevious) index++;

        c.Owner = this;
        c.FocusStamp = 0;
        _columns.Insert(index, c);
        if (focus || FocusIndex < 0) SetFocus(index);
        else if (index <= FocusIndex) FocusIndex++;
    }

    /// <summary>
    /// Removes a window. If it was a stack's top, the next one becomes the top; the removed column is left plain. If it
    /// was focused and in a stack, focus goes to the window above it (the new top if it was the top), which the stack
    /// remembers; otherwise to the column now at its index (or the new last).
    /// </summary>
    public bool Remove(nint hwnd)
    {
        int i = IndexOf(hwnd);
        if (i < 0) return false;
        int start = GroupStart(i);
        bool stacked = GroupEnd(start) - start > 1;
        var c = Detach(i);
        c.StackedOnPrevious = false;
        c.Owner = null;
        c.FocusStamp = 0;
        if (_columns.Count == 0) FocusIndex = -1;
        else if (i < FocusIndex) FocusIndex--;
        else if (i == FocusIndex && stacked) SetFocus(i > start ? i - 1 : i);
        else if (i == FocusIndex) FocusIndex = Math.Min(i, _columns.Count - 1);
        return true;
    }

    public int IndexOf(nint hwnd) => _columns.FindIndex(c => c.Hwnd == hwnd);

    /// <summary>Focuses the window; its group remembers it.</summary>
    public bool Focus(nint hwnd)
    {
        int i = IndexOf(hwnd);
        if (i < 0) return false;
        SetFocus(i);
        return true;
    }

    /// <summary>The window in the next column (by window, not group) in <paramref name="dir"/>.</summary>
    public nint? Neighbor(int dir)
    {
        if (FocusIndex < 0) return null;
        int i = FocusIndex + dir;
        return i >= 0 && i < _columns.Count ? _columns[i].Hwnd : null;
    }

    /// <summary>The remembered focus (else the first window) of the group <paramref name="dir"/> from the focused one.</summary>
    public nint? NeighborGroupWindow(int dir) =>
        FocusIndex < 0 ? null : RememberedWindow(GroupIndexAt(FocusIndex) + dir);

    /// <summary>The window above (-1) or below (+1) the focused one in its stack; no wrap.</summary>
    public nint? NeighborInGroup(int dir)
    {
        if (FocusIndex < 0) return null;
        int j = FocusIndex + dir;
        if (j < 0 || j >= _columns.Count || GroupStart(j) != GroupStart(FocusIndex)) return null;
        return _columns[j].Hwnd;
    }

    /// <summary>Swaps the focused window's whole group with the group <paramref name="dir"/> from it.</summary>
    public bool MoveFocused(int dir)
    {
        if (FocusIndex < 0) return false;
        var groups = Groups;
        int gi = GroupIndexAt(FocusIndex), gj = gi + dir;
        if (gj < 0 || gj >= groups.Count) return false;
        var focused = _columns[FocusIndex];
        var parts = groups.Select(g => _columns.GetRange(g.Start, g.Count)).ToList();
        (parts[gi], parts[gj]) = (parts[gj], parts[gi]);
        Rebuild(parts);
        FocusIndex = _columns.IndexOf(focused);
        return true;
    }

    /// <summary>
    /// Moves the window's whole group so it becomes group <paramref name="newGroupIndex"/> (clamped), and focuses the
    /// window. Without stacks this is a column index.
    /// </summary>
    public void MoveTo(nint hwnd, int newGroupIndex)
    {
        int i = IndexOf(hwnd);
        if (i < 0) return;
        var groups = Groups;
        int gi = GroupIndexAt(i);
        var parts = groups.Select(g => _columns.GetRange(g.Start, g.Count)).ToList();
        var moved = parts[gi];
        parts.RemoveAt(gi);
        parts.Insert(Math.Clamp(newGroupIndex, 0, parts.Count), moved);
        Rebuild(parts);
        SetFocus(IndexOf(hwnd));
    }

    /// <summary>
    /// Moves the window to the bottom of the group left of its own, taking that group's width. False if its group is
    /// the first (or it isn't in this strip).
    /// </summary>
    public bool StackIntoLeft(nint hwnd)
    {
        int i = IndexOf(hwnd);
        if (i < 0 || GroupIndexAt(i) == 0) return false;
        var focused = Focused;
        int start = GroupStart(i);
        var c = Detach(i);
        // The previous group ends right where the window's own group starts.
        c.StackedOnPrevious = true;
        c.SetOwnWidth(_columns[GroupStart(start - 1)].Width);
        c.FocusStamp = 0;
        _columns.Insert(start, c);
        Refocus(focused, c);
        return true;
    }

    /// <summary>
    /// Takes the window out of its stack: it becomes its own group right after it, with the same width. The stack
    /// remembers the window that was above it (or the new top). False if the window isn't stacked.
    /// </summary>
    public bool Unstack(nint hwnd)
    {
        int i = IndexOf(hwnd);
        if (i < 0) return false;
        int start = GroupStart(i), end = GroupEnd(start);
        if (end - start < 2) return false;
        var focused = Focused;
        var c = Detach(i);
        Stamp(_columns[i == start ? start : i - 1]);
        c.StackedOnPrevious = false;
        c.SetOwnWidth(_columns[start].Width);
        c.FocusStamp = 0;
        _columns.Insert(end - 1, c);
        Refocus(focused, c);
        return true;
    }

    /// <summary>Sets the width of the window's whole group. False if the window isn't in this strip.</summary>
    public bool SetGroupWidth(nint hwnd, double width)
    {
        int i = IndexOf(hwnd);
        if (i < 0) return false;
        int start = GroupStart(i), end = GroupEnd(start);
        for (int j = start; j < end; j++) _columns[j].SetOwnWidth(width);
        return true;
    }

    private int GroupStart(int i)
    {
        while (i > 0 && _columns[i].StackedOnPrevious) i--;
        return i;
    }

    /// <summary>Exclusive end of the group starting at <paramref name="start"/>.</summary>
    private int GroupEnd(int start)
    {
        int end = start + 1;
        while (end < _columns.Count && _columns[end].StackedOnPrevious) end++;
        return end;
    }

    private int GroupIndexAt(int i)
    {
        int g = 0;
        for (int j = 1; j <= i; j++)
            if (!_columns[j].StackedOnPrevious) g++;
        return g;
    }

    private int RememberedIndex(int start, int end)
    {
        int best = start;
        for (int j = start; j < end; j++)
            if (_columns[j].FocusStamp > _columns[best].FocusStamp) best = j;
        return best;
    }

    /// <summary>
    /// Takes column <paramref name="i"/> out of the list, keeping its group whole: a removed top hands the top to the
    /// next window, and if it was the group's remembered focus the group falls back to its first window.
    /// </summary>
    private Column Detach(int i)
    {
        var c = _columns[i];
        int start = GroupStart(i), end = GroupEnd(start);
        bool wasRemembered = c.FocusStamp > 0 && RememberedIndex(start, end) == i;
        if (!c.StackedOnPrevious && i + 1 < _columns.Count && _columns[i + 1].StackedOnPrevious)
            _columns[i + 1].StackedOnPrevious = false;
        _columns.RemoveAt(i);
        if (wasRemembered)
            for (int j = start; j < end - 1; j++) _columns[j].FocusStamp = 0;
        return c;
    }

    private void Rebuild(List<List<Column>> parts)
    {
        _columns.Clear();
        foreach (var part in parts)
        {
            part[0].StackedOnPrevious = false;
            _columns.AddRange(part);
        }
    }

    private void SetFocus(int i)
    {
        FocusIndex = i;
        if (i >= 0) Stamp(_columns[i]);
    }

    /// <summary>
    /// Keeps <see cref="FocusIndex"/> on the same window after <paramref name="moved"/> changed group; if that is the
    /// focused window, its new group remembers it.
    /// </summary>
    private void Refocus(Column? focused, Column moved)
    {
        FocusIndex = focused is null ? -1 : _columns.IndexOf(focused);
        if (focused == moved) Stamp(moved);
    }

    private static void Stamp(Column c) => c.FocusStamp = Interlocked.Increment(ref _stampCounter);
}
