using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace RutaWave.App.Shell;

/// <summary>
/// The content under the player page, and the sidebar next to it. The content stays laid out, so that Ctrl+J can scroll it before
/// the page is gone, but neither can be reached by the keyboard or Narrator.
/// </summary>
internal sealed partial class CoveredGrid : Grid
{
    public CoveredGrid() => GettingFocus += OnGettingFocus;

    public bool IsCovered
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                if (FrameworkElementAutomationPeer.FromElement(this) is { } peer)
                {
                    peer.InvalidatePeer();
                    peer.RaiseAutomationEvent(AutomationEvents.StructureChanged);
                }
            }
        }
    }

    /// <summary>Where Tab goes instead: forward to the first control of the cover, backward to the last one before this grid.</summary>
    public Func<bool, DependencyObject?>? FocusInstead { get; set; }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private void OnGettingFocus(UIElement sender, GettingFocusEventArgs e)
    {
        if (!IsCovered)
        {
            return;
        }

        DependencyObject? other = e.Direction switch
        {
            FocusNavigationDirection.Next => FocusInstead?.Invoke(true),
            FocusNavigationDirection.Previous => FocusInstead?.Invoke(false),
            _ => null,
        };
        if (other is null || !e.TrySetNewFocusedElement(other))
        {
            _ = e.TryCancel();
        }

        e.Handled = true;
    }

    private sealed partial class Peer(CoveredGrid owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override IList<AutomationPeer> GetChildrenCore() =>
            owner.IsCovered ? new List<AutomationPeer>() : base.GetChildrenCore();

        protected override bool IsControlElementCore() => false;

        protected override bool IsContentElementCore() => false;
    }
}
