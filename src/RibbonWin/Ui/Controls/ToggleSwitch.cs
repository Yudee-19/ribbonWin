using Wpf = System.Windows;
using WpfControls = System.Windows.Controls;
using WpfMedia = System.Windows.Media;

namespace RibbonWin.Ui.Controls;

/// <summary>
/// The Windows 11 on/off switch (a CheckBox, so screen readers get its toggle state): accent fill when on, the knob
/// slides with a small overshoot. Its template (in SettingsStyles.xaml) names the parts "Fill" and "KnobShift".
/// </summary>
internal sealed class ToggleSwitch : WpfControls.CheckBox
{
    private const double KnobTravel = 20;

    static ToggleSwitch() =>
        DefaultStyleKeyProperty.OverrideMetadata(typeof(ToggleSwitch), new Wpf.FrameworkPropertyMetadata(typeof(ToggleSwitch)));

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        Show(animate: false);
    }

    protected override void OnChecked(Wpf.RoutedEventArgs e)
    {
        base.OnChecked(e);
        Show(animate: true);
    }

    protected override void OnUnchecked(Wpf.RoutedEventArgs e)
    {
        base.OnUnchecked(e);
        Show(animate: true);
    }

    private void Show(bool animate)
    {
        if (GetTemplateChild("Fill") is not Wpf.UIElement fill || GetTemplateChild("KnobShift") is not WpfMedia.TranslateTransform shift)
            return;
        bool on = IsChecked == true;
        if (animate)
        {
            Motion.To(fill, OpacityProperty, on ? 1 : 0, 200);
            Motion.To(shift, WpfMedia.TranslateTransform.XProperty, on ? KnobTravel : 0, 250, Motion.Pop);
        }
        else
        {
            fill.BeginAnimation(OpacityProperty, null);
            fill.Opacity = on ? 1 : 0;
            shift.BeginAnimation(WpfMedia.TranslateTransform.XProperty, null);
            shift.X = on ? KnobTravel : 0;
        }
    }
}
