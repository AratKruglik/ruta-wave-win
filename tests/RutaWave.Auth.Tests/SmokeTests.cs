using System.Reflection;
using Xunit;

namespace RutaWave.Auth.Tests;

public class SmokeTests
{
    [Fact]
    public void LibraryLoads() =>
        Assert.Equal("RutaWave.Auth", Assembly.Load("RutaWave.Auth").GetName().Name);
}
