using System.Windows.Interop;
using System.Windows.Media.Imaging;
using RibbonWin.Core.Ui;
using RibbonWin.Ui.Controls;
using RibbonWin.Win32;
using Drawing = System.Drawing;
using Wpf = System.Windows;
using WpfControls = System.Windows.Controls;
using WpfMedia = System.Windows.Media;
using WpfShapes = System.Windows.Shapes;

namespace RibbonWin.Ui.Preferences;

/// <summary>
/// The Settings window (spec Goal 2, mockup "Settings" stage): a left nav with six pages, Mica, and no Save button:
/// every change applies at once through <see cref="SettingsSession"/>. Pages are created when first shown and kept.
/// </summary>
internal partial class SettingsWindow : Wpf.Window
{
    private static readonly (SettingsPage Page, string Label, string Icon)[] NavItems =
    [
        (SettingsPage.Strip, "Strip", "M1.5,3 h4 v10 h-4 Z M6.5,3 h4 v10 h-4 Z M11.5,3 h3 v10 h-3 Z"),
        (SettingsPage.Shortcuts, "Shortcuts", "M1.5,4 h13 v8 h-13 Z M4,7 h1 M7,7 h1 M10,7 h1 M5,9.5 h6"),
        (SettingsPage.Gestures, "Gestures", "M1.5,3 h13 v10 h-13 Z M4.5,8 a1,1 0 1 0 2,0 a1,1 0 1 0 -2,0 M7,8 a1,1 0 1 0 2,0 a1,1 0 1 0 -2,0 M9.5,8 a1,1 0 1 0 2,0 a1,1 0 1 0 -2,0"),
        (SettingsPage.Layouts, "Layouts", "M1.5,2.5 h6 v5 h-6 Z M8.5,2.5 h6 v5 h-6 Z M1.5,8.5 h6 v5 h-6 Z M8.5,8.5 h6 v5 h-6 Z"),
        (SettingsPage.Apps, "Apps", "M2,2 h5 v5 h-5 Z M9,2 h5 v5 h-5 Z M2,9 h5 v5 h-5 Z M9.5,11.5 h4 M11.5,9.5 v4"),
        (SettingsPage.Help, "Help and about", "M1.5,8 a6.5,6.5 0 1 0 13,0 a6.5,6.5 0 1 0 -13,0 M8,7 v4 M8,5 h0.01"),
    ];

    private readonly IUiController _controller;
    private readonly Theme _theme;
    private readonly Func<bool> _showWelcome;
    private readonly SettingsSession _session;
    private readonly Dictionary<SettingsPage, ISettingsPageView> _pages = [];
    private ISettingsPageView? _current;

    /// <param name="showWelcome">Opens the welcome tour; false while it isn't available (Help says so).</param>
    public SettingsWindow(IUiController controller, Theme theme, Func<bool> showWelcome)
    {
        _controller = controller;
        _theme = theme;
        _showWelcome = showWelcome;
        _session = new SettingsSession(controller);
        InitializeComponent();
        WindowEffects.Attach(this, theme, UiNative.DWMSBT_MAINWINDOW);
        GlyphHost.Content = new AppGlyph(30, 3);
        foreach (var (_, label, icon) in NavItems) Nav.Items.Add(NavItem(label, icon));

        _session.Changed += OnSettingsChanged;
        _controller.PausedChanged += OnStatusChanged;
        _controller.StatusChanged += OnStatusChanged;
        _theme.Changed += ShowIcon;
        // Pages re-read what can change outside (touchpad readiness, open apps) when they are shown, not on every
        // activation, so coming back to the window keeps a page's inline messages.
        Deactivated += (_, _) => _current?.OnHidden();
        Closed += (_, _) =>
        {
            _current?.OnHidden();
            _session.Changed -= OnSettingsChanged;
            _controller.PausedChanged -= OnStatusChanged;
            _controller.StatusChanged -= OnStatusChanged;
            _theme.Changed -= ShowIcon;
            _session.Dispose(); // saves a slider change still waiting
            _controller.SuspendHotkeys(false);
        };

        ShowIcon();
        ShowStatus();
        Nav.SelectedIndex = 0;
    }

