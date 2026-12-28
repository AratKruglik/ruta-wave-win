using System.Text.Json.Nodes;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;

namespace RutaWave.InnerTube;

/// <summary>
/// Parses playlist pages (<c>VL…</c>, including <c>VLLM</c>, <c>VLOLAK…</c>, <c>VLSE</c>) and their continuations.
/// </summary>
internal static class PlaylistParser
{
    /// <summary>Both the two-column page (album-like header) and the single-column page (artist Top songs, Videos) are playlists.</summary>
    internal static PlaylistPage Parse(JsonNode json)
    {
        if (json is not JsonObject root || !root.ContainsKey("contents"))
        {
            throw InnerTubeException.NotAvailable();
        }

        PageHeader header;
        JsonArray? blocks;
        string? sectionsContinuation = null;

        if (json.TwoColumnHeader() is JsonNode renderer)
        {
            PageHeader? parsed = PageHeaderParser.ParseResponsive(renderer);
            if (parsed is null)
            {
                throw InnerTubeException.UnexpectedResponse();
            }

            header = parsed;
            JsonNode? sections = json.TwoColumnSections();
            blocks = sections.Get("contents").AsArrayOrNull();
            sectionsContinuation = sections.NextContinuation();
        }
        else if (InnerTubeJson.Text(json.Get("header").Get("musicHeaderRenderer").Get("title")) is string title)
        {
            header = new PageHeader(title);
            blocks = json.SectionList().Get("contents").AsArrayOrNull();
        }
        else
        {
            throw InnerTubeException.UnexpectedResponse();
        }

        JsonNode? shelf = FindPlaylistShelf(blocks);
        JsonNode? editable = json.TwoColumnFirstItem().Get("musicEditablePlaylistDetailHeaderRenderer");
        PlaylistPrivacy? privacy = editable
            .Get("editHeader")
            .Get("musicPlaylistEditHeaderRenderer")
            .Get("privacy").AsString() switch
        {
            "PUBLIC" => PlaylistPrivacy.Public,
            "UNLISTED" => PlaylistPrivacy.Unlisted,
            "PRIVATE" => PlaylistPrivacy.Private,
            _ => null,
        };

        return new PlaylistPage(
            Header: header,
            Tracks: new Page<Track>(
                Items: new EquatableList<Track>(Blocks.ParseBlocks(shelf.Get("contents").AsArrayOrNull(), ItemParser.PlaylistRow)),
                Continuation: shelf.NextContinuation()),
            SectionsContinuation: sectionsContinuation,
            IsOwned: editable is not null,
            Privacy: privacy);
    }

    internal static Page<Track> ParsePlaylistContinuation(JsonNode json) =>
        ParseContinuation(json, ItemParser.PlaylistRow);

    /// <summary><c>VLSE</c>. No header is required: the page shows its own title. A page without a shelf is empty, not an error.</summary>
    internal static Page<Episode> ParseEpisodesPlaylist(JsonNode json)
    {
        if (json is not JsonObject root || !root.ContainsKey("contents"))
        {
            throw InnerTubeException.NotAvailable();
        }

        JsonArray? blocks = json.TwoColumnSections().Get("contents").AsArrayOrNull()
            ?? json.SectionList().Get("contents").AsArrayOrNull();
        JsonNode? shelf = FindPlaylistShelf(blocks);
        return new Page<Episode>(
            Items: new EquatableList<Episode>(Blocks.ParseBlocks(shelf.Get("contents").AsArrayOrNull(), ItemParser.Episode)),
            Continuation: shelf.NextContinuation());
    }

    internal static Page<Episode> ParseEpisodesContinuation(JsonNode json) =>
        ParseContinuation(json, ItemParser.Episode);

    private static Page<T> ParseContinuation<T>(JsonNode json, Func<JsonNode, T?> parse)
        where T : class
    {
        JsonArray? rows = null;
        if (json.Get("onResponseReceivedActions").AsArrayOrNull() is JsonArray actions)
        {
            foreach (JsonNode? action in actions)
            {
                if (action.Get("appendContinuationItemsAction").Get("continuationItems").AsArrayOrNull() is JsonArray candidate)
                {
                    rows = candidate;
                    break;
                }
            }
        }

        if (rows is null)
        {
            throw InnerTubeException.UnexpectedResponse();
        }

        return new Page<T>(
            Items: new EquatableList<T>(Blocks.ParseBlocks(rows, parse)),
            Continuation: rows.NextContinuation());
    }

    private static JsonNode? FindPlaylistShelf(JsonArray? blocks)
    {
        if (blocks is null)
        {
            return null;
        }

        foreach (JsonNode? block in blocks)
        {
            if (block.Get("musicPlaylistShelfRenderer") is JsonNode shelf)
            {
                return shelf;
            }
        }

        return null;
    }
}
