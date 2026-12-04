namespace RibbonWin.Core;

public enum LayoutShape { Full, Two, Three, StackLeft, StackRight, Four, Five, Six }

public static class Presets
{
    public static int Cells(LayoutShape shape) => shape switch
    {
        LayoutShape.Full => 1,
        LayoutShape.Two => 2,
        LayoutShape.Three => 3,
        LayoutShape.StackLeft => 3,
        LayoutShape.StackRight => 3,
        LayoutShape.Four => 4,
        LayoutShape.Five => 5,
        LayoutShape.Six => 6,
        _ => throw new ArgumentOutOfRangeException(nameof(shape)),
    };

    /// <summary>The requested shape if there are enough windows, else by count: 1 Full, 2 Two, 3 StackLeft, 4 Four, 5 Five.</summary>
    public static LayoutShape FitFor(LayoutShape requested, int windows)
    {
        if (windows >= Cells(requested)) return requested;
        return windows switch
        {
            <= 1 => LayoutShape.Full,
            2 => LayoutShape.Two,
            3 => LayoutShape.StackLeft,
            4 => LayoutShape.Four,
            _ => LayoutShape.Five,
        };
    }

    public static IReadOnlyList<Rect> CellRects(LayoutShape shape, Rect workArea, int gap)
    {
        switch (shape)
        {
            case LayoutShape.Full: return Rows(workArea, gap, 1);
            case LayoutShape.Two: return Rows(workArea, gap, 2);
            case LayoutShape.Three: return Rows(workArea, gap, 3);
            case LayoutShape.Four: return Rows(workArea, gap, 2, 2);
            case LayoutShape.Five: return Rows(workArea, gap, 3, 2);
            case LayoutShape.Six: return Rows(workArea, gap, 3, 3);
            case LayoutShape.StackLeft:
            {
                var cols = Rows(workArea, gap, 2); // left, right full height
                var split = RowsSplit(cols[0], 0, gap, 1, 1);
                return [split[0], split[1], cols[1]];
            }
            case LayoutShape.StackRight:
            {
                var cols = Rows(workArea, gap, 2);
                var split = RowsSplit(cols[1], 0, gap, 1, 1);
                return [cols[0], split[0], split[1]];
            }
            default: throw new ArgumentOutOfRangeException(nameof(shape));
        }
    }

    /// <summary>The cell above and below (same column of cells), or -1.</summary>
    public static int[] UpDownNeighbors(LayoutShape shape, int cell)
    {
        var rects = CellRects(shape, new Rect(0, 0, 6000, 6000), 0);
        if (cell < 0 || cell >= rects.Count) return [-1, -1];
        var r = rects[cell];
        int cx = r.X + r.Width / 2;
        int up = -1, down = -1;
        for (int i = 0; i < rects.Count; i++)
        {
            if (i == cell) continue;
            var o = rects[i];
            if (cx < o.X || cx >= o.Right) continue;
            if (o.Bottom <= r.Y && (up < 0 || o.Bottom > rects[up].Bottom)) up = i;
            else if (o.Y >= r.Bottom && (down < 0 || o.Y < rects[down].Y)) down = i;
        }
        return [up, down];
    }

    // Rows of equal height; each row has the given number of equal-width cells. Gaps all round (outer and between).
    private static IReadOnlyList<Rect> Rows(Rect area, int gap, params int[] perRow) => RowsSplit(area, gap, gap, perRow);

    private static IReadOnlyList<Rect> RowsSplit(Rect area, int outerGap, int gap, params int[] perRow)
    {
        var result = new List<Rect>();
        int rows = perRow.Length;
        int availH = area.Height - 2 * outerGap - (rows - 1) * gap;
        for (int r = 0; r < rows; r++)
        {
            int y0 = area.Y + outerGap + r * gap + availH * r / rows;
            int y1 = area.Y + outerGap + r * gap + availH * (r + 1) / rows;
            int n = perRow[r];
            int availW = area.Width - 2 * outerGap - (n - 1) * gap;
            for (int c = 0; c < n; c++)
            {
                int x0 = area.X + outerGap + c * gap + availW * c / n;
                int x1 = area.X + outerGap + c * gap + availW * (c + 1) / n;
                result.Add(new Rect(x0, y0, x1 - x0, y1 - y0));
            }
        }
        return result;
    }
}
