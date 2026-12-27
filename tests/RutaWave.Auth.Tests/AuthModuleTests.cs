using Xunit;

namespace RutaWave.Auth.Tests;

public class AuthModuleTests
{
    [Fact]
    public void ModuleName() => Assert.Equal("Auth", AuthModule.Name);
}
