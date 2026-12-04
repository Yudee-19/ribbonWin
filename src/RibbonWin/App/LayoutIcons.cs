using System.Drawing;
using RibbonWin.Core;

namespace RibbonWin.App;

/// <summary>16x16 menu pictures of the layout shapes, drawn at runtime. The caller disposes each bitmap.</summary>
internal static class LayoutIcons
{
    private const int Size = 16;
    private static readonly Color Outline = Color.FromArgb(255, 59, 130, 246);

    /// <summary>The outlines of the shape's cells (<see cref="Presets.CellRects"/>) in the middle 14x14, 1 px apart.</summary>
    public static Bitmap For(LayoutShape shape) => Draw(Presets.CellRects(shape, new Rect(1, 1, 14, 14), 1));

    /// <summary>"Back to the strip": three columns, the outer two cut by the edges.</summary>
    public static Bitmap Strip() => Draw([new Rect(0, 3, 4, 10), new Rect(5, 1, 6, 14), new Rect(12, 3, 4, 10)]);

    private static Bitmap Draw(IEnumerable<Rect> cells)
    {
        var bitmap = new Bitmap(Size, Size);
        using var g = Graphics.FromImage(bitmap);
        g.Clear(Color.Transparent);
        using var pen = new Pen(Outline);
        foreach (var c in cells) g.DrawRectangle(pen, c.X, c.Y, c.Width - 1, c.Height - 1);
        return bitmap;
    }
}
