using RutaWave.Auth;
using RutaWave.Music.Playback;
using Xunit;

namespace RutaWave.PlayerEngine.Tests;

public class PageRefusalLogTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void OnlyARefusedCommandIsLogged(bool accepted, bool isLogged)
    {
        List<string> log = [];
        FakePlayerWebViewFactory factory = new();
        using PlayerEngine engine = new(factory, _ => Task.FromResult(true), log: log.Add);
        engine.Start(new SessionIdentity.Guest());
        factory.Last.NextRunResult = accepted;
        factory.Last.Url = new Uri("https://music.youtube.com/");
        factory.Last.RaiseMessage("""{"type":"ready"}""");

        engine.Send(new PlayerCommand.Next());

        Assert.Single(factory.Last.Calls);
        Assert.Equal(isLogged, log.Any(line => line.StartsWith("page refused", StringComparison.Ordinal)));
    }
}
