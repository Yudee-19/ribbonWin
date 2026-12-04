using System.Windows.Media.Animation;
using Wpf = System.Windows;
using WpfControls = System.Windows.Controls;
using WpfInput = System.Windows.Input;
using WpfMedia = System.Windows.Media;
using WpfShapes = System.Windows.Shapes;

namespace RibbonWin.Ui.Controls;

/// <summary>
/// The mini strip of the mockup: small windows side by side behind a "screen" frame in the accent, the parts outside
/// the screen dimmed. Two uses:
/// <list type="bullet">
/// <item>Settings › Strip's preview (<see cref="Interactive"/> false): four windows, the third a stacked pair; the gap
/// follows <see cref="Gap"/> and the last window's width follows <see cref="LastWidth"/>, animated.</item>
/// <item>Settings › Gestures › Try it (<see cref="Interactive"/> true): six labelled windows dragged with the mouse
/// (or the arrow keys) at <see cref="Sensitivity"/>; on release it settles on a window like a three-finger slide.</item>
/// <item>The welcome tour's hero (<see cref="Hero"/>): labelled windows that slide along by themselves
/// (<see cref="StartAutoSlide"/>), one window every 1.8 s.</item>
/// </list>
/// Window title bars use the accent at different strengths, so the preview follows the Windows accent live.
/// </summary>
internal sealed class StripPreview : WpfControls.Border
{
    private const double MiniWidth = 120;
    private const double FullWidth = 260; // "Full" in the preview; the screen frame is about this wide
    private const double TrackInset = 22;
    private const double ScreenInset = 14;
    private const double Overdrag = 40;
    private const double FlickPxPerMs = 0.9;
    private static readonly double[] BarStrength = [0.95, 0.7, 0.55, 0.4, 0.8, 0.6];

    private readonly WpfControls.Canvas _root = new() { ClipToBounds = true };
    private readonly WpfControls.Canvas _track = new();
    private readonly WpfMedia.TranslateTransform _shift = new();
    private readonly WpfShapes.Path _dim = new() { IsHitTestVisible = false };
    private readonly WpfControls.Border _screen = new() { BorderThickness = new Wpf.Thickness(2), CornerRadius = new Wpf.CornerRadius(6), IsHitTestVisible = false };
    private readonly List<Wpf.FrameworkElement> _items = [];
    private readonly string[] _labels;
    private double _gap = 4, _lastWidth = 0.5, _offset;
    private bool _dragging;
    private double _dragStartX, _dragBase;
    private readonly List<(long T, double X)> _samples = [];
    private System.Windows.Threading.DispatcherTimer? _auto;
    private int _autoIndex;

    /// <param name="labels">Null for the Strip preview; window names for Try it.</param>
    public StripPreview(string[]? labels) : this(labels, interactive: labels is not null) { }

    private StripPreview(string[]? labels, bool interactive)
    {
        _labels = labels ?? [];
        Interactive = interactive;
        CornerRadius = new Wpf.CornerRadius(6);
        BorderThickness = new Wpf.Thickness(1);
        SetResourceReference(BackgroundProperty, "SubtleFillColorSecondaryBrush");
        SetResourceReference(BorderBrushProperty, "CardStrokeColorDefaultBrush");
        _track.RenderTransform = _shift;
        _dim.SetResourceReference(WpfShapes.Shape.FillProperty, "SolidBackgroundFillColorBaseBrush");
        _dim.Opacity = 0.45;
        _screen.SetResourceReference(BorderBrushProperty, Theme.AccentBrushKey);
        _root.Children.Add(_track);
        _root.Children.Add(_dim);
        _root.Children.Add(_screen);
        Child = _root;
        Build();
        SizeChanged += (_, _) => Arrange();

        if (Interactive)
        {
            Focusable = true;
            Cursor = WpfInput.Cursors.Hand;
            FocusVisualStyle = null; // the screen frame thickens instead
            GotKeyboardFocus += (_, _) => _screen.BorderThickness = new Wpf.Thickness(3);
            LostKeyboardFocus += (_, _) => _screen.BorderThickness = new Wpf.Thickness(2);
        }
    }

    public bool Interactive { get; }

    /// <summary>The welcome tour's strip: labelled windows, not draggable; <see cref="StartAutoSlide"/> moves it.</summary>
    public static StripPreview Hero(string[] labels, string name)
    {
        var hero = new StripPreview(labels, interactive: false);
        Wpf.Automation.AutomationProperties.SetName(hero, name);
        return hero;
    }

