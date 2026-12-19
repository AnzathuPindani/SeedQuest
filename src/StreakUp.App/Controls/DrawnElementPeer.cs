using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;

namespace StreakUp.App.Controls;

/// <summary>
/// Makes a drawn control (a panel of shapes) visible to screen readers as a single image or text element,
/// read out by its AutomationProperties.Name.
/// </summary>
internal sealed partial class DrawnElementPeer(FrameworkElement owner, AutomationControlType type) : FrameworkElementAutomationPeer(owner)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => type;

    protected override string GetClassNameCore() => Owner.GetType().Name;

    protected override bool IsControlElementCore() => true;

    protected override bool IsContentElementCore() => true;

    // Child shapes are decoration; the name says it all.
    protected override IList<AutomationPeer>? GetChildrenCore() => null;
}
