namespace RibbonWin.Core;

public enum DragKind { Move, Resize }

/// <summary>Tells a user's drag by the caption (a move) from a border resize, from the window's rect before and after.</summary>
public static class DragClassifier
{
    public const int DefaultTolerancePx = 4;

    /// <summary>
    /// A move if the size stayed the same (within <paramref name="tolerancePx"/>). Otherwise a resize, if an edge stayed
    /// in place on each axis (dragging a border or corner keeps the opposite edges). A size change that moved every edge
    /// is Windows snapping a caption drag to a screen edge (e.g. the left half): that counts as a move.
    /// </summary>
    public static DragKind Classify(Rect start, Rect end, int tolerancePx = DefaultTolerancePx)
    {
        bool Near(int a, int b) => Math.Abs(a - b) <= tolerancePx;
        if (Near(start.Width, end.Width) && Near(start.Height, end.Height)) return DragKind.Move;
        bool keptX = Near(start.X, end.X) || Near(start.Right, end.Right);
        bool keptY = Near(start.Y, end.Y) || Near(start.Bottom, end.Bottom);
        return keptX && keptY ? DragKind.Resize : DragKind.Move;
    }
}
