using System.Reflection;
using Xunit;

namespace RutaWave.SystemKit.Tests;

public class SmokeTests
{
    [Fact]
    public void LibraryLoads() =>
        Assert.Equal("RutaWave.SystemKit", Assembly.Load("RutaWave.SystemKit").GetName().Name);
}
