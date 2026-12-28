using System.Text.Json.Nodes;
using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;

namespace RutaWave.InnerTube;

/// <summary>
/// Parses library sections, sort options, grid/shelf continuations, and subscribed podcast channels.
/// </summary>
internal static class LibraryParser
{
    // Uploads are out of scope (#7); profiles are user channels, which have no page here.
    private static bool IsHiddenSection(string browseId) =>
        browseId == "FEmusic_library_user_profile_channels_list"
        || browseId.StartsWith("FEmusic_library_privately_owned_", StringComparison.Ordinal);

    internal static LibraryPage Parse(JsonNode json)
    {
        JsonNode? list = json.SectionList();
        if (list is null)
        {
            throw InnerTubeException.UnexpectedResponse();
        }

        (JsonNode Node, JsonArray? Rows)? container = FindContainer(list.Get("contents").AsArrayOrNull());
        JsonNode? header = list.Get("header").Get("musicSideAlignedItemRenderer");

        List<Chip> sections = [];
        if (header.Get("startItems").AsArrayOrNull() is JsonArray startItems)
        {
            foreach (JsonNode? item in startItems)
            {
                sections.AddRange(ParseChips(item.Get("chipCloudRenderer")));
            }
        }

        List<LibrarySort> sortOptions = [];
        if (header.Get("endItems").AsArrayOrNull() is JsonArray endItems)
        {
            foreach (JsonNode? item in endItems)
            {
                sortOptions.AddRange(ParseSorts(item.Get("musicSortFilterButtonRenderer")));
            }
        }

        return new LibraryPage(
            Sections: new EquatableList<Chip>(sections),
            SortOptions: new EquatableList<LibrarySort>(sortOptions),
            Items: new Page<MusicItem>(
                Items: new EquatableList<MusicItem>(Blocks.ParseBlocks(container?.Rows, ItemParser.LibraryItem)),
                Continuation: container?.Node.NextContinuation()));
    }

    internal static Page<MusicItem> ParseContinuation(JsonNode json)
    {
        JsonNode? continuation = json.Get("continuationContents");
        if (continuation.Get("gridContinuation") is JsonNode grid)
        {
            return new Page<MusicItem>(
                Items: new EquatableList<MusicItem>(Blocks.ParseBlocks(grid.Get("items").AsArrayOrNull(), ItemParser.LibraryItem)),
                Continuation: grid.NextContinuation());
        }

        if (continuation.Get("musicShelfContinuation") is JsonNode shelf)
        {
            return new Page<MusicItem>(
                Items: new EquatableList<MusicItem>(Blocks.ParseBlocks(shelf.Get("contents").AsArrayOrNull(), ItemParser.LibraryItem)),
                Continuation: shelf.NextContinuation());
        }

        throw InnerTubeException.UnexpectedResponse();
    }

    // The shelf sits directly in the section list, or in an `itemSectionRenderer`. No shelf means no subscriptions.
    internal static Page<Artist> ParsePodcastChannels(JsonNode json)
    {
        JsonNode? list = json.SectionList();
        if (list is null)
        {
            throw InnerTubeException.UnexpectedResponse();
        }

        JsonNode? shelf = null;
        if (list.Get("contents").AsArrayOrNull() is JsonArray contents)
        {
            foreach (JsonNode? block in contents)
            {
                JsonNode? inner = block.Get("itemSectionRenderer").Get("contents").At(0) ?? block;
                if (inner.Get("musicShelfRenderer") is JsonNode candidate)
                {
                    shelf = candidate;
                    break;
                }
            }
        }

        return new Page<Artist>(
            Items: new EquatableList<Artist>(Blocks.ParseBlocks(shelf.Get("contents").AsArrayOrNull(), ItemParser.Channel)),
            Continuation: shelf.NextContinuation());
    }

