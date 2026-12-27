using Xunit;

namespace RutaWave.PlayerEngine.Tests;

public class PlayerEngineModuleTests
{
    [Fact]
    public void ModuleName()
    {
        Assert.Equal("PlayerEngine", PlayerEngineModule.Name);
    }

    [Fact]
    public void EmbeddedScriptsLoadWithWebView2PostCall()
    {
        string bridge = PlayerScripts.Bridge;
        string neutraliser = PlayerScripts.IdleNeutraliser;

        Assert.Contains("window.chrome.webview.postMessage(JSON.stringify(message))", bridge, StringComparison.Ordinal);
        Assert.DoesNotContain("window.webkit.messageHandlers", bridge, StringComparison.Ordinal);
        Assert.Contains("d267d5cfb6a0cdecd87904efbd2851ae6d127832", bridge, StringComparison.Ordinal);

        Assert.Contains("_lact", neutraliser, StringComparison.Ordinal);
        Assert.Contains("d267d5cfb6a0cdecd87904efbd2851ae6d127832", neutraliser, StringComparison.Ordinal);
    }
}