    public void ShowPage(SettingsPage page) => Nav.SelectedIndex = (int)page;

    private void OnNav(object sender, WpfControls.SelectionChangedEventArgs e)
    {
        if (Nav.SelectedIndex < 0) return;
        var page = NavItems[Nav.SelectedIndex].Page;
        _current?.OnHidden();
        if (!_pages.TryGetValue(page, out var view)) _pages[page] = view = Create(page);
        _current = view;
        PageHost.Content = view;
        view.OnShown();
        Scroller.ScrollToTop();
        Motion.Rise(PageHost);
        GrowPill(Nav.ItemContainerGenerator.ContainerFromIndex(Nav.SelectedIndex) as WpfControls.ListBoxItem);
    }

    private ISettingsPageView Create(SettingsPage page) => page switch
    {
        SettingsPage.Strip => new StripPage(_session),
        SettingsPage.Shortcuts => new ShortcutsPage(_session),
        SettingsPage.Gestures => new GesturesPage(_session),
        SettingsPage.Layouts => new LayoutsPage(_session, Center),
        SettingsPage.Apps => new AppsPage(_session),
        _ => new HelpPage(_session, _showWelcome),
    };

    private void OnSettingsChanged() => _current?.Refresh();

    private void OnStatusChanged()
    {
        ShowStatus();
        _current?.Refresh();
    }

    private void ShowStatus() => NavStatus.Text = StatusText.FlyoutSubtitle(_controller.Paused, _controller.WindowCount);

    /// <summary>The window's centre in physical pixels: Layouts act on the monitor the window is on.</summary>
    private Drawing.Point Center()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != 0 && Native.GetWindowRect(hwnd, out var r)) return new Drawing.Point((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2);
        return Drawing.Point.Empty;
    }

    /// <summary>The title-bar and taskbar icon: the glyph in the current accent.</summary>
    private void ShowIcon()
    {
        var c = _theme.Palette.FillFor(AccentPalette.AppsUseLightTheme());
        using var icon = Glyph.CreateIcon(32, Drawing.Color.FromArgb(c.R, c.G, c.B), out var handle);
        try
        {
            var source = Imaging.CreateBitmapSourceFromHIcon(handle, Wpf.Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            Icon = source;
        }
        finally
        {
            Native.DestroyIcon(handle);
        }
    }

    private static WpfControls.ListBoxItem NavItem(string label, string icon)
    {
        var path = new WpfShapes.Path
        {
            Data = WpfMedia.Geometry.Parse(icon), Width = 16, Height = 16, Stretch = WpfMedia.Stretch.None,
            StrokeThickness = 1.3, Margin = new Wpf.Thickness(0, 0, 12, 0), VerticalAlignment = Wpf.VerticalAlignment.Center,
        };
        path.SetResourceReference(WpfShapes.Shape.StrokeProperty, "TextFillColorPrimaryBrush");
        var text = new WpfControls.TextBlock { Text = label, FontSize = 14, VerticalAlignment = Wpf.VerticalAlignment.Center };
        text.SetResourceReference(WpfControls.TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
        var content = new WpfControls.StackPanel { Orientation = WpfControls.Orientation.Horizontal };
        content.Children.Add(path);
        content.Children.Add(text);
        var item = new WpfControls.ListBoxItem { Content = content };
        Wpf.Automation.AutomationProperties.SetName(item, label); // what a screen reader says for the item
        return item;
    }

    /// <summary>The selected item's accent pill grows in (mockup), unless animations are off.</summary>
    private static void GrowPill(WpfControls.ListBoxItem? item)
    {
        if (item is null) return;
        item.ApplyTemplate();
        if (item.Template.FindName("Pill", item) is not WpfShapes.Rectangle pill || pill.RenderTransform is not WpfMedia.ScaleTransform scale) return;
        if (scale.IsFrozen) pill.RenderTransform = scale = new WpfMedia.ScaleTransform();
        scale.ScaleY = 0;
        Motion.To(scale, WpfMedia.ScaleTransform.ScaleYProperty, 1, 250, Motion.Pop);
    }
}