    internal static Page<Artist> ParsePodcastChannelsContinuation(JsonNode json)
    {
        JsonNode? shelf = json.Get("continuationContents").Get("musicShelfContinuation");
        if (shelf is null)
        {
            throw InnerTubeException.UnexpectedResponse();
        }

        return new Page<Artist>(
            Items: new EquatableList<Artist>(Blocks.ParseBlocks(shelf.Get("contents").AsArrayOrNull(), ItemParser.Channel)),
            Continuation: shelf.NextContinuation());
    }

    // The grid or shelf sits in an `itemSectionRenderer`, or directly in the section list.
    private static (JsonNode Node, JsonArray? Rows)? FindContainer(JsonArray? blocks)
    {
        if (blocks is null)
        {
            return null;
        }

        foreach (JsonNode? block in blocks)
        {
            JsonNode? inner = block.Get("itemSectionRenderer").Get("contents").At(0) ?? block;
            if (inner.Get("gridRenderer") is JsonNode grid)
            {
                return (grid, grid.Get("items").AsArrayOrNull());
            }

            if (inner.Get("musicShelfRenderer") is JsonNode shelf)
            {
                return (shelf, shelf.Get("contents").AsArrayOrNull());
            }
        }

        return null;
    }

    // A chip runs a `commandExecutorCommand` whose first `browseEndpoint` is the section. The icon-only chip (back to the landing page) has no title.
    private static List<Chip> ParseChips(JsonNode? chipCloud)
    {
        List<Chip> results = [];
        if (chipCloud.Get("chips").AsArrayOrNull() is not JsonArray chips)
        {
            return results;
        }

        foreach (JsonNode? block in chips)
        {
            JsonNode? chip = block.Get("chipCloudChipRenderer");
            string? title = InnerTubeJson.Text(chip.Get("text"));
            if (chip is null || title is null)
            {
                continue;
            }

            JsonNode? endpoint = chip.Get("navigationEndpoint");
            JsonArray? commandArray = endpoint.Get("commandExecutorCommand").Get("commands").AsArrayOrNull();
            IEnumerable<JsonNode?> commands = commandArray is not null
                ? commandArray
                : endpoint is not null ? [endpoint] : [];

            BrowseTarget? target = null;
            foreach (JsonNode? command in commands)
            {
                BrowseTarget? candidate = ItemParser.BrowseTargetOf(command.Get("browseEndpoint"));
                if (candidate is not null)
                {
                    target = candidate;
                    break;
                }
            }

            if (target is null || IsHiddenSection(target.BrowseId))
            {
                continue;
            }

            results.Add(new Chip(title, Target: target, IsSelected: chip.Get("isSelected").AsBool() ?? false));
        }

        return results;
    }

    // Every option carries a check icon, so the button title is what names the current order.
    private static List<LibrarySort> ParseSorts(JsonNode? button)
    {
        List<LibrarySort> results = [];
        if (button is null)
        {
            return results;
        }

        string? current = InnerTubeJson.Text(button.Get("title"));
        if (button.Get("menu").Get("musicMultiSelectMenuRenderer").Get("options").AsArrayOrNull() is not JsonArray options)
        {
            return results;
        }

        foreach (JsonNode? option in options)
        {
            JsonNode? item = option.Get("musicMultiSelectMenuItemRenderer");
            string? title = InnerTubeJson.Text(item.Get("title"));
            if (item is null || title is null)
            {
                continue;
            }

            string? token = null;
            if (item.Get("selectedCommand").Get("commandExecutorCommand").Get("commands").AsArrayOrNull() is JsonArray commands)
            {
                foreach (JsonNode? command in commands)
                {
                    if (command.Get("browseSectionListReloadEndpoint")
                            .Get("continuation")
                            .Get("reloadContinuationData")
                            .Get("continuation").AsString() is string candidate)
                    {
                        token = candidate;
                        break;
                    }
                }
            }

            if (token is not null)
            {
                results.Add(new LibrarySort(title, token, IsSelected: title == current));
            }
        }

        return results;
    }
}
