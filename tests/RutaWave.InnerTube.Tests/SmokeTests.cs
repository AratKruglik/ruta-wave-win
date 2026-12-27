using System.Reflection;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public class SmokeTests
{
    [Fact]
    public void LibraryLoads() =>
        Assert.Equal("RutaWave.InnerTube", Assembly.Load("RutaWave.InnerTube").GetName().Name);
}
