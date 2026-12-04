namespace RibbonWin.Core;

/// <summary>
/// Spots a touchpad frame whose tip-contact IDs differ from the previous frame's while the count stays the same
/// (one finger lifted and another landed between two frames). The reader then reports a lift (0 contacts) before
/// the new frame, so the gesture ends cleanly instead of the centroid jumping.
/// </summary>
public sealed class ContactIdTracker
{
    private readonly List<uint> _last = [];

    /// <summary>Records <paramref name="tipIds"/> as the current set; true if the set changed at the same non-zero count.</summary>
    public bool IsBreak(IReadOnlyCollection<uint> tipIds)
    {
        var sorted = tipIds.Order().ToList();
        bool changed = sorted.Count > 0 && sorted.Count == _last.Count && !sorted.SequenceEqual(_last);
        _last.Clear();
        _last.AddRange(sorted);
        return changed;
    }

    public void Reset() => _last.Clear();
}

/// <summary>Windows' own three-finger swipe setting (HKCU ...\PrecisionTouchPad\ThreeFingerSlideEnabled).</summary>
public static class WindowsSwipeSetting
{
    /// <summary>
    /// True unless the value is explicitly 0. A missing value means Windows' default, which is on.
    /// </summary>
    public static bool IsOn(object? registryValue) => registryValue switch
    {
        int i => i != 0,
        long l => l != 0,
        _ => true,
    };
}
