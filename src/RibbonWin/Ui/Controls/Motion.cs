using System.Windows.Media.Animation;
using Wpf = System.Windows;
using WpfMedia = System.Windows.Media;

namespace RibbonWin.Ui.Controls;

/// <summary>
/// The Settings window's short motions. Every one is skipped when Windows' "Animation effects" setting is off
/// (<see cref="Wpf.SystemParameters.ClientAreaAnimation"/>), which is read each time so a change applies at once.
/// </summary>
internal static class Motion
{
    public static bool Enabled => Wpf.SystemParameters.ClientAreaAnimation;

    /// <summary>The mockup's cubic-bezier(.2,.8,.2,1): a quick start that settles softly.</summary>
    public static IEasingFunction Settle { get; } = Frozen(new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5 });

    /// <summary>A small overshoot, for the switch knob and the nav pill.</summary>
    public static IEasingFunction Pop { get; } = Frozen(new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.4 });

    /// <summary>Fade in and rise 8 px (page change, an inline message appearing).</summary>
    public static void Rise(Wpf.UIElement element, double distance = 8, int ms = 300)
    {
        if (element.RenderTransform is not WpfMedia.TranslateTransform shift || shift.IsFrozen)
            element.RenderTransform = shift = new WpfMedia.TranslateTransform();
        if (!Enabled)
        {
            element.BeginAnimation(Wpf.UIElement.OpacityProperty, null);
            shift.BeginAnimation(WpfMedia.TranslateTransform.YProperty, null);
            return;
        }
        element.BeginAnimation(Wpf.UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(ms * 2 / 3)));
        shift.BeginAnimation(WpfMedia.TranslateTransform.YProperty,
            new DoubleAnimation(distance, 0, TimeSpan.FromMilliseconds(ms)) { EasingFunction = Settle });
    }

    /// <summary>Animates (or, with animations off, sets) a property to <paramref name="to"/>.</summary>
    public static void To(Wpf.Media.Animation.IAnimatable target, Wpf.DependencyProperty property, double to, int ms,
        IEasingFunction? ease = null)
    {
        if (Enabled)
            target.BeginAnimation(property, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease ?? Settle });
        else
        {
            target.BeginAnimation(property, null);
            ((Wpf.DependencyObject)target).SetValue(property, to);
        }
    }

    private static T Frozen<T>(T freezable) where T : Wpf.Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
