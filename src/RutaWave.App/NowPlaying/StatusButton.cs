using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace RutaWave.App.NowPlaying;

/// <summary>A button with a value of its own for Narrator, such as the time or the volume. Read on demand, so a running clock announces nothing.</summary>
public sealed partial class StatusButton : Button
{
    public Func<string>? Status { get; set; }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed partial class Peer(StatusButton owner) : ButtonAutomationPeer(owner)
    {
        protected override string GetItemStatusCore() => owner.Status?.Invoke() ?? "";
    }
}
