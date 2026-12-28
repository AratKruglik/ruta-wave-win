using System.Text.Json.Nodes;
using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;

namespace RutaWave.InnerTube;

/// <summary>
/// Maps domain ratings and playlist edits to InnerTube mutation endpoints and action payloads.
/// </summary>
internal static class Mutations
{
    internal static IReadOnlyList<AddedPlaylistRow> ParseEditResponse(JsonNode json)
    {
        JsonArray? results = json.Get("playlistEditResults").AsArrayOrNull();
        if (results is null || results.Count == 0)
        {
            return [];
        }

        List<AddedPlaylistRow> rows = [];
        foreach (JsonNode? entry in results)
        {
            JsonNode? data = entry.Get("playlistEditVideoAddedResultData");
            string? rawVideoId = data.Get("videoId").AsString();
            string? setVideoId = data.Get("setVideoId").AsString();
            if (rawVideoId is not null
                && setVideoId is not null
                && VideoId.TryCreate(rawVideoId, out VideoId videoId))
            {
                rows.Add(new AddedPlaylistRow(videoId, setVideoId));
            }
        }

        return rows;
    }

    internal static string Endpoint(this Rating rating) => rating switch
    {
        Rating.Like => "like/like",
        Rating.Dislike => "like/dislike",
        Rating.Indifferent => "like/removelike",
        _ => throw InnerTubeException.InvalidArgument(),
    };

    internal static string WireValue(this PlaylistPrivacy privacy) => privacy switch
    {
        PlaylistPrivacy.Public => "PUBLIC",
        PlaylistPrivacy.Unlisted => "UNLISTED",
        PlaylistPrivacy.Private => "PRIVATE",
        _ => throw InnerTubeException.InvalidArgument(),
    };

    internal static Dictionary<string, object?> ToAction(this PlaylistEdit edit) => edit switch
    {
        PlaylistEdit.Add add => new Dictionary<string, object?>
        {
            ["action"] = "ACTION_ADD_VIDEO",
            ["addedVideoId"] = add.VideoId.RawValue,
            ["dedupeOption"] = "DEDUPE_OPTION_SKIP",
        },
        PlaylistEdit.Remove remove => new Dictionary<string, object?>
        {
            ["action"] = "ACTION_REMOVE_VIDEO",
            ["setVideoId"] = remove.SetVideoId,
            ["removedVideoId"] = remove.VideoId.RawValue,
        },
        PlaylistEdit.Move move => CreateMoveAction(move),
        PlaylistEdit.Rename rename => new Dictionary<string, object?>
        {
            ["action"] = "ACTION_SET_PLAYLIST_NAME",
            ["playlistName"] = PlaylistEdit.ValidTitle(rename.Title) ?? rename.Title,
        },
        PlaylistEdit.SetDescription desc => new Dictionary<string, object?>
        {
            ["action"] = "ACTION_SET_PLAYLIST_DESCRIPTION",
            ["playlistDescription"] = desc.Description,
        },
        PlaylistEdit.SetPrivacy privacy => new Dictionary<string, object?>
        {
            ["action"] = "ACTION_SET_PLAYLIST_PRIVACY",
            ["playlistPrivacy"] = privacy.Privacy.WireValue(),
        },
        _ => throw InnerTubeException.InvalidArgument(),
    };

    private static Dictionary<string, object?> CreateMoveAction(PlaylistEdit.Move move)
    {
        Dictionary<string, object?> action = new()
        {
            ["action"] = "ACTION_MOVE_VIDEO_BEFORE",
            ["setVideoId"] = move.SetVideoId,
        };
        if (move.Before is not null)
        {
            action["movedSetVideoIdSuccessor"] = move.Before;
        }

        return action;
    }
}
