namespace RibbonWin.Core.Ui;

/// <summary>One column of the mark: a rounded rect in the caller's coordinates (pixels or DIPs).</summary>
public readonly record struct MarkColumn(double X, double Y, double Width, double Height, double Radius)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
}

/// <summary>The three columns of the mark, left to right; <see cref="Focus"/> is the yellow (focused) one.</summary>
public readonly record struct MarkLayout(MarkColumn Left, MarkColumn Focus, MarkColumn Right)
{
    public IReadOnlyList<MarkColumn> Columns => [Left, Focus, Right];
}

/// <summary>
/// RibbonWin's mark, as on the website and the Store listing: a 22 x 20 unit drawing of three rounded columns
/// (left x0 y2 w6 h16, focused x8 y0 w8 h20, right x18 y2 w4 h16, corner radius 2 units). Every logo in the app
/// (tray, title bar, Settings, flyout, toast) and packaging/RibbonWin.Package/make-logos.ps1 draw from this geometry;
/// the script mirrors <see cref="Snapped"/> and the plate constants, so keep the two in step.
/// </summary>
public static class BrandMark
{
    public const double UnitsWide = 22;
    public const double UnitsHigh = 20;
    public const double CornerUnits = 2;

    /// <summary>The app icon's navy plate: corner radius as a fraction of its size.</summary>
    public const double PlateCornerFraction = 0.22;

    /// <summary>The mark's height on the plate, as a fraction of the plate's height.</summary>
    public const double PlateMarkFraction = 0.62;

    // Colors as 0xAARRGGBB.
    public const uint Yellow = 0xFFFFC233;
    /// <summary>The focused column on light surfaces: a deeper yellow, so it holds up against white.</summary>
    public const uint YellowOnLight = 0xFFF2A900;
    public const uint NavyTop = 0xFF26305E;
    public const uint NavyBottom = 0xFF0E1430;
    /// <summary>Side columns on the navy plate and tiles (#C9D0F0 at alpha 150).</summary>
    public const uint SideOnNavy = 0x96C9D0F0;
    /// <summary>Side columns on a dark app or taskbar surface (#C9D0F0 at ~65 %).</summary>
    public const uint SideOnDark = 0xA6C9D0F0;
    /// <summary>Side columns on a light surface (#26305E at ~55 %).</summary>
    public const uint SideOnLight = 0x8C26305E;

    /// <summary>The unplated mark's colors for a light or dark surface (focused, sides), as 0xAARRGGBB.</summary>
    public static (uint Focus, uint Side) SurfaceColors(bool lightSurface) =>
        lightSurface ? (YellowOnLight, SideOnLight) : (Yellow, SideOnDark);

    /// <summary>The mark as large as fits the box, centred, aspect kept; exact (unsnapped) coordinates.</summary>
    public static MarkLayout Fit(double x, double y, double width, double height)
    {
        double u = Math.Max(0, Math.Min(width / UnitsWide, height / UnitsHigh));
        double left = x + (width - UnitsWide * u) / 2;
        double top = y + (height - UnitsHigh * u) / 2;
        MarkColumn Col(double cx, double cy, double cw, double ch) =>
            new(left + cx * u, top + cy * u, cw * u, ch * u, Math.Min(CornerUnits * u, cw * u / 2));
        return new(Col(0, 2, 6, 16), Col(8, 0, 8, 20), Col(18, 2, 4, 16));
    }

    /// <summary>
    /// <see cref="Fit"/> with every edge on whole pixels, so small icons stay crisp: each column is at least 1 px wide
    /// and tall and the two gaps at least 1 px. Corner radii shrink to fit the snapped columns.
    /// </summary>
    public static MarkLayout Snapped(double x, double y, double width, double height)
    {
        var f = Fit(x, y, width, height);
        double u = f.Focus.Height / UnitsHigh;
        double[] e = [Px(f.Left.X), Px(f.Left.Right), Px(f.Focus.X), Px(f.Focus.Right), Px(f.Right.X), Px(f.Right.Right)];
        for (int i = 1; i < e.Length; i++) e[i] = Math.Max(e[i], e[i - 1] + 1);
        // Pushing right can overrun the box: pull back from the right edge, keeping the minimums.
        double limit = Math.Max(Px(x + width), e[0] + e.Length - 1);
        e[^1] = Math.Min(e[^1], limit);
        for (int i = e.Length - 2; i >= 0; i--) e[i] = Math.Min(e[i], e[i + 1] - 1);

        double fTop = Px(f.Focus.Y), fBottom = Math.Max(Px(f.Focus.Bottom), fTop + 1);
        double sTop = Px(f.Left.Y), sBottom = Math.Max(Px(f.Left.Bottom), sTop + 1);
        MarkColumn Col(double l, double r, double t, double b) =>
            new(l, t, r - l, b - t, Math.Min(CornerUnits * u, Math.Min(r - l, b - t) / 2));
        return new(Col(e[0], e[1], sTop, sBottom), Col(e[2], e[3], fTop, fBottom), Col(e[4], e[5], sTop, sBottom));
    }

    /// <summary>The mark <paramref name="markHeight"/> tall, centred on (cx, cy), snapped to pixels.</summary>
    public static MarkLayout Centered(double cx, double cy, double markHeight)
    {
        double w = markHeight * UnitsWide / UnitsHigh;
        return Snapped(cx - w / 2, cy - markHeight / 2, w, markHeight);
    }

    /// <summary>The mark on the app icon's plate (a <paramref name="size"/> px square), snapped to pixels.</summary>
    public static MarkLayout OnPlate(int size) => Centered(size / 2.0, size / 2.0, size * PlateMarkFraction);

    /// <summary>The plate's corner radius in pixels.</summary>
    public static double PlateRadius(int size) => size * PlateCornerFraction;

    /// <summary>Rounds half up (the same in the PowerShell mirror, which can't use banker's rounding by default).</summary>
    private static double Px(double v) => Math.Floor(v + 0.5);
}
