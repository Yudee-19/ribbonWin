using RibbonWin.Core.Ui;
using Wpf = System.Windows;
using WpfControls = System.Windows.Controls;
using WpfShapes = System.Windows.Shapes;

namespace RibbonWin.Ui.Controls;

/// <summary>
/// The app's mark (<see cref="BrandMark"/>) in a <c>size</c> square: the focused column in brand yellow, the side
/// columns tuned for the app's light or dark mode. The colors are the theme's brand brushes, so it follows light/dark
/// and High Contrast live.
/// </summary>
internal sealed class AppGlyph : WpfControls.Grid
{
    public AppGlyph() : this(20) { }

    public AppGlyph(double size)
    {
        Width = size;
        Height = size;
        Focusable = false;
        UseLayoutRounding = true;
        var mark = BrandMark.Fit(0, 0, size, size);
        foreach (var c in mark.Columns)
        {
            var bar = new WpfShapes.Rectangle
            {
                HorizontalAlignment = Wpf.HorizontalAlignment.Left,
                VerticalAlignment = Wpf.VerticalAlignment.Top,
                Margin = new Wpf.Thickness(c.X, c.Y, 0, 0),
                Width = c.Width,
                Height = c.Height,
                RadiusX = c.Radius,
                RadiusY = c.Radius,
            };
            bar.SetResourceReference(WpfShapes.Shape.FillProperty,
                c == mark.Focus ? Theme.BrandFocusBrushKey : Theme.BrandSideBrushKey);
            Children.Add(bar);
        }
    }
}
