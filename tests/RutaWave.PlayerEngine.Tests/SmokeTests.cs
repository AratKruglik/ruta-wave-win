using System.Reflection;
using Xunit;

namespace RutaWave.PlayerEngine.Tests;

public class SmokeTests
{
    [Fact]
    public void LibraryLoads() =>
        Assert.Equal("RutaWave.PlayerEngine", Assembly.Load("RutaWave.PlayerEngine").GetName().Name);
}
