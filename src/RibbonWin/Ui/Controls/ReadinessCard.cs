using RibbonWin.Core.Ui;
using Wpf = System.Windows;
using WpfAutomation = System.Windows.Automation;
using WpfControls = System.Windows.Controls;
using WpfInput = System.Windows.Input;
using WpfMedia = System.Windows.Media;
using WpfShapes = System.Windows.Shapes;

namespace RibbonWin.Ui.Controls;

/// <summary>
/// The touchpad readiness box (Settings › Gestures and the tour's swipes step): a round mark (✓ ready, ! Windows'
/// swipes are on, i no touchpad), a title and a line of text, and "Open touchpad settings" in the warning state.
/// <list type="bullet">
/// <item>Screen readers: the mark is <see cref="Decorative"/>; the title is a live region carrying the whole status,
/// announced when the state changes (a Border has no automation peer, so it can't be the one that speaks).</item>
/// <item>The mark pops in when the state changes (skipped with animation effects off).</item>
/// <item>When the button goes away while it has the keyboard focus, the focus moves on to the next control.</item>
/// </list>
/// </summary>
internal sealed class ReadinessCard : WpfControls.Border
{
    private readonly WpfShapes.Ellipse _dot = new();
    private readonly WpfControls.TextBlock _mark = new()
    {
        FontSize = 12, FontWeight = Wpf.FontWeights.Bold,
        HorizontalAlignment = Wpf.HorizontalAlignment.Center, VerticalAlignment = Wpf.VerticalAlignment.Center,
    };
    private readonly WpfMedia.ScaleTransform _pop = new();
    private readonly WpfControls.TextBlock _title = new()
    {
        FontSize = 14, FontWeight = Wpf.FontWeights.SemiBold, Margin = new Wpf.Thickness(0, 0, 0, 3),
        TextWrapping = Wpf.TextWrapping.Wrap,
    };
    private readonly WpfControls.TextBlock _text = new();
    private ReadinessState? _state;

    /// <param name="primaryFix">The fix button in the accent (the tour) rather than a plain button (Settings).</param>
    public ReadinessCard(bool primaryFix)
    {
        Style = (Wpf.Style)Wpf.Application.Current.FindResource("RwCard");
        MinHeight = 0;

        var markGrid = new WpfControls.Grid { Width = 20, Height = 20, RenderTransform = _pop, RenderTransformOrigin = new Wpf.Point(0.5, 0.5) };
        markGrid.Children.Add(_dot);
        markGrid.Children.Add(_mark);
        _mark.SetResourceReference(WpfControls.TextBlock.ForegroundProperty, "TextOnAccentFillColorPrimaryBrush");
        var mark = new Decorative { Child = markGrid, Margin = new Wpf.Thickness(0, 1, 12, 0), VerticalAlignment = Wpf.VerticalAlignment.Top };
        WpfControls.DockPanel.SetDock(mark, WpfControls.Dock.Left);

        FixButton = new WpfControls.Button
        {
            Content = "Open touchpad settings", VerticalAlignment = Wpf.VerticalAlignment.Center,
            Margin = new Wpf.Thickness(16, 0, 0, 0),
        };
        if (primaryFix) FixButton.Style = (Wpf.Style)Wpf.Application.Current.FindResource("RwPrimaryButton");
        FixButton.Click += (_, _) => FixClicked?.Invoke();
        WpfControls.DockPanel.SetDock(FixButton, WpfControls.Dock.Right);

        _title.SetResourceReference(WpfControls.TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
        WpfAutomation.AutomationProperties.SetLiveSetting(_title, WpfAutomation.AutomationLiveSetting.Polite);
        _text.Style = (Wpf.Style)Wpf.Application.Current.FindResource("RwRowText");
        _text.FontSize = 13;
        _text.LineHeight = 19;
        _text.Margin = new Wpf.Thickness(0);
        var words = new WpfControls.StackPanel();
        words.Children.Add(_title);
        words.Children.Add(_text);

        var dock = new WpfControls.DockPanel();
        dock.Children.Add(mark);
        dock.Children.Add(FixButton);
        dock.Children.Add(words);
        Child = dock;
    }

    /// <summary>"Open touchpad settings" was clicked.</summary>
    public event Action? FixClicked;

    public WpfControls.Button FixButton { get; }

    /// <summary>Shows a state with its wording; a change from the previous state pops the mark and is announced.</summary>
    public void Show(ReadinessState state, string title, string text)
    {
        _title.Text = title;
        _text.Text = text;
        WpfAutomation.AutomationProperties.SetName(_title, $"{title}. {text}");

        bool fix = state == ReadinessState.WindowsSwipesOn;
        if (!fix && FixButton.IsKeyboardFocusWithin)
            FixButton.MoveFocus(new WpfInput.TraversalRequest(WpfInput.FocusNavigationDirection.Next));
        FixButton.Visibility = fix ? Wpf.Visibility.Visible : Wpf.Visibility.Collapsed;

        _mark.Text = state switch { ReadinessState.Ready => "✓", ReadinessState.WindowsSwipesOn => "!", _ => "i" };
        _dot.SetResourceReference(WpfShapes.Shape.FillProperty, state switch
        {
            ReadinessState.Ready => "SystemFillColorSuccessBrush",
            ReadinessState.WindowsSwipesOn => "SystemFillColorCautionBrush",
            _ => "TextFillColorTertiaryBrush",
        });
        SetResourceReference(BorderBrushProperty, fix ? "SystemFillColorCautionBrush" : "CardStrokeColorDefaultBrush");

        if (_state is not null && _state != state)
        {
            _pop.BeginAnimation(WpfMedia.ScaleTransform.ScaleXProperty, null);
            _pop.BeginAnimation(WpfMedia.ScaleTransform.ScaleYProperty, null);
            _pop.ScaleX = _pop.ScaleY = Motion.Enabled ? 0.3 : 1;
            Motion.To(_pop, WpfMedia.ScaleTransform.ScaleXProperty, 1, 350, Motion.Pop);
            Motion.To(_pop, WpfMedia.ScaleTransform.ScaleYProperty, 1, 350, Motion.Pop);
            if (Wpf.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(_title) is { } peer)
                peer.RaiseAutomationEvent(Wpf.Automation.Peers.AutomationEvents.LiveRegionChanged);
        }
        _state = state;
    }
}
