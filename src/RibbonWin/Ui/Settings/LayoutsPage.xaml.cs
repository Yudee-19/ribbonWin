using System.Windows.Media.Animation;
using RibbonWin.Core;
using RibbonWin.Core.Ui;
using RibbonWin.Ui.Controls;
using Wpf = System.Windows;
using WpfControls = System.Windows.Controls;
using WpfMedia = System.Windows.Media;
using WpfShapes = System.Windows.Shapes;

namespace RibbonWin.Ui.Preferences;

/// <summary>
/// Settings › Layouts (mockup "Layouts" pane): the 7 shapes as pictures with their shortcuts. A click applies the shape
/// to the monitor the Settings window is on. The cells light up one after another on hover.
/// </summary>
internal partial class LayoutsPage : WpfControls.UserControl, ISettingsPageView
{
    private const double MinCardWidth = 150;
    private const double PicWidth = 128, PicHeight = 60;

    private readonly LayoutsModel _model;
    private readonly List<(WpfControls.Button Button, HotkeyAction Hotkey, WpfControls.TextBlock Shortcut, List<WpfShapes.Rectangle> Cells)> _cards = [];

    public LayoutsPage(SettingsSession session, Func<System.Drawing.Point> settingsWindowCenter)
    {
        _model = new LayoutsModel(session, settingsWindowCenter);
        InitializeComponent();
        foreach (var (shape, hotkey) in LayoutsModel.Shapes) AddCard(shape, hotkey);
        SizeChanged += (_, _) => ShapesGrid.Columns = Math.Max(1, (int)((ActualWidth + 10) / (MinCardWidth + 10)));
        Refresh();
    }

    public void OnShown()
    {
        Note.Visibility = Wpf.Visibility.Collapsed;
        Refresh();
    }

    public void OnHidden() { }

    public void Refresh()
    {
        bool paused = _model.Paused;
        foreach (var (button, hotkey, shortcut, _) in _cards)
        {
            button.IsEnabled = !paused;
            shortcut.Text = _model.ShortcutOf(hotkey);
            Wpf.Automation.AutomationProperties.SetName(button, ShortcutRules.FriendlyName(hotkey));
            Wpf.Automation.AutomationProperties.SetAcceleratorKey(button, shortcut.Text);
        }
        if (paused) ShowNote("Tiling is paused. Resume it on the Strip page to use a layout.");
        else if (Note.Text.StartsWith("Tiling is paused", StringComparison.Ordinal)) Note.Visibility = Wpf.Visibility.Collapsed;
    }

    private void AddCard(LayoutShape shape, HotkeyAction hotkey)
    {
        var pic = new WpfControls.Canvas { Width = PicWidth, Height = PicHeight };
        var cells = new List<WpfShapes.Rectangle>();
        foreach (var r in Presets.CellRects(shape, new Rect(0, 0, (int)PicWidth, (int)PicHeight), 4))
        {
            var cell = new WpfShapes.Rectangle { Width = r.Width, Height = r.Height, RadiusX = 3, RadiusY = 3, Opacity = 0.35 };
            cell.SetResourceReference(WpfShapes.Shape.FillProperty, Theme.AccentBrushKey);
            WpfControls.Canvas.SetLeft(cell, r.X);
            WpfControls.Canvas.SetTop(cell, r.Y);
            pic.Children.Add(cell);
            cells.Add(cell);
        }
        var frame = new WpfControls.Border
        {
            Height = 74, CornerRadius = new Wpf.CornerRadius(5), BorderThickness = new Wpf.Thickness(1),
            Margin = new Wpf.Thickness(0, 0, 0, 10), Child = new WpfControls.Viewbox { Child = pic, Stretch = WpfMedia.Stretch.Fill, Margin = new Wpf.Thickness(2) },
        };
        frame.SetResourceReference(WpfControls.Border.BackgroundProperty, "SubtleFillColorSecondaryBrush");
        frame.SetResourceReference(WpfControls.Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        var name = new WpfControls.TextBlock { Text = ShortcutRules.FriendlyName(hotkey), FontSize = 13, FontWeight = Wpf.FontWeights.SemiBold };
        name.SetResourceReference(WpfControls.TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
        var shortcut = new WpfControls.TextBlock { FontSize = 12 };
        shortcut.SetResourceReference(WpfControls.TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        var content = new WpfControls.StackPanel();
        content.Children.Add(frame);
        content.Children.Add(name);
        content.Children.Add(shortcut);

        var button = new WpfControls.Button { Content = content, Style = (Wpf.Style)FindResource("ShapeButton"), RenderTransform = new WpfMedia.TranslateTransform() };
        button.MouseEnter += (_, _) => Light(cells, button, on: true);
        button.MouseLeave += (_, _) => Light(cells, button, on: false);
        button.Click += (_, _) => ShowNote(_model.Apply(shape, hotkey));
        _cards.Add((button, hotkey, shortcut, cells));
        ShapesGrid.Children.Add(button);
    }

    /// <summary>Hover: the card lifts 1 px and its cells light up one after another (mockup), or at once with animations off.</summary>
    private static void Light(List<WpfShapes.Rectangle> cells, WpfControls.Button button, bool on)
    {
        if (!Motion.Enabled)
        {
            foreach (var c in cells)
            {
                c.BeginAnimation(OpacityProperty, null);
                c.Opacity = on ? 0.8 : 0.35;
            }
            return;
        }
        for (int i = 0; i < cells.Count; i++)
            cells[i].BeginAnimation(OpacityProperty,
                new DoubleAnimation(on ? 0.8 : 0.35, TimeSpan.FromMilliseconds(200)) { BeginTime = TimeSpan.FromMilliseconds(on ? i * 40 : 0) });
        if (button.RenderTransform is WpfMedia.TranslateTransform lift)
            Motion.To(lift, WpfMedia.TranslateTransform.YProperty, on ? -1 : 0, 150);
    }

    private void ShowNote(string text)
    {
        bool changed = Note.Text != text || Note.Visibility != Wpf.Visibility.Visible;
        Note.Text = text;
        Note.Visibility = Wpf.Visibility.Visible;
        if (changed) Motion.Rise(Note, 4, 250);
    }
}
