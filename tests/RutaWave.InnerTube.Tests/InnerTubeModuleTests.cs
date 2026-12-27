using Xunit;

namespace RutaWave.InnerTube.Tests;

public class InnerTubeModuleTests
{
    [Fact]
    public void ModuleName() => Assert.Equal("InnerTube", InnerTubeModule.Name);
}
