using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RutaWave.InnerTube;

/// <summary>
/// Helpers over <see cref="JsonNode"/> for InnerTube responses (strips the <c>)]}'</c> XSSI guard).
/// </summary>
public static class InnerTubeJson
{
    private static ReadOnlySpan<byte> XssiPrefix => ")]}'"u8;

    private static readonly string[] AllowedAvatarHosts =
        ["ggpht.com", "googleusercontent.com", "ytimg.com", "gstatic.com"];

    public static JsonNode ParseResponse(ReadOnlySpan<byte> data)
    {
        ReadOnlySpan<byte> payload = data.StartsWith(XssiPrefix)
            ? data[XssiPrefix.Length..]
            : data;

        if (payload.IsEmpty)
        {
            throw InnerTubeException.UnexpectedResponse();
        }

        try
        {
            return JsonNode.Parse(payload, documentOptions: new JsonDocumentOptions { MaxDepth = 512 }) ?? throw InnerTubeException.UnexpectedResponse();
        }
        catch (JsonException ex)
        {
            throw InnerTubeException.UnexpectedResponse(ex);
        }
    }

    /// <summary>Safe object member lookup; returns <see langword="null"/> if <paramref name="node"/> is not an object or the key is absent.</summary>
    internal static JsonNode? Get(this JsonNode? node, string key) =>
        node is JsonObject obj && obj.TryGetPropertyValue(key, out JsonNode? value) ? value : null;

    /// <summary>Safe array element lookup; returns <see langword="null"/> if <paramref name="node"/> is not an array or <paramref name="index"/> is out of range.</summary>
    internal static JsonNode? At(this JsonNode? node, int index) =>
        node is JsonArray array && index >= 0 && index < array.Count ? array[index] : null;

    internal static JsonArray? AsArrayOrNull(this JsonNode? node) => node as JsonArray;

    internal static string? AsString(this JsonNode? node) =>
        node is JsonValue value && value.TryGetValue(out string? str) ? str : null;

    internal static double? AsDouble(this JsonNode? node)
    {
        if (node is not JsonValue value)
        {
            return null;
        }

        if (value.TryGetValue(out double d))
        {
            return d;
        }

        return value.GetValueKind() == JsonValueKind.Number && value.TryGetValue(out long l)
            ? l
            : null;
    }

    internal static bool? AsBool(this JsonNode? node) =>
        node is JsonValue value && value.TryGetValue(out bool b) ? b : null;

    internal static string? Text(JsonNode? value)
    {
        if (value is null)
        {
            return null;
        }

        if (value.Get("runs") is JsonArray runs)
        {
            StringBuilder builder = new();
            foreach (JsonNode? run in runs)
            {
                if (run.Get("text").AsString() is string part)
                {
                    builder.Append(part);
                }
            }

            if (builder.Length > 0)
            {
                return builder.ToString();
            }
        }

        string? simpleText = value.Get("simpleText").AsString();
        return !string.IsNullOrEmpty(simpleText) ? simpleText : null;
    }

    internal static Uri? LastThumbnailUri(JsonNode? photo)
    {
        JsonArray? thumbnails = photo.Get("thumbnails").AsArrayOrNull();
        if (thumbnails is null || thumbnails.Count == 0)
        {
            return null;
        }

        string? raw = thumbnails[^1].Get("url").AsString();
        if (string.IsNullOrEmpty(raw))
        {
            return null;
        }

        if (raw.StartsWith("//", StringComparison.Ordinal))
        {
            raw = "https:" + raw;
        }

        if (!Uri.TryCreate(raw, UriKind.Absolute, out Uri? uri)
            || !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrEmpty(uri.Host))
        {
            string hostLabel = Uri.TryCreate(raw, UriKind.Absolute, out Uri? parsed) && !string.IsNullOrEmpty(parsed.Host)
                ? parsed.Host
                : "none";
            Blocks.Log($"Rejected thumbnail host {hostLabel}");
            return null;
        }

        string host = uri.Host.ToLowerInvariant();
        if (!AllowedAvatarHosts.Any(allowed => host == allowed || host.EndsWith("." + allowed, StringComparison.Ordinal)))
        {
            Blocks.Log($"Rejected thumbnail host {uri.Host}");
            return null;
        }

        return uri;
    }
}
