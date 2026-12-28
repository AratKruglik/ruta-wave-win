using System.Text.Json.Nodes;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;

namespace RutaWave.InnerTube;

/// <summary>
/// Parses podcast show pages (<c>MPSP…</c>) and their continuations.
/// </summary>
internal static class PodcastParser
{
    // The show page has no play button; a guest gets no description. The author links to the channel when the strapline run does.
    // Save is the same `likeEndpoint` as a playlist's, on the bare `PL…` id.
    internal static PodcastPage Parse(JsonNode json)
    {
        if (json is not JsonObject root || !root.ContainsKey("contents"))
        {
            throw InnerTubeException.NotAvailable();
        }

        JsonNode? renderer = json.TwoColumnHeader();
        PageHeader? parsed = renderer is not null ? PageHeaderParser.ParseResponsive(renderer) : null;
        if (renderer is null || parsed is null)
        {
            throw InnerTubeException.UnexpectedResponse();
        }

        string? author = InnerTubeJson.Text(renderer.Get("straplineTextOne"));
        string? rawAuthorId = renderer.Get("straplineTextOne").Get("runs").At(0).Get("navigationEndpoint").Get("browseEndpoint").Get("browseId").AsString();
        string? authorId = rawAuthorId is not null && rawAuthorId.StartsWith("UC", StringComparison.Ordinal) && ChannelId.TryCreate(rawAuthorId, out ChannelId parsedAuthorId)
            ? parsedAuthorId.RawValue
            : null;
        EquatableList<ItemRef> artists = author is not null
            ? new EquatableList<ItemRef>([new ItemRef(author, authorId)])
            : default;

        PageHeader header = new(
            Title: parsed.Title,
            Subtitle: parsed.Subtitle,
            SecondSubtitle: parsed.SecondSubtitle,
            Description: parsed.Description,
            ThumbnailUrl: parsed.ThumbnailUrl,
            Artists: artists,
            IsSaved: parsed.IsSaved);

        JsonNode? shelf = null;
        if (json.TwoColumnSections().Get("contents").AsArrayOrNull() is JsonArray sections)
        {
            foreach (JsonNode? block in sections)
            {
                if (block.Get("musicShelfRenderer") is JsonNode candidate)
                {
                    shelf = candidate;
                    break;
                }
            }
        }

        if (shelf is null)
        {
            Blocks.Log("Show page without an episode shelf");
        }

        PlaylistId? playlistId = null;
        if (renderer.Get("buttons").AsArrayOrNull() is JsonArray buttons)
        {
            foreach (JsonNode? button in buttons)
            {
                if (button.Get("menuRenderer").Get("items").AsArrayOrNull() is not JsonArray items)
                {
                    continue;
                }

                foreach (JsonNode? item in items)
                {
                    string? rawPlaylistId = item.Get("toggleMenuServiceItemRenderer")
                        .Get("toggledServiceEndpoint")
                        .Get("likeEndpoint")
                        .Get("target")
                        .Get("playlistId").AsString();
                    if (rawPlaylistId is not null && PlaylistId.TryCreate(rawPlaylistId, out PlaylistId parsedPlaylistId))
                    {
                        playlistId = parsedPlaylistId;
                        break;
                    }
                }

                if (playlistId is not null)
                {
                    break;
                }
            }
        }

        if (playlistId is null)
        {
            Blocks.Log("Show header without a save target");
        }

        return new PodcastPage(
            Header: header,
            PlaylistId: playlistId,
            Episodes: new Page<Episode>(
                Items: new EquatableList<Episode>(Blocks.ParseBlocks(shelf.Get("contents").AsArrayOrNull(), ItemParser.Episode)),
                Continuation: shelf.NextContinuation()));
    }

    internal static Page<Episode> ParseContinuation(JsonNode json)
    {
        JsonNode? shelf = json.Get("continuationContents").Get("musicShelfContinuation");
        if (shelf is null)
        {
            throw InnerTubeException.UnexpectedResponse();
        }

        return new Page<Episode>(
            Items: new EquatableList<Episode>(Blocks.ParseBlocks(shelf.Get("contents").AsArrayOrNull(), ItemParser.Episode)),
            Continuation: shelf.NextContinuation());
    }
}
