using System.Text.Json.Nodes;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;

namespace RutaWave.InnerTube;

/// <summary>
/// Parses Home, Explore, New releases, Moods &amp; genres, mood category, "More" and browse continuation responses.
/// </summary>
internal static class BrowseParser
{
    /// <summary>A first page or its continuation. <see langword="null"/> when the response holds neither.</summary>
    internal static JsonNode? SectionList(this JsonNode? json) =>
        json.Get("continuationContents").Get("sectionListContinuation")
        ?? json.Get("contents")
            .Get("singleColumnBrowseResultsRenderer")
            .Get("tabs").At(0)
            .Get("tabRenderer")
            .Get("content")
            .Get("sectionListRenderer")
        ?? json.Get("contents").Get("sectionListRenderer");

    internal static BrowsePage Parse(JsonNode json)
    {
        JsonNode? list = json.SectionList();
        if (list is null)
        {
            throw InnerTubeException.UnexpectedResponse();
        }

        JsonArray? contents = list.Get("contents").AsArrayOrNull();
        DescriptionShelf? about = null;
        if (contents is not null)
        {
            foreach (JsonNode? block in contents)
            {
                if (block.Get("musicDescriptionShelfRenderer") is JsonNode shelf)
                {
                    if (InnerTubeJson.Text(shelf.Get("description")) is string description)
                    {
                        about = new DescriptionShelf(InnerTubeJson.Text(shelf.Get("header")), description);
                    }

                    break;
                }
            }
        }

        return new BrowsePage(
            Title: InnerTubeJson.Text(json.Get("header").Get("musicHeaderRenderer").Get("title")),
            Chips: ItemParser.Chips(list.Get("header").Get("chipCloudRenderer")),
            Shelves: new Page<Shelf>(
                Items: new EquatableList<Shelf>(Blocks.ParseBlocks(contents, ItemParser.Section)),
                Continuation: list.NextContinuation()),
            About: about);
    }
}
