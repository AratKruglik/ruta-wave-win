using System.Text.Json;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Auth;

/// <summary>
/// JSON serialization and restore rules for persisted session cookies.
/// </summary>
public static class SessionCookies
{
    public abstract record RestoreOutcome
    {
        private RestoreOutcome()
        {
        }

        public sealed record SignedIn(EquatableList<SessionCookie> Cookies) : RestoreOutcome;

        public sealed record SignedOut : RestoreOutcome;

        public sealed record Corrupt : RestoreOutcome;
    }

    public static readonly IReadOnlyList<string> RequiredNames =
        ["SAPISID", "__Secure-3PAPISID", "SID", "HSID", "SSID"];

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static byte[] Encode(IReadOnlyList<SessionCookie> cookies) =>
        JsonSerializer.SerializeToUtf8Bytes(cookies, SerializerOptions);

    public static RestoreOutcome Restore(byte[]? data, DateTimeOffset now)
    {
        if (data is null)
        {
            return new RestoreOutcome.SignedOut();
        }

        List<SessionCookie>? cookies;
        try
        {
            cookies = JsonSerializer.Deserialize<List<SessionCookie>>(data, SerializerOptions);
        }
        catch (JsonException)
        {
            return new RestoreOutcome.Corrupt();
        }

        if (cookies is null)
        {
            return new RestoreOutcome.Corrupt();
        }

        HashSet<string> validNames = cookies
            .Where(c => (c.Expires ?? DateTimeOffset.MaxValue) > now)
            .Select(c => c.Name)
            .ToHashSet(StringComparer.Ordinal);

        return RequiredNames.All(validNames.Contains)
            ? new RestoreOutcome.SignedIn(new EquatableList<SessionCookie>(cookies))
            : new RestoreOutcome.SignedOut();
    }
}
