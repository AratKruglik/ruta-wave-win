using System.Reflection;
using Xunit;

namespace RutaWave.Music.Tests;

public class SmokeTests
{
    [Fact]
    public void LibraryLoads() =>
        Assert.Equal("RutaWave.Music", Assembly.Load("RutaWave.Music").GetName().Name);
}
