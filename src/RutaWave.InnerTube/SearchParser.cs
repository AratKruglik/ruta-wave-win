using System.Text.Json.Nodes;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;

namespace RutaWave.InnerTube;

/// <summary>
/// Parses search results and filtered search continuations, dropping the Profiles filter chip.
/// </summary>
internal static class SearchParser
{
    // protobuf filter field 11 = profiles: user channels have no page here
    private static readonly string[] HiddenFilterPrefixes = ["EgWKAQJY"];

    internal static SearchResults Parse(JsonNode json)
    {
        if (json.Get("continuationContents").Get("musicShelfContinuation") is JsonNode paged)
        {
            return new SearchResults(
                Chips: default,
                TopResult: null,
                Items: new Page<MusicItem>(
                    Items: new EquatableList<MusicItem>(Blocks.ParseBlocks(paged.Get("contents").AsArrayOrNull(), ItemParser.Item)),
                    Continuation: paged.NextContinuation()),
                Correction: null);
        }

        JsonNode? list = json.Get("contents")
            .Get("tabbedSearchResultsRenderer")
            .Get("tabs").At(0)
            .Get("tabRenderer")
            .Get("content")
            .Get("sectionListRenderer");
        if (list is null)
        {
            throw InnerTubeException.UnexpectedResponse();
        }

        JsonArray? sections = list.Get("contents").AsArrayOrNull();
        List<JsonNode> blocks = [];
        MusicItem? topResult = null;
        string? continuation = null;
        bool hasCard = sections?.Any(static s => s.Get("musicCardShelfRenderer") is not null) ?? false;

        if (sections is not null)
        {
            for (int index = 0; index < sections.Count; index++)
            {
                JsonNode? section = sections[index];
                if (section is null)
                {
                    continue;
                }

                if (section.Get("musicCardShelfRenderer") is JsonNode card)
                {
                    topResult ??= ItemParser.Card(card);
                }
                else if (section.Get("itemSectionRenderer").Get("contents").AsArrayOrNull() is JsonArray inner)
                {
                    foreach (JsonNode? child in inner)
                    {
                        if (child is not null)
                        {
                            blocks.Add(child);
                        }
                    }
                }
                else if (section.Get("musicShelfRenderer") is JsonNode shelf)
                {
                    List<JsonNode> contents = shelf.Get("contents").AsArrayOrNull()
                        ?.Where(static n => n is not null)
                        .Select(static n => n!)
                        .ToList() ?? [];

                    // Without a card the best match comes alone in an untitled first shelf; filtered shelves have a title.
                    if (index == 0 && !hasCard && shelf.Get("title") is null && contents.Count > 0
                        && ItemParser.Item(contents[0]) is MusicItem firstItem)
                    {
                        topResult = firstItem;
                        contents.RemoveAt(0);
                    }

                    blocks.AddRange(contents);
                    continuation ??= shelf.NextContinuation();
                }
                else
                {
                    Blocks.Log($"Skipped block {Blocks.BlockKey(section)}");
                }
            }
        }

        SearchCorrection? firstCorrection = null;
        List<JsonNode> itemBlocks = [];
        foreach (JsonNode block in blocks)
        {
            SearchCorrection? correction = CorrectionOf(block);
            if (correction is not null)
            {
                firstCorrection ??= correction;
            }
            else
            {
                itemBlocks.Add(block);
            }
        }

        List<Chip> chips = ItemParser.Chips(list.Get("header").Get("chipCloudRenderer"))
            .Where(static chip => chip.SearchParams is string p && !HiddenFilterPrefixes.Any(prefix => p.StartsWith(prefix, StringComparison.Ordinal)))
            .ToList();

        return new SearchResults(
            Chips: new EquatableList<Chip>(chips),
            TopResult: topResult,
            Items: new Page<MusicItem>(
                Items: new EquatableList<MusicItem>(Blocks.ParseBlocks(itemBlocks, ItemParser.Item)),
                Continuation: continuation),
            Correction: firstCorrection);
    }

    private static SearchCorrection? CorrectionOf(JsonNode block)
    {
        JsonNode? renderer = block.Get("showingResultsForRenderer") ?? block.Get("didYouMeanRenderer");
        string? corrected = renderer.Get("correctedQueryEndpoint").Get("searchEndpoint").Get("query").AsString();
        JsonNode? original = renderer.Get("originalQueryEndpoint").Get("searchEndpoint");
        string? originalQuery = original.Get("query").AsString();
        if (renderer is null || corrected is null || original is null || originalQuery is null)
        {
            return null;
        }

        return new SearchCorrection(corrected, originalQuery, original.Get("params").AsString());
    }
}
