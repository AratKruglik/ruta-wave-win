using RutaWave.Presentation.Navigation;

namespace RutaWave.Presentation.Entity;

public static class PlaylistLink
{
    /// <summary><see langword="null"/> for Liked music, which has no public URL.</summary>
    public static Uri? ShareUrl(string browseId) =>
        browseId == Route.LikedMusicBrowseId ? null : ListUrl(BareId(browseId));

    internal static Uri ListUrl(string playlistId) =>
        new($"https://music.youtube.com/playlist?list={Uri.EscapeDataString(playlistId)}");

    internal static Uri WatchUrl(string videoId) => new($"https://music.youtube.com/watch?v={Uri.EscapeDataString(videoId)}");

    internal static string BareId(string browseId) => browseId.StartsWith("VL", StringComparison.Ordinal) ? browseId[2..] : browseId;
}
