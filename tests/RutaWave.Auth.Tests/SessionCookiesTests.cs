using System.Text;
using System.Text.Json;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.Auth.Tests;

public class SessionCookiesTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_000_000);
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private static List<SessionCookie> FullSet(DateTimeOffset? expires = null) =>
        SessionCookies.RequiredNames.Select(name => AuthTestHelpers.MakeCookie(name, expires: expires)).ToList();

    [Fact]
    public void RoundTripKeepsAttributes()
    {
        SessionCookie original = AuthTestHelpers.MakeCookie("SAPISID", httpOnly: true);
        byte[] data = SessionCookies.Encode([original]);
        List<SessionCookie>? list = JsonSerializer.Deserialize<List<SessionCookie>>(data, JsonOptions);

        Assert.NotNull(list);
        SessionCookie restored = Assert.Single(list);
        Assert.Equal(original.Name, restored.Name);
        Assert.Equal(original.Value, restored.Value);
        Assert.Equal(original.Domain, restored.Domain);
        Assert.Equal(original.Path, restored.Path);
        Assert.Null(restored.Expires);
        Assert.True(restored.IsSecure);
        Assert.True(restored.IsHttpOnly);
    }

    [Fact]
    public void RestoreOutcomes()
    {
        DateTimeOffset future = Now.AddSeconds(1000);
        Assert.IsType<SessionCookies.RestoreOutcome.SignedIn>(SessionCookies.Restore(SessionCookies.Encode(FullSet(future)), Now));
        Assert.IsType<SessionCookies.RestoreOutcome.SignedIn>(SessionCookies.Restore(SessionCookies.Encode(FullSet()), Now));

        List<SessionCookie> missing = FullSet().Where(c => c.Name != "SSID").ToList();
        Assert.IsType<SessionCookies.RestoreOutcome.SignedOut>(SessionCookies.Restore(SessionCookies.Encode(missing), Now));

        List<SessionCookie> expired = FullSet(future).Where(c => c.Name != "SID").ToList();
        expired.Add(AuthTestHelpers.MakeCookie("SID", expires: Now.AddSeconds(-1)));
        Assert.IsType<SessionCookies.RestoreOutcome.SignedOut>(SessionCookies.Restore(SessionCookies.Encode(expired), Now));

        Assert.IsType<SessionCookies.RestoreOutcome.Corrupt>(SessionCookies.Restore(Encoding.UTF8.GetBytes("garbage"), Now));
        Assert.IsType<SessionCookies.RestoreOutcome.Corrupt>(SessionCookies.Restore(Encoding.UTF8.GetBytes("[null]"), Now));
        Assert.IsType<SessionCookies.RestoreOutcome.SignedOut>(SessionCookies.Restore(null, Now));
    }

    [Fact]
    public void RestoredCookiesKeepAttributes()
    {
        List<SessionCookie> cookies = SessionCookies.RequiredNames
            .Select(name => AuthTestHelpers.MakeCookie(name, httpOnly: true))
            .ToList();

        SessionCookies.RestoreOutcome.SignedIn restored = Assert.IsType<SessionCookies.RestoreOutcome.SignedIn>(
            SessionCookies.Restore(SessionCookies.Encode(cookies), Now));

        Assert.Equal(SessionCookies.RequiredNames.ToHashSet(), restored.Cookies.Select(c => c.Name).ToHashSet());
        Assert.All(restored.Cookies, c =>
        {
            Assert.True(c.IsHttpOnly);
            Assert.True(c.IsSecure);
            Assert.Equal(".youtube.com", c.Domain);
        });
    }

    [Fact]
    public void ExpiredOptionalCookieDoesNotSignOut()
    {
        SessionCookie extra = AuthTestHelpers.MakeCookie("LOGIN_INFO", expires: Now.AddSeconds(-1));
        List<SessionCookie> cookies = [.. FullSet(), extra];
        Assert.IsType<SessionCookies.RestoreOutcome.SignedIn>(SessionCookies.Restore(SessionCookies.Encode(cookies), Now));
    }
}
