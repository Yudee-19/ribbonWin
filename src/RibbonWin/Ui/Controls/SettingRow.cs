using Wpf = System.Windows;
using WpfControls = System.Windows.Controls;
using WpfMedia = System.Windows.Media;

namespace RibbonWin.Ui.Controls;

/// <summary>
/// A Settings card row (mockup <c>.row</c>): an icon, a title, a line of help text, an optional inline message (a
/// warning or a confirmation), and the row's control on the right (the Content). Its template is in SettingsStyles.xaml.
/// </summary>
internal sealed class SettingRow : WpfControls.ContentControl
{
    public static readonly Wpf.DependencyProperty IconProperty =
        Wpf.DependencyProperty.Register(nameof(Icon), typeof(WpfMedia.Geometry), typeof(SettingRow));
    public static readonly Wpf.DependencyProperty TitleProperty =
        Wpf.DependencyProperty.Register(nameof(Title), typeof(string), typeof(SettingRow));
    public static readonly Wpf.DependencyProperty TextProperty =
        Wpf.DependencyProperty.Register(nameof(Text), typeof(string), typeof(SettingRow));
    public static readonly Wpf.DependencyProperty MessageProperty =
        Wpf.DependencyProperty.Register(nameof(Message), typeof(string), typeof(SettingRow),
            new Wpf.PropertyMetadata(null, (d, _) => ((SettingRow)d).OnMessageChanged()));
    public static readonly Wpf.DependencyProperty IsWarningProperty =
        Wpf.DependencyProperty.Register(nameof(IsWarning), typeof(bool), typeof(SettingRow));

    static SettingRow() =>
        DefaultStyleKeyProperty.OverrideMetadata(typeof(SettingRow), new Wpf.FrameworkPropertyMetadata(typeof(SettingRow)));

    public SettingRow() => Focusable = false;

    public WpfMedia.Geometry? Icon { get => (WpfMedia.Geometry?)GetValue(IconProperty); set => SetValue(IconProperty, value); }
    public string? Title { get => (string?)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string? Text { get => (string?)GetValue(TextProperty); set => SetValue(TextProperty, value); }

    /// <summary>An inline message under the text (null hides it). It rises in when it changes.</summary>
    public string? Message { get => (string?)GetValue(MessageProperty); set => SetValue(MessageProperty, value); }

    /// <summary>Shows <see cref="Message"/> in the caution colour (a problem) rather than as a quiet note.</summary>
    public bool IsWarning { get => (bool)GetValue(IsWarningProperty); set => SetValue(IsWarningProperty, value); }

    private static void SetHelpText(Wpf.DependencyObject element, string text)
    {
        if (element is WpfControls.Control) Wpf.Automation.AutomationProperties.SetHelpText(element, text);
        if (element is WpfControls.Control and not WpfControls.UserControl) return; // its parts are its own
        foreach (var child in Wpf.LogicalTreeHelper.GetChildren(element).OfType<Wpf.DependencyObject>()) SetHelpText(child, text);
    }

    private void OnMessageChanged()
    {
        // The row's controls carry the message too, so a screen reader reads it with the control that was used.
        if (Content is Wpf.DependencyObject content) SetHelpText(content, Message ?? "");
        if (Message is null || GetTemplateChild("MessageText") is not Wpf.UIElement text) return;
        Motion.Rise(text, 4, 250);
        // A message that appears in answer to an action is announced by screen readers.
        if (Wpf.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(text) is { } peer)
            peer.RaiseAutomationEvent(Wpf.Automation.Peers.AutomationEvents.LiveRegionChanged);
    }
}
