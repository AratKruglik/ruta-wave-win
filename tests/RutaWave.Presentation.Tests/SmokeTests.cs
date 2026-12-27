using System.Reflection;
using Xunit;

namespace RutaWave.Presentation.Tests;

public class SmokeTests
{
    [Fact]
    public void LibraryLoads() =>
        Assert.Equal("RutaWave.Presentation", Assembly.Load("RutaWave.Presentation").GetName().Name);
}