    /// <summary>
    /// Slides one window along every 1.8 s, then back to the start (the mockup's hero). With Windows' animation
    /// effects off it stays still on the first window; that is checked on every tick, so a change applies at once.
    /// </summary>
    public void StartAutoSlide()
    {
        if (_auto is null)
        {
            _auto = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1800) };
            _auto.Tick += (_, _) => AutoStep();
        }
        _autoIndex = 0;
        SetOffset(0, animate: false);
        _auto.Start();
    }

    public void StopAutoSlide()
    {
        _auto?.Stop();
        _autoIndex = 0;
        SetOffset(0, animate: false);
    }

    private void AutoStep()
    {
        _autoIndex = Motion.Enabled ? (_autoIndex + 1) % Math.Max(1, _items.Count - 1) : 0;
        SetOffset(_autoIndex * Step, animate: Motion.Enabled);
    }

    /// <summary>The gap setting in pixels; drawn at half scale, as in the mockup.</summary>
    public double Gap
    {
        get => _gap * 2;
        set
        {
            _gap = Math.Clamp(value, 0, 100) / 2;
            Arrange();
        }
    }

    /// <summary>The new-window width (a fraction of the screen) shown by the last window of the Strip preview.</summary>
    public double LastWidth
    {
        get => _lastWidth;
        set
        {
            if (Math.Abs(_lastWidth - value) < 1e-9) return;
            _lastWidth = value;
            if (Interactive || _items.Count == 0) return;
            var last = _items[^1];
            double to = Math.Round(FullWidth * Math.Clamp(value, 0.1, 1));
            Motion.To(last, WidthProperty, to, 350);
        }
    }

    /// <summary>gestureSensitivity: how far the Try it strip moves per pixel dragged (1.5 is one to one).</summary>
    public double Sensitivity { get; set; } = 1.5;

    private double Step => MiniWidth + _gap;
    private double MaxOffset => Step * Math.Max(0, _items.Count - 3);

    private void Build()
    {
        if (_labels.Length > 0)
        {
            for (int i = 0; i < _labels.Length; i++) _items.Add(Mini(i, 14, _labels[i]));
            if (Interactive)
                Wpf.Automation.AutomationProperties.SetName(this,
                    "Try it: drag across the preview, or press the left and right arrow keys, to slide the strip");
        }
        else
        {
            _items.Add(Mini(0, 14, null));
            _items.Add(Mini(1, 14, null));
            var pair = new WpfControls.Grid { Width = MiniWidth };
            pair.RowDefinitions.Add(new WpfControls.RowDefinition());
            pair.RowDefinitions.Add(new WpfControls.RowDefinition { Height = new Wpf.GridLength(_gap) });
            pair.RowDefinitions.Add(new WpfControls.RowDefinition());
            var top = Mini(2, 10, null);
            var bottom = Mini(3, 10, null);
            WpfControls.Grid.SetRow(bottom, 2);
            pair.Children.Add(top);
            pair.Children.Add(bottom);
            _items.Add(pair);
            var last = Mini(4, 14, null);
            last.Width = Math.Round(FullWidth * _lastWidth);
            _items.Add(last);
            Wpf.Automation.AutomationProperties.SetName(this, "Preview of the strip");
        }
        foreach (var item in _items) _track.Children.Add(item);
    }

    /// <summary>A mini window: an accent title bar and three grey text lines.</summary>
    private static WpfControls.Border Mini(int index, double barHeight, string? label)
    {
        var body = new WpfControls.Grid { ClipToBounds = true };
        var bar = new WpfShapes.Rectangle { Height = barHeight, VerticalAlignment = Wpf.VerticalAlignment.Top, Opacity = BarStrength[index % BarStrength.Length] };
        bar.SetResourceReference(WpfShapes.Shape.FillProperty, Theme.AccentBrushKey);
        body.Children.Add(bar);
        if (barHeight >= 14)
        {
            var lines = new WpfControls.StackPanel { Margin = new Wpf.Thickness(10, 24, 0, 0), Opacity = 0.35 };
            foreach (var w in new[] { 70.0, 60, 76 })
            {
                var line = new WpfShapes.Rectangle { Height = 5, Width = w, RadiusX = 2.5, RadiusY = 2.5, Margin = new Wpf.Thickness(0, 0, 0, 7),
                    HorizontalAlignment = Wpf.HorizontalAlignment.Left };
                line.SetResourceReference(WpfShapes.Shape.FillProperty, "TextFillColorTertiaryBrush");
                lines.Children.Add(line);
            }
            body.Children.Add(lines);
        }
        if (label is not null)
        {
            var text = new WpfControls.TextBlock { Text = label, FontSize = 10, Margin = new Wpf.Thickness(8, 0, 0, 6),
                VerticalAlignment = Wpf.VerticalAlignment.Bottom };
            text.SetResourceReference(WpfControls.TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
            body.Children.Add(text);
        }
        var mini = new WpfControls.Border
        {
            Width = MiniWidth,
            CornerRadius = new Wpf.CornerRadius(5),
            BorderThickness = new Wpf.Thickness(1),
            Child = body,
        };
        mini.SetResourceReference(BackgroundProperty, "SolidBackgroundFillColorTertiaryBrush");
        mini.SetResourceReference(BorderBrushProperty, "CardStrokeColorDefaultBrush");
        // Rounded corners clip the title bar.
        mini.Loaded += (_, _) => ClipRounded(mini);
        mini.SizeChanged += (_, _) => ClipRounded(mini);
        return mini;
    }

    private static void ClipRounded(WpfControls.Border mini)
    {
        if (mini.Child is not Wpf.FrameworkElement body || body.ActualWidth <= 0) return;
        body.Clip = new WpfMedia.RectangleGeometry(new Wpf.Rect(0, 0, body.ActualWidth, body.ActualHeight), 4, 4);
    }

    /// <summary>Places the screen frame, the dimmed outside and the windows for the current size and gap.</summary>
    private void Arrange()
    {
        double w = _root.ActualWidth, h = _root.ActualHeight;
        if (w <= 0 || h <= 0) return;
        var screen = new Wpf.Rect(w * 0.25, ScreenInset, w * 0.5, Math.Max(0, h - 2 * ScreenInset));
        WpfControls.Canvas.SetLeft(_screen, screen.X);
        WpfControls.Canvas.SetTop(_screen, screen.Y);
        _screen.Width = screen.Width;
        _screen.Height = screen.Height;
        _dim.Data = new WpfMedia.CombinedGeometry(WpfMedia.GeometryCombineMode.Exclude,
            new WpfMedia.RectangleGeometry(new Wpf.Rect(0, 0, w, h)), new WpfMedia.RectangleGeometry(screen, 6, 6));

        double x = w * 0.25, itemHeight = Math.Max(0, h - 2 * TrackInset);
        WpfControls.Canvas.SetTop(_track, TrackInset);
        foreach (var item in _items)
        {
            item.Height = itemHeight;
            if (item is WpfControls.Grid pair) pair.RowDefinitions[1].Height = new Wpf.GridLength(_gap);
            WpfControls.Canvas.SetLeft(item, x);
            x += item.Width + _gap;
        }
        if (Interactive) SetOffset(Math.Clamp(_offset, 0, MaxOffset), animate: false);
    }

    private void SetOffset(double offset, bool animate)
    {
        _offset = offset;
        if (animate) Motion.To(_shift, WpfMedia.TranslateTransform.XProperty, -offset, 550);
        else
        {
            _shift.BeginAnimation(WpfMedia.TranslateTransform.XProperty, null);
            _shift.X = -offset;
        }
    }

    /// <summary>A screen reader gets the preview's name (a Border has no automation peer of its own).</summary>
    protected override Wpf.Automation.Peers.AutomationPeer OnCreateAutomationPeer() =>
        new IllustrationAutomationPeer(this, Interactive ? Wpf.Automation.Peers.AutomationControlType.Custom
            : Wpf.Automation.Peers.AutomationControlType.Image);

    // ---- Try it ----

    protected override void OnMouseLeftButtonDown(WpfInput.MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (!Interactive) return;
        Focus();
        _dragging = CaptureMouse();
        _dragStartX = e.GetPosition(this).X;
        _dragBase = _offset;
        _samples.Clear();
        _samples.Add((Environment.TickCount64, _dragStartX));
        SetOffset(_offset, animate: false); // stop a settle in progress where it is
        e.Handled = true;
    }

    protected override void OnMouseMove(WpfInput.MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_dragging) return;
        double x = e.GetPosition(this).X;
        double k = Sensitivity / 1.5;
        SetOffset(Math.Clamp(_dragBase - (x - _dragStartX) * k, -Overdrag, MaxOffset + Overdrag), animate: false);
        _samples.Add((Environment.TickCount64, x));
        if (_samples.Count > 6) _samples.RemoveAt(0);
    }

    protected override void OnMouseLeftButtonUp(WpfInput.MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_dragging) return;
        _dragging = false;
        ReleaseMouseCapture();
        var (t0, x0) = _samples[0];
        var (t1, x1) = _samples[^1];
        double velocity = (x1 - x0) / Math.Max(1, t1 - t0); // px per ms, positive = dragged right
        double target = Math.Round(_offset / Step) * Step;
        if (Math.Abs(velocity) > FlickPxPerMs) target += velocity < 0 ? Step : -Step;
        SetOffset(Math.Clamp(target, 0, MaxOffset), animate: true);
    }

    protected override void OnLostMouseCapture(WpfInput.MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (!_dragging) return;
        _dragging = false;
        SetOffset(Math.Clamp(Math.Round(_offset / Step) * Step, 0, MaxOffset), animate: true);
    }

    protected override void OnKeyDown(WpfInput.KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!Interactive || e.Key is not (WpfInput.Key.Left or WpfInput.Key.Right)) return;
        double target = Math.Round(_offset / Step) * Step + (e.Key == WpfInput.Key.Right ? Step : -Step);
        SetOffset(Math.Clamp(target, 0, MaxOffset), animate: true);
        e.Handled = true;
    }
}
