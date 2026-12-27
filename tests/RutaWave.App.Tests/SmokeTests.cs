using System.Reflection;
using Xunit;

namespace RutaWave.App.Tests;

public class SmokeTests
{
    [Fact]
    public void AppLoads() =>
        Assert.Equal("RutaWave", typeof(App).Assembly.GetName().Name);

    [Fact]
    public void AppUserModelIdIsExpected() =>
        Assert.Equal("dev.kruhlyk.rutawave", App.AppUserModelId);

    [Fact]
    public void AssemblyMetadataMatchesProductSpec()
    {
        Assembly assembly = typeof(App).Assembly;

        Assert.Equal("RutaWave", assembly.GetCustomAttribute<AssemblyProductAttribute>()?.Product);
        Assert.Equal("Oleksii Kruhlyk", assembly.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company);
        Assert.Equal("© 2026 Oleksii Kruhlyk. MIT License.", assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright);
        Assert.Equal("A native YouTube Music client for Windows", assembly.GetCustomAttribute<AssemblyTitleAttribute>()?.Title);
        Assert.Equal("A native YouTube Music client for Windows", assembly.GetCustomAttribute<AssemblyDescriptionAttribute>()?.Description);

        string? informationalVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        Assert.False(string.IsNullOrWhiteSpace(informationalVersion));
    }
}
