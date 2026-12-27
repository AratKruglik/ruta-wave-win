using Xunit;

namespace RutaWave.App.Tests;

public class SmokeTests
{
    [Fact]
    public void AppLoads() =>
        Assert.Equal("RutaWave.App", typeof(App).Assembly.GetName().Name);
}
