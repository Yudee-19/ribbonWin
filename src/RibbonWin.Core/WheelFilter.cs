namespace RibbonWin.Core;

/// <summary>Decides which wheel events the Alt+scroll hook takes, and converts wheel deltas to strip pixels.</summary>
public static class WheelFilter
{
    public const double PxPerNotch = 160;
    private const double Notch = 120;

    /// <summary>
    /// True only when gestures are enabled and Alt is held. Both wheels are handled (sideways scroll and the
    /// vertical wheel); <paramref name="horizontal"/> is part of the signature so callers pass the full context.
    /// </summary>
    public static bool ShouldHandle(bool altDown, bool enabled, bool horizontal) => enabled && altDown;

    /// <summary>
    /// The hook's full decision: Alt held, enabled, and the pointer (<paramref name="x"/>, <paramref name="y"/>, screen
    /// px) inside one of <paramref name="slidable"/>, the monitors whose current-desktop strip can slide. Anywhere else
    /// Alt+wheel belongs to the app under the pointer.
    /// </summary>
    public static bool ShouldHandle(bool altDown, bool enabled, bool horizontal, int x, int y, IReadOnlyList<Rect> slidable)
    {
        if (!ShouldHandle(altDown, enabled, horizontal)) return false;
        foreach (var r in slidable)
            if (x >= r.X && x < r.Right && y >= r.Y && y < r.Bottom) return true;
        return false;
    }

    /// <summary>
    /// Strip offset change in px: 160 px per 120 units. Horizontal positive (scroll right) moves content left,
    /// so the offset grows. Vertical positive (wheel up) means earlier columns, so the offset shrinks.
    /// </summary>
    public static double ToPixels(int delta, bool horizontal) => delta / Notch * PxPerNotch * (horizontal ? 1 : -1);
}
