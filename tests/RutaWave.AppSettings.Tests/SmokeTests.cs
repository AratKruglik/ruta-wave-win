using System.Reflection;
using Xunit;

namespace RutaWave.AppSettings.Tests;

public class SmokeTests
{
    [Fact]
    public void LibraryLoads() =>
        Assert.Equal("RutaWave.AppSettings", Assembly.Load("RutaWave.AppSettings").GetName().Name);
}
