using System.Text.Json.Nodes;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;

namespace RutaWave.InnerTube;

/// <summary>
/// Parses sidebar playlists from a <c>guide</c> response.
/// </summary>
internal static class GuideParser
{
    /// <summary>The sidebar playlists of <c>guide</c>, in server order. Empty for a guest.</summary>
    internal static EquatableList<Playlist> Parse(JsonNode json)
    {
        List<JsonNode> entries = [];
        CollectEntries(json, entries);

        List<Playlist> playlists = [];
        foreach (JsonNode entry in entries)
        {
            string? browseId = entry.Get("navigationEndpoint").Get("browseEndpoint").Get("browseId").AsString();
            string? title = InnerTubeJson.Text(entry.Get("formattedTitle"));
            if (browseId is null || !browseId.StartsWith("VL", StringComparison.Ordinal) || title is null)
            {
                continue;
            }

            playlists.Add(new Playlist(
                BrowseId: browseId,
                Title: title,
                ThumbnailUrl: InnerTubeJson.LastThumbnailUri(entry.Get("thumbnail"))));
        }

        return new EquatableList<Playlist>(playlists);
    }

    // Playlist entries may sit in nested or collapsible sections (`headerEntry`, `sectionItems`). Sorted keys keep the order stable.
    private static void CollectEntries(JsonNode? node, List<JsonNode> output)
    {
        if (node is JsonObject obj)
        {
            foreach (KeyValuePair<string, JsonNode?> pair in obj.OrderBy(static kvp => kvp.Key, StringComparer.Ordinal))
            {
                if (pair.Value is null)
                {
                    continue;
                }

                if (pair.Key == "guideEntryRenderer")
                {
                    output.Add(pair.Value);
                }
                else
                {
                    CollectEntries(pair.Value, output);
                }
            }
        }
        else if (node is JsonArray array)
        {
            foreach (JsonNode? item in array)
            {
                CollectEntries(item, output);
            }
        }
    }
}
