using System.Windows.Interop;
using System.Windows.Media.Animation;
using RibbonWin.Core;
using RibbonWin.Core.Ui;
using RibbonWin.Win32;
using Drawing = System.Drawing;
using Wpf = System.Windows;
using WpfControls = System.Windows.Controls;
using WpfInput = System.Windows.Input;
using WpfMedia = System.Windows.Media;
using WpfShapes = System.Windows.Shapes;

namespace RibbonWin.Ui;

/// <summary>
/// The tray flyout (mockup "Tray" stage): status, the big Tiling on/paused toggle, the 7 layouts, Settings, Help, Back
/// to the strip and Quit. Opens above the tray icon with a short rise (skipped when Windows' animation effects are
/// off) and closes when it loses focus or on Esc.
/// </summary>
internal partial class TrayFlyout : Wpf.Window
{
    private const int MarginDip = 12;

    private static readonly (LayoutShape Shape, HotkeyAction Hotkey)[] Layouts =
    [
        (LayoutShape.Two, HotkeyAction.LayoutTwo),
        (LayoutShape.Three, HotkeyAction.LayoutThree),
        (LayoutShape.StackLeft, HotkeyAction.LayoutStackLeft),
        (LayoutShape.StackRight, HotkeyAction.LayoutStackRight),
        (LayoutShape.Four, HotkeyAction.LayoutFour),
        (LayoutShape.Five, HotkeyAction.LayoutFive),
        (LayoutShape.Six, HotkeyAction.LayoutSix),
    ];

    private readonly IUiController _controller;
    private readonly Drawing.Point _anchor;
    private readonly Drawing.Rectangle? _iconRect;
    private readonly Action<string?> _showSettings;
    private readonly bool _closeOnDeactivate;
    private bool _closing;

    /// <param name="anchor">Where the user clicked (physical pixels): layouts act on that monitor.</param>
    /// <param name="iconRect">The tray icon's rect, to sit above it; null places it by <paramref name="anchor"/>.</param>
    /// <param name="closeOnDeactivate">False only for <c>--preview-ui</c>, so the flyout can be looked at.</param>
    public TrayFlyout(IUiController controller, Theme theme, Drawing.Point anchor, Drawing.Rectangle? iconRect,
        Action<string?> showSettings, bool closeOnDeactivate)
    {
        _controller = controller;
        _anchor = anchor;
        _iconRect = iconRect;
        _showSettings = showSettings;
        _closeOnDeactivate = closeOnDeactivate;
        InitializeComponent();
        WindowEffects.Attach(this, theme, UiNative.DWMSBT_TRANSIENTWINDOW);
        BuildShapes();

        _controller.PausedChanged += OnPausedChanged;
        _controller.StatusChanged += OnStatusChanged;
        Closed += (_, _) =>
        {
            _controller.PausedChanged -= OnPausedChanged;
            _controller.StatusChanged -= OnStatusChanged;
        };
        Deactivated += (_, _) => { if (_closeOnDeactivate) CloseSoon(); };
        Closing += (_, _) => _closing = true;
        KeyDown += (_, e) => { if (e.Key == WpfInput.Key.Escape) Close(); };
        SizeChanged += (_, _) => Reposition();
        DpiChanged += (_, _) => Reposition();
        Toggle.ApplyTemplate();
        ShowStatus(animate: false);
    }

