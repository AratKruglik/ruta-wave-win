using System.Text.Json.Nodes;
using RutaWave.Music.Lyrics;

namespace RutaWave.InnerTube;

/// <summary>
/// Parses plain lyrics <c>browse</c> responses (<c>MPLY…</c>).
/// </summary>
internal static class LyricsParser
{
    /// <summary><see langword="null"/> is "Lyrics not available".</summary>
    internal static Lyrics? Parse(JsonNode json)
    {
        JsonNode? shelf = json.Get("contents")
            .Get("sectionListRenderer")
            .Get("contents")
            .At(0)
            .Get("musicDescriptionShelfRenderer");

        if (InnerTubeJson.Text(shelf.Get("description")) is string body)
        {
            return new Lyrics(
                Text: body.Replace("\r\n", "\n", StringComparison.Ordinal),
                Source: InnerTubeJson.Text(shelf.Get("footer")));
        }

        if (json.Get("contents").Get("messageRenderer") is not null)
        {
            return null;
        }

        throw InnerTubeException.UnexpectedResponse();
    }
}
