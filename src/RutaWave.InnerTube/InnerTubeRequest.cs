using System.Buffers;
using System.Collections;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using RutaWave.Auth;
using RutaWave.Music.SharedKernel;

namespace RutaWave.InnerTube;

/// <summary>
/// Builds authenticated, guest, mobile-guest and anonymous page requests for YouTube Music's InnerTube API.
/// </summary>
public static class InnerTubeRequest
{
    public const string Origin = "https://music.youtube.com";
    private const string MobileClientName = "ANDROID_MUSIC";
    // Constant that is never refreshed on macOS; kept fixed so timed-lyrics guest requests keep working.
    private const string MobileClientVersion = "7.27.52";
    private const string MobileUserAgent = $"com.google.android.apps.youtube.music/{MobileClientVersion} (Linux; U; Android 14) gzip";

    public static HttpRequestMessage Make(
        string endpoint,
        IReadOnlyDictionary<string, object?>? body,
        IReadOnlyList<SessionCookie> cookies,
        string? pageId,
        DateTimeOffset now,
        InnerTubeLocale locale,
        string? userAgent = null,
        string? clientVersion = null)
    {
        HttpRequestMessage request = CreateSigned(
            new Uri($"{Origin}/youtubei/v1/{endpoint}?prettyPrint=false"),
            cookies,
            pageId,
            now,
            userAgent ?? SignInRules.UserAgent);
        AttachPayload(request, body, locale, "WEB_REMIX", clientVersion ?? ClientVersion.Shared.Current);
        return request;
    }

    /// <summary>
    /// A signed GET to a site path outside <c>/youtubei/v1</c>, such as the account switcher.
    /// </summary>
    public static HttpRequestMessage MakeGet(
        string path,
        IReadOnlyList<SessionCookie> cookies,
        DateTimeOffset now,
        string? userAgent = null)
    {
        HttpRequestMessage request = CreateSigned(
            new Uri(Origin + path),
            cookies,
            pageId: null,
            now,
            userAgent ?? SignInRules.UserAgent);
        request.Method = HttpMethod.Get;
        return request;
    }

    public static HttpRequestMessage MakeGuest(
        string endpoint,
        IReadOnlyDictionary<string, object?>? body,
        string? visitorData,
        InnerTubeLocale locale,
        string? userAgent = null,
        string? clientVersion = null)
    {
        HttpRequestMessage request = CreateUnauthenticated(
            new Uri($"{Origin}/youtubei/v1/{endpoint}?prettyPrint=false"),
            userAgent ?? SignInRules.UserAgent);

        if (GuestVisitor.Validated(visitorData) is { } validVisitor)
        {
            request.Headers.TryAddWithoutValidation("X-Goog-Visitor-Id", validVisitor);
        }

        AttachPayload(request, body, locale, "WEB_REMIX", clientVersion ?? ClientVersion.Shared.Current);
        return request;
    }

    /// <summary>
    /// No desktop UA, <c>Origin</c> or visitor id: the mobile client answers a guest with the timed lyrics only when it looks like the app.
    /// </summary>
    public static HttpRequestMessage MakeMobileGuest(
        string endpoint,
        IReadOnlyDictionary<string, object?>? body,
        InnerTubeLocale locale)
    {
        HttpRequestMessage request = new(
            HttpMethod.Post,
            new Uri($"{Origin}/youtubei/v1/{endpoint}?prettyPrint=false"));
        request.Headers.TryAddWithoutValidation("User-Agent", MobileUserAgent);
        AttachPayload(request, body, locale, MobileClientName, MobileClientVersion);
        return request;
    }

    public static HttpRequestMessage MakePage(string? userAgent = null)
    {
        HttpRequestMessage request = CreateUnauthenticated(
            new Uri(Origin + "/"),
            userAgent ?? SignInRules.UserAgent);
        request.Method = HttpMethod.Get;
        return request;
    }