    /// <summary>Shows, places and focuses the flyout, then plays the open animation.</summary>
    public void Open()
    {
        Show();
        Reposition();
        Activate();
        // Keyboard focus starts on the window (Esc works, Tab enters the toggle); the focus ring only shows on Tab.
        if (!Wpf.SystemParameters.ClientAreaAnimation) return;
        var ease = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 6 };
        Root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
        RootShift.BeginAnimation(WpfMedia.TranslateTransform.YProperty,
            new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(280)) { EasingFunction = ease });
    }

    private void CloseSoon() => Dispatcher.BeginInvoke(() => { if (!_closing) Close(); });

    private void OnPausedChanged() => ShowStatus(animate: true);

    /// <summary>Counts changed while open: only the subtitle moves.</summary>
    private void OnStatusChanged() => Subtitle.Text = StatusText.FlyoutSubtitle(_controller.Paused, _controller.WindowCount);

    private void ShowStatus(bool animate)
    {
        bool paused = _controller.Paused;
        Subtitle.Text = StatusText.FlyoutSubtitle(paused, _controller.WindowCount);
        ToggleTitle.Text = StatusText.ToggleTitle(paused);
        ToggleHint.Text = StatusText.ToggleHint(paused);
        Toggle.SetValue(Wpf.Automation.AutomationProperties.NameProperty, $"{ToggleTitle.Text}. {ToggleHint.Text}");
        ToggleTitle.SetResourceReference(WpfControls.TextBlock.ForegroundProperty,
            paused ? "TextFillColorPrimaryBrush" : Theme.OnAccentBrushKey);
        ToggleIcon.Data = WpfMedia.Geometry.Parse(paused ? "M7,5 L15,10 L7,15 Z" : "M7,5 L7,15 M13,5 L13,15");
        foreach (WpfControls.Button b in Shapes.Children) b.IsEnabled = !paused; // layouts do nothing while paused
        BackToStrip.IsEnabled = !paused;

        if (Toggle.Template.FindName("AccentLayer", Toggle) is not WpfControls.Border layer) return;
        double target = paused ? 0 : 1;
        if (animate && Wpf.SystemParameters.ClientAreaAnimation)
            layer.BeginAnimation(OpacityProperty, new DoubleAnimation(target, TimeSpan.FromMilliseconds(200)));
        else
        {
            layer.BeginAnimation(OpacityProperty, null);
            layer.Opacity = target;
        }
    }

    private void BuildShapes()
    {
        const double W = 30, H = 24;
        foreach (var (shape, hotkey) in Layouts)
        {
            var canvas = new WpfControls.Canvas { Width = W, Height = H };
            foreach (var r in Presets.CellRects(shape, new Rect(0, 0, (int)W, (int)H), 2))
            {
                var cell = new WpfShapes.Rectangle { Width = r.Width, Height = r.Height, RadiusX = 1.5, RadiusY = 1.5 };
                cell.SetResourceReference(WpfShapes.Shape.FillProperty, "TextFillColorSecondaryBrush");
                WpfControls.Canvas.SetLeft(cell, r.X);
                WpfControls.Canvas.SetTop(cell, r.Y);
                canvas.Children.Add(cell);
            }
            var name = ShortcutRules.FriendlyName(hotkey);
            var shortcut = _controller.ShortcutText(hotkey);
            var button = new WpfControls.Button
            {
                Content = canvas,
                Style = (Wpf.Style)FindResource("ShapeButton"),
                ToolTip = shortcut is null ? name : $"{name} · {shortcut}",
            };
            Wpf.Automation.AutomationProperties.SetName(button, name);
            if (shortcut is not null) Wpf.Automation.AutomationProperties.SetAcceleratorKey(button, shortcut);
            button.PreviewMouseLeftButtonDown += (_, _) => Press(button);
            button.Click += (_, _) =>
            {
                Close();
                _controller.ApplyPreset(shape, _anchor);
            };
            Shapes.Children.Add(button);
        }
    }

    /// <summary>
    /// The mockup's press feedback: a quick shrink and back. The style's ScaleTransform is shared by every button and
    /// frozen, so each button gets its own transform before it is animated; a cosmetic animation must never take the
    /// app down, so any failure is logged and ignored.
    /// </summary>
    private static void Press(WpfControls.Button button)
    {
        if (!Wpf.SystemParameters.ClientAreaAnimation) return;
        try
        {
            if (button.RenderTransform is not WpfMedia.ScaleTransform scale || scale.IsFrozen)
                button.RenderTransform = scale = new WpfMedia.ScaleTransform();
            var press = new DoubleAnimation(1, 0.94, TimeSpan.FromMilliseconds(100)) { AutoReverse = true };
            scale.BeginAnimation(WpfMedia.ScaleTransform.ScaleXProperty, press);
            scale.BeginAnimation(WpfMedia.ScaleTransform.ScaleYProperty, press);
        }
        catch (Exception ex)
        {
            Log.Error("The layout button's press animation failed.", ex);
        }
    }

    private void OnToggle(object sender, Wpf.RoutedEventArgs e)
    {
        if (_controller.Paused) _controller.Resume(); else _controller.Pause();
    }

    private void OnSettings(object sender, Wpf.RoutedEventArgs e)
    {
        Close();
        _showSettings(null);
    }

    private void OnHelp(object sender, Wpf.RoutedEventArgs e)
    {
        Close();
        _showSettings("help");
    }

    private void OnBackToStrip(object sender, Wpf.RoutedEventArgs e)
    {
        Close();
        _controller.BackToStrip(_anchor);
    }

    private void OnQuit(object sender, Wpf.RoutedEventArgs e)
    {
        Close();
        _controller.Quit();
    }

    /// <summary>
    /// Places the flyout in physical pixels: centered over the tray icon (else the click), inside the work area of
    /// that monitor, 12 px clear of the taskbar. Runs again when WPF resizes it (content, or a DPI change on arrival).
    /// </summary>
    private void Reposition()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == 0 || !Native.GetWindowRect(hwnd, out var r)) return;
        int w = r.Right - r.Left, h = r.Bottom - r.Top;
        var center = _iconRect is { } ir ? new Drawing.Point(ir.X + ir.Width / 2, ir.Y + ir.Height / 2) : _anchor;
        var work = Monitors.AtPoint(center.X, center.Y).WorkArea;
        int margin = (int)Math.Round(MarginDip * WpfMedia.VisualTreeHelper.GetDpi(this).DpiScaleX);

        int x = Math.Clamp(center.X - w / 2, work.X + margin, Math.Max(work.X + margin, work.Right - w - margin));
        bool iconAtTop = center.Y < work.Y + work.Height / 2;
        int y = iconAtTop
            ? Math.Max(work.Y, _iconRect?.Bottom ?? work.Y) + margin
            : Math.Min(work.Bottom, _iconRect?.Top ?? work.Bottom) - h - margin;
        Native.SetWindowPos(hwnd, 0, x, y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
    }
}
