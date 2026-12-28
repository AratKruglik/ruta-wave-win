using System.Text.Json.Nodes;
using RutaWave.Music.Catalog;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;

namespace RutaWave.InnerTube;

/// <summary>
/// Parses InnerTube <c>next</c> responses and queue continuations into <see cref="WatchNext"/> and <see cref="Page{T}"/>.
/// </summary>
internal static class WatchNextParser
{
    internal static WatchNext Parse(JsonNode json)
    {
        List<JsonNode> tabs = [];
        if (json.Get("contents")
                .Get("singleColumnMusicWatchNextResultsRenderer")
                .Get("tabbedRenderer")
                .Get("watchNextTabbedResultsRenderer")
                .Get("tabs").AsArrayOrNull() is JsonArray rawTabs)
        {
            foreach (JsonNode? entry in rawTabs)
            {
                if (entry.Get("tabRenderer") is JsonNode tabRenderer)
                {
                    tabs.Add(tabRenderer);
                }
            }
        }

        JsonNode? queue = tabs.Count > 0 ? tabs[0].Get("content").Get("musicQueueRenderer") : null;
        JsonNode? panel = queue.Get("content").Get("playlistPanelRenderer");
        if (queue is null || panel is null)
        {
            throw InnerTubeException.UnexpectedResponse();
        }

        // Tabs are keyed on the page type, never on the localized title. A disabled tab keeps its endpoint and is `unselectable`.
        string? BrowseIdFor(string pageType, bool selectableOnly = false)
        {
            foreach (JsonNode tab in tabs)
            {
                JsonNode? browseEndpoint = tab.Get("endpoint").Get("browseEndpoint");
                if (ItemParser.PageType(browseEndpoint) == pageType
                    && !(selectableOnly && tab.Get("unselectable").AsBool() == true))
                {
                    return browseEndpoint.Get("browseId").AsString();
                }
            }

            return null;
        }

        List<JsonNode?> blocks = panel.Get("contents").AsArrayOrNull() is JsonArray rawBlocks
            ? [.. rawBlocks]
            : [];

        WatchTarget? automix = null;
        foreach (JsonNode? block in blocks)
        {
            if (ItemParser.WatchTargetOf(
                    block.Get("automixPreviewVideoRenderer")
                        .Get("content")
                        .Get("automixPlaylistVideoRenderer")
                        .Get("navigationEndpoint")) is WatchTarget candidate)
            {
                automix = candidate;
                break;
            }
        }

        List<JsonNode> queueBlocks = blocks
            .Where(static b => b is not null && b.Get("automixPreviewVideoRenderer") is null)
            .Select(static b => b!)
            .ToList();
        Page<QueueItem> queuePage = new(
            Items: new EquatableList<QueueItem>(Blocks.ParseBlocks(queueBlocks, ParseQueueItem)),
            Continuation: panel.NextContinuation());

        return new WatchNext(
            Queue: queuePage,
            Automix: automix,
            Chips: ItemParser.Chips(queue.Get("subHeaderChipCloud").Get("chipCloudRenderer")),
            PlayingFrom: InnerTubeJson.Text(queue.Get("header").Get("musicQueueHeaderRenderer").Get("subtitle")),
            PlaylistId: panel.Get("playlistId").AsString(),
            LyricsBrowseId: BrowseIdFor("MUSIC_PAGE_TYPE_TRACK_LYRICS", selectableOnly: true),
            RelatedBrowseId: BrowseIdFor("MUSIC_PAGE_TYPE_TRACK_RELATED"),
            Rating: OverlayRating(json),
            RatedVideoId: ServedVideoId(json));
    }

    internal static Page<QueueItem> ParseContinuation(JsonNode json)
    {
        JsonNode? panel = json.Get("continuationContents").Get("playlistPanelContinuation");
        if (panel is null)
        {
            throw InnerTubeException.UnexpectedResponse();
        }

        return new Page<QueueItem>(
            Items: new EquatableList<QueueItem>(Blocks.ParseBlocks(panel.Get("contents").AsArrayOrNull(), ParseQueueItem)),
            Continuation: panel.NextContinuation());
    }

    private static VideoId? ServedVideoId(JsonNode json) =>
        json.Get("currentVideoEndpoint").Get("watchEndpoint").Get("videoId").AsString() is string raw
        && VideoId.TryCreate(raw, out VideoId id)
            ? id
            : null;

    /// <summary>Only the overlay that targets the served video counts, so a status is never tagged to another track.</summary>
    private static Rating? OverlayRating(JsonNode json)
    {
        if (ServedVideoId(json) is not VideoId served)
        {
            return null;
        }

        JsonArray? actions = json.Get("playerOverlays").Get("playerOverlayRenderer").Get("actions").AsArrayOrNull();
        if (actions is null)
        {
            return null;
        }

        foreach (JsonNode? action in actions)
        {
            JsonNode? button = action.Get("likeButtonRenderer");
            if (button is not null && button.Get("target").Get("videoId").AsString() == served.RawValue)
            {
                return ItemParser.RatingFromLikeStatus(button.Get("likeStatus").AsString());
            }
        }

        return null;
    }

    private static QueueItem? ParseQueueItem(JsonNode block)
    {
        if (block.Get("playlistPanelVideoRenderer") is JsonNode renderer)
        {
            return ItemParser.QueueItem(renderer) is Track song
                ? new QueueItem(song, renderer.Get("selected").AsBool() ?? false, Counterpart: null)
                : null;
        }

        JsonNode? wrapper = block.Get("playlistPanelVideoWrapperRenderer");
        JsonNode? primary = wrapper.Get("primaryRenderer").Get("playlistPanelVideoRenderer");
        if (wrapper is null || primary is null || ItemParser.QueueItem(primary) is not Track primarySong)
        {
            return null;
        }

        JsonNode? counterpartRenderer = wrapper.Get("counterpart").At(0).Get("counterpartRenderer").Get("playlistPanelVideoRenderer");
        Track? counterpart = counterpartRenderer is not null ? ItemParser.QueueItem(counterpartRenderer) : null;
        return new QueueItem(
            primarySong,
            primary.Get("selected").AsBool() ?? false,
            counterpart);
    }
}
