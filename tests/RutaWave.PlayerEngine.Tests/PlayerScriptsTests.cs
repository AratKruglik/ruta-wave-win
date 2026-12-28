using Xunit;

namespace RutaWave.PlayerEngine.Tests;

public class PlayerScriptsTests
{
    [Fact]
    public void DocumentCreatedGuardsTheMainFrameAndDefersTheBridge()
    {
        string script = PlayerScripts.DocumentCreated;

        Assert.StartsWith("if (window === window.top) {", script, StringComparison.Ordinal);
        int neutraliser = script.IndexOf(PlayerScripts.IdleNeutraliser, StringComparison.Ordinal);
        int contentLoaded = script.IndexOf("document.addEventListener('DOMContentLoaded'", StringComparison.Ordinal);
        int bridge = script.IndexOf(PlayerScripts.Bridge, StringComparison.Ordinal);
        Assert.True(neutraliser > 0, "idle neutraliser is missing");
        Assert.True(contentLoaded > neutraliser, "DOMContentLoaded wrapper must follow the neutraliser");
        Assert.True(bridge > contentLoaded, "bridge must be inside the DOMContentLoaded wrapper");
    }
}
