using System.Windows.Automation.Peers;
using Wpf = System.Windows;
using WpfControls = System.Windows.Controls;

namespace RibbonWin.Ui.Controls;

/// <summary>
/// A drawing made of WPF elements (the tour's touchpad, the strip previews). A plain Border or Grid has no automation
/// peer, so its AutomationProperties.Name never reaches a screen reader; this one is an Image with that name, and its
/// parts (the windows' labels) are left out.
/// </summary>
internal class Illustration : WpfControls.Border
{
    protected override AutomationPeer OnCreateAutomationPeer() => new IllustrationAutomationPeer(this, AutomationControlType.Image);
}

/// <param name="controlType">Image for a picture; Custom for one the user can drag (Settings › Gestures › Try it).</param>
internal sealed class IllustrationAutomationPeer(Wpf.FrameworkElement owner, AutomationControlType controlType)
    : FrameworkElementAutomationPeer(owner)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => controlType;

    protected override string GetClassNameCore() => Owner.GetType().Name;

    protected override List<AutomationPeer>? GetChildrenCore() => null;
}

/// <summary>
/// Drawing that repeats what a neighbour already says (the keycaps next to a shortcut's spoken text, the status mark):
/// left out of the automation tree, so a screen reader doesn't read it twice.
/// </summary>
internal sealed class Decorative : WpfControls.Border
{
    protected override AutomationPeer OnCreateAutomationPeer() => new DecorativeAutomationPeer(this);

    private sealed class DecorativeAutomationPeer(Wpf.FrameworkElement owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override bool IsControlElementCore() => false;
        protected override bool IsContentElementCore() => false;
        protected override List<AutomationPeer>? GetChildrenCore() => null;
    }
}
