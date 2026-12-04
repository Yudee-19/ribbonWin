namespace RibbonWin.Core;

/// <summary>Tracks which windows were touched most recently, to pick windows for a layout.</summary>
public sealed class Recency
{
    private readonly List<nint> _touched = []; // oldest first

    public void Touch(nint hwnd)
    {
        _touched.Remove(hwnd);
        _touched.Add(hwnd);
    }

    public void Forget(nint hwnd) => _touched.Remove(hwnd);

    public IReadOnlyList<nint> Pick(nint focused, IReadOnlyList<nint> stripOrder, int focusedIndex,
        Func<nint, bool> eligible, int count)
    {
        var result = new List<nint>();
        var seen = new HashSet<nint>();
        bool Add(nint h)
        {
            if (result.Count >= count || !eligible(h) || !seen.Add(h)) return false;
            result.Add(h);
            return true;
        }

        Add(focused);
        for (int i = _touched.Count - 1; i >= 0 && result.Count < count; i--) Add(_touched[i]);

        var untouched = new List<(nint Hwnd, int Index)>();
        for (int i = 0; i < stripOrder.Count; i++)
            if (!_touched.Contains(stripOrder[i])) untouched.Add((stripOrder[i], i));
        foreach (var (h, _) in untouched
                     .OrderBy(t => Math.Abs(t.Index - focusedIndex))
                     .ThenByDescending(t => t.Index))
            Add(h);
        return result;
    }
}
