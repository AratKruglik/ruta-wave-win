using RutaWave.Music.Playback;

namespace RutaWave.PlayerEngine;

internal static class PageStates
{
    public static LikeStatus? ParseLikeStatus(string? page) => page switch
    {
        "LIKE" => LikeStatus.Like,
        "DISLIKE" => LikeStatus.Dislike,
        "INDIFFERENT" => LikeStatus.Indifferent,
        _ => null,
    };

    public static RepeatMode? ParseRepeatMode(string? page) => page switch
    {
        "NONE" => RepeatMode.Off,
        "ALL" => RepeatMode.All,
        "ONE" => RepeatMode.One,
        _ => null,
    };
}
