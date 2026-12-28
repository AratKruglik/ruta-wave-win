using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.Music.Tests.SharedKernel;

public class SessionCookieTests
{
    [Fact]
    public void ThePrintedFormHidesTheValue()
    {
        string printed = new SessionCookie("SAPISID", "top-secret", ".youtube.com", IsSecure: true).ToString();
        Assert.DoesNotContain("top-secret", printed);
        Assert.Contains("Name = SAPISID", printed);
        Assert.Contains("Domain = .youtube.com", printed);
        Assert.Contains("IsSecure = True", printed);
    }
}
