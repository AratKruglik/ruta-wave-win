using System.Text.Json.Nodes;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;

namespace RutaWave.InnerTube;

/// <summary>
/// Parses <c>music/get_search_suggestions</c> responses into queries, music items and history entries.
/// </summary>
internal static class SuggestionsParser
{
    internal static SearchSuggestions Parse(JsonNode json)
    {
        List<string> queries = [];
        List<MusicItem> items = [];
        List<SearchHistoryEntry> history = [];

        if (json.Get("contents").AsArrayOrNull() is JsonArray sections)
        {
            foreach (JsonNode? section in sections)
            {
                JsonArray? blocks = section.Get("searchSuggestionsSectionRenderer").Get("contents").AsArrayOrNull();
                Blocks.VisitBlocks(blocks, block =>
                {
                    if (block.Get("searchSuggestionRenderer") is JsonNode suggestion)
                    {
                        string? query = QueryOf(suggestion);
                        if (query is null)
                        {
                            return false;
                        }

                        queries.Add(query);
                        return true;
                    }

                    if (block.Get("historySuggestionRenderer") is JsonNode historyRenderer)
                    {
                        string? query = QueryOf(historyRenderer);
                        string? token = historyRenderer.Get("serviceEndpoint").Get("feedbackEndpoint").Get("feedbackToken").AsString();
                        if (query is null || string.IsNullOrEmpty(token))
                        {
                            return false;
                        }

                        history.Add(new SearchHistoryEntry(query, token));
                        return true;
                    }

                    if (ItemParser.Item(block) is MusicItem item)
                    {
                        items.Add(item);
                        return true;
                    }

                    return false;
                });
            }
        }

        return new SearchSuggestions(
            Queries: new EquatableList<string>(queries),
            Items: new EquatableList<MusicItem>(items),
            History: new EquatableList<SearchHistoryEntry>(history));
    }

    private static string? QueryOf(JsonNode renderer)
    {
        string? query = renderer.Get("navigationEndpoint").Get("searchEndpoint").Get("query").AsString()
            ?? InnerTubeJson.Text(renderer.Get("suggestion"));
        return !string.IsNullOrEmpty(query) ? query : null;
    }
}
