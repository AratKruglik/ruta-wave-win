using System.Reflection;
using Xunit;

namespace RutaWave.Plugins.Tests;

public class SmokeTests
{
    [Fact]
    public void LibraryLoads() =>
        Assert.Equal("RutaWave.Plugins", Assembly.Load("RutaWave.Plugins").GetName().Name);
}