    internal static HttpRequestMessage Clone(HttpRequestMessage source, byte[]? bodyBytes)
    {
        HttpRequestMessage clone = new(source.Method, source.RequestUri);
        foreach (KeyValuePair<string, IEnumerable<string>> header in source.Headers)
        {
            clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        if (bodyBytes is not null)
        {
            ByteArrayContent content = new(bodyBytes);
            if (source.Content?.Headers.ContentType is { } contentType)
            {
                content.Headers.ContentType = contentType;
            }

            clone.Content = content;
        }

        return clone;
    }

    private static HttpRequestMessage CreateSigned(
        Uri uri,
        IReadOnlyList<SessionCookie> cookies,
        string? pageId,
        DateTimeOffset now,
        string userAgent)
    {
        SessionCookie? sapisidCookie = cookies.FirstOrDefault(c => c.Name == "SAPISID" && IsYouTubeRoot(c.Domain));
        if (sapisidCookie is null)
        {
            throw InnerTubeException.MissingSapisid();
        }

        List<SessionCookie> live = SignInRules.MusicCookies(cookies)
            .Where(c => (c.Expires ?? DateTimeOffset.MaxValue) > now)
            .ToList();

        HttpRequestMessage request = CreateUnauthenticated(uri, userAgent);
        if (live.Count > 0)
        {
            string cookieHeader = string.Join("; ", live.Select(c => $"{c.Name}={c.Value}"));
            request.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
        }

        string hash = SapisidHash.Make(sapisidCookie.Value, now.ToUnixTimeSeconds(), Origin);
        request.Headers.TryAddWithoutValidation("Authorization", $"SAPISIDHASH {hash}");
        request.Headers.TryAddWithoutValidation("X-Goog-AuthUser", "0");

        if (pageId is not null && SelectedChannel.IsValid(pageId))
        {
            request.Headers.TryAddWithoutValidation("X-Goog-PageId", pageId);
        }

        return request;
    }

    private static HttpRequestMessage CreateUnauthenticated(Uri uri, string userAgent)
    {
        HttpRequestMessage request = new(HttpMethod.Post, uri);
        request.Headers.TryAddWithoutValidation("Origin", Origin);
        request.Headers.TryAddWithoutValidation("X-Origin", Origin);
        request.Headers.TryAddWithoutValidation("User-Agent", userAgent);
        return request;
    }

    private static void AttachPayload(
        HttpRequestMessage request,
        IReadOnlyDictionary<string, object?>? body,
        InnerTubeLocale locale,
        string clientName,
        string clientVersion)
    {
        Dictionary<string, object?> payload = [];
        if (body is not null)
        {
            foreach (KeyValuePair<string, object?> kvp in body)
            {
                if (kvp.Value is not null)
                {
                    payload[kvp.Key] = kvp.Value;
                }
            }
        }

        payload["context"] = new Dictionary<string, object>
        {
            ["client"] = new Dictionary<string, string>
            {
                ["clientName"] = clientName,
                ["clientVersion"] = clientVersion,
                ["hl"] = locale.NormalizedLanguage,
                ["gl"] = locale.NormalizedRegion,
            },
        };

        byte[] bytes;
        try
        {
            bytes = SerializePayloadToUtf8Bytes(payload);
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or NotSupportedException)
        {
            throw InnerTubeException.UnexpectedResponse(ex);
        }

        request.Method = HttpMethod.Post;
        ByteArrayContent content = new(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Content = content;
    }

    private static byte[] SerializePayloadToUtf8Bytes(IReadOnlyDictionary<string, object?> payload)
    {
        ArrayBufferWriter<byte> buffer = new();
        using (Utf8JsonWriter writer = new(buffer))
        {
            WriteJsonObject(writer, payload);
        }

        return buffer.WrittenSpan.ToArray();
    }

    private static void WriteJsonObject(Utf8JsonWriter writer, IReadOnlyDictionary<string, object?> obj)
    {
        writer.WriteStartObject();
        foreach (KeyValuePair<string, object?> kvp in obj)
        {
            writer.WritePropertyName(kvp.Key);
            WriteJsonValue(writer, kvp.Value);
        }

        writer.WriteEndObject();
    }

    private static void WriteJsonValue(Utf8JsonWriter writer, object? value)
    {
        switch (value)
        {
            case null:
                writer.WriteNullValue();
                break;
            case string s:
                writer.WriteStringValue(s);
                break;
            case bool b:
                writer.WriteBooleanValue(b);
                break;
            case int i:
                writer.WriteNumberValue(i);
                break;
            case long l:
                writer.WriteNumberValue(l);
                break;
            case float f:
                if (!float.IsFinite(f))
                {
                    throw new ArgumentException("Non-finite floating-point value is not valid JSON.");
                }

                writer.WriteNumberValue(f);
                break;
            case double d:
                if (!double.IsFinite(d))
                {
                    throw new ArgumentException("Non-finite floating-point value is not valid JSON.");
                }

                writer.WriteNumberValue(d);
                break;
            case JsonNode node:
                node.WriteTo(writer);
                break;
            case IReadOnlyDictionary<string, string> stringDict:
                writer.WriteStartObject();
                foreach (KeyValuePair<string, string> kvp in stringDict)
                {
                    writer.WritePropertyName(kvp.Key);
                    writer.WriteStringValue(kvp.Value);
                }

                writer.WriteEndObject();
                break;
            case IReadOnlyDictionary<string, object?> objDict:
                WriteJsonObject(writer, objDict);
                break;
            case IDictionary<string, object> genericDict:
                writer.WriteStartObject();
                foreach (KeyValuePair<string, object> kvp in genericDict)
                {
                    writer.WritePropertyName(kvp.Key);
                    WriteJsonValue(writer, kvp.Value);
                }

                writer.WriteEndObject();
                break;
            case IEnumerable<string> strings:
                writer.WriteStartArray();
                foreach (string item in strings)
                {
                    writer.WriteStringValue(item);
                }

                writer.WriteEndArray();
                break;
            case IEnumerable<IReadOnlyDictionary<string, object?>> dicts:
                writer.WriteStartArray();
                foreach (IReadOnlyDictionary<string, object?>? dict in dicts)
                {
                    if (dict is null)
                    {
                        writer.WriteNullValue();
                    }
                    else
                    {
                        WriteJsonObject(writer, dict);
                    }
                }

                writer.WriteEndArray();
                break;
            case IEnumerable enumerable:
                writer.WriteStartArray();
                foreach (object? item in enumerable)
                {
                    WriteJsonValue(writer, item);
                }

                writer.WriteEndArray();
                break;
            default:
                throw new NotSupportedException($"Unsupported JSON payload value type: {value.GetType().FullName}");
        }
    }

    private static bool IsYouTubeRoot(string domain)
    {
        string lower = domain.ToLowerInvariant();
        return lower is "youtube.com" or ".youtube.com";
    }
}
