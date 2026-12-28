using System.Text.Json.Nodes;
using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;

namespace RutaWave.InnerTube;

/// <summary>
/// Parses listening history days and their removal feedback tokens.
/// </summary>
internal static class HistoryParser
{
    /// <summary>One day per shelf, in server order. A guest gets a sign-in message and so no days.</summary>
    internal static EquatableList<HistoryDay> Parse(JsonNode json)
    {
        JsonNode? list = json.SectionList();
        if (list is null)
        {
            throw InnerTubeException.UnexpectedResponse();
        }

        List<HistoryDay> days = [];
        if (list.Get("contents").AsArrayOrNull() is JsonArray contents)
        {
            foreach (JsonNode? block in contents)
            {
                if (block is null)
                {
                    continue;
                }

                JsonNode? shelf = block.Get("musicShelfRenderer");
                if (shelf is null)
                {
                    if (block.Get("itemSectionRenderer") is null)
                    {
                        Blocks.Log($"Skipped block {Blocks.BlockKey(block)}");
                    }

                    continue;
                }

                List<HistoryEntry> entries = Blocks.ParseBlocks(shelf.Get("contents").AsArrayOrNull(), static row =>
                {
                    Track? song = ItemParser.Song(row);
                    return song is not null ? new HistoryEntry(song, RemovalToken(row)) : null;
                });

                if (entries.Count > 0)
                {
                    days.Add(new HistoryDay(InnerTubeJson.Text(shelf.Get("title")) ?? string.Empty, new EquatableList<HistoryEntry>(entries)));
                }
            }
        }

        return new EquatableList<HistoryDay>(days);
    }

    // Found by icon, never by the localized label.
    private static string? RemovalToken(JsonNode row)
    {
        if (row.Get("musicResponsiveListItemRenderer").Get("menu").Get("menuRenderer").Get("items").AsArrayOrNull() is JsonArray items)
        {
            foreach (JsonNode? item in items)
            {
                JsonNode? service = item.Get("menuServiceItemRenderer");
                if (service.Get("icon").Get("iconType").AsString() == "REMOVE_FROM_HISTORY"
                    && service.Get("serviceEndpoint").Get("feedbackEndpoint").Get("feedbackToken").AsString() is string token)
                {
                    return token;
                }
            }
        }

        return null;
    }
}
