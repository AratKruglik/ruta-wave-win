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
            return JsonNode.Parse(payload) ?? throw InnerTubeException.UnexpectedResponse();
        }
        catch (JsonException ex)
        {
            throw InnerTubeException.UnexpectedResponse(ex);
        }
    }

    internal static string? Text(JsonNode? value)
    {
        if (value is null)
        {
            return null;
        }

        if (value["runs"] is JsonArray runs)
        {
            StringBuilder builder = new();
            foreach (JsonNode? run in runs)
            {
                if (run?["text"] is JsonValue textValue && textValue.TryGetValue(out string? part))
                {
                    builder.Append(part);
                }
            }

            if (builder.Length > 0)
            {
                return builder.ToString();
            }
        }

        if (value["simpleText"] is JsonValue simple && simple.TryGetValue(out string? simpleText) && simpleText.Length > 0)
        {
            return simpleText;
        }

        return null;
    }

    internal static Uri? LastThumbnailUri(JsonNode? photo)
    {
        if (photo?["thumbnails"] is not JsonArray thumbnails || thumbnails.Count == 0)
        {
            return null;
        }

        if (thumbnails[^1]?["url"] is not JsonValue urlValue || !urlValue.TryGetValue(out string? raw) || string.IsNullOrEmpty(raw))
        {
            return null;
        }

        if (raw.StartsWith("//", StringComparison.Ordinal))
        {
            raw = "https:" + raw;
        }

        if (!Uri.TryCreate(raw, UriKind.Absolute, out Uri? uri)
            || !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string host = uri.Host.ToLowerInvariant();
        if (!AllowedAvatarHosts.Any(allowed => host == allowed || host.EndsWith("." + allowed, StringComparison.Ordinal)))
        {
            return null;
        }

        return uri;
    }
}
