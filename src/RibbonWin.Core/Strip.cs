namespace RibbonWin.Core;

public sealed class Column(nint hwnd, double width)
{
    public nint Hwnd { get; } = hwnd;
    public double Width { get; set; } = width;
    public bool IsMaximized { get; set; }
}

public sealed class Strip
{
    private readonly List<Column> _columns = new();

    public IReadOnlyList<Column> Columns => _columns;
    public int FocusIndex { get; private set; } = -1;
    public Column? Focused => FocusIndex >= 0 ? _columns[FocusIndex] : null;
    public int ScrollOffset { get; set; }

    public void InsertAfterFocused(Column c) => Insert(c, FocusIndex + 1, focus: true);

    public void Append(Column c, bool focus) => Insert(c, _columns.Count, focus);

    public void Insert(Column c, int index, bool focus)
    {
        index = Math.Clamp(index, 0, _columns.Count);
        _columns.Insert(index, c);
        if (focus || FocusIndex < 0) FocusIndex = index;
        else if (index <= FocusIndex) FocusIndex++;
    }

    public bool Remove(nint hwnd)
    {
        int i = IndexOf(hwnd);
        if (i < 0) return false;
        _columns.RemoveAt(i);
        if (_columns.Count == 0) FocusIndex = -1;
        else if (i < FocusIndex) FocusIndex--;
        else if (i == FocusIndex) FocusIndex = Math.Min(i, _columns.Count - 1);
        return true;
    }

    public int IndexOf(nint hwnd) => _columns.FindIndex(c => c.Hwnd == hwnd);

    public bool Focus(nint hwnd)
    {
        int i = IndexOf(hwnd);
        if (i < 0) return false;
        FocusIndex = i;
        return true;
    }

    public nint? Neighbor(int dir)
    {
        if (FocusIndex < 0) return null;
        int i = FocusIndex + dir;
        return i >= 0 && i < _columns.Count ? _columns[i].Hwnd : null;
    }

    public bool MoveFocused(int dir)
    {
        if (FocusIndex < 0) return false;
        int j = FocusIndex + dir;
        if (j < 0 || j >= _columns.Count) return false;
        (_columns[FocusIndex], _columns[j]) = (_columns[j], _columns[FocusIndex]);
        FocusIndex = j;
        return true;
    }

    public void MoveTo(nint hwnd, int newIndex)
    {
        int i = IndexOf(hwnd);
        if (i < 0) return;
        var c = _columns[i];
        _columns.RemoveAt(i);
        newIndex = Math.Clamp(newIndex, 0, _columns.Count);
        _columns.Insert(newIndex, c);
        FocusIndex = newIndex;
    }
}
