using Wpf = System.Windows;
using WpfControls = System.Windows.Controls;
using WpfShapes = System.Windows.Shapes;

namespace RibbonWin.Ui.Controls;

/// <summary>The app glyph: three bars at full, 75 % and 50 % accent (as the tray icon and the mockup).</summary>
internal sealed class AppGlyph : WpfControls.Grid
{
    public AppGlyph() : this(20, 2) { }

    public AppGlyph(double size, double gap)
    {
        Width = size;
        Height = size;
        Focusable = false;
        double[] opacity = [1, 0.75, 0.5];
        for (int i = 0; i < 3; i++)
        {
            if (i > 0) ColumnDefinitions.Add(new WpfControls.ColumnDefinition { Width = new Wpf.GridLength(gap) });
            ColumnDefinitions.Add(new WpfControls.ColumnDefinition());
            var bar = new WpfShapes.Rectangle { RadiusX = 1, RadiusY = 1, Opacity = opacity[i] };
            bar.SetResourceReference(WpfShapes.Shape.FillProperty, Theme.AccentBrushKey);
            SetColumn(bar, i * 2);
            Children.Add(bar);
        }
    }
}
