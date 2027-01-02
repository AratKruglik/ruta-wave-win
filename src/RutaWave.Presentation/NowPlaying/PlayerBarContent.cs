using RutaWave.Music.Catalog;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Presentation.NowPlaying;

/// <summary>What the middle of the player bar shows: the item that is starting, an ad, or the playing track.</summary>
/// <param name="Title"><see langword="null"/> while an ad plays: the bar names the ad itself.</param>
/// <param name="Subtitle">Parts in order, separators included. A part with a browse id is a link.</param>
public sealed record PlayerBarContent(string? Title, EquatableList<ItemRef> Subtitle, Uri? ArtworkUrl, bool IsVideo)
{
    private const string ArtistSeparator = ", ";

    public static PlayerBarContent Of(NowPlayingViewModel nowPlaying)
    {
        ArgumentNullException.ThrowIfNull(nowPlaying);
        if (nowPlaying.PendingItem is { } pending)
        {
            return new PlayerBarContent(
                pending.CardTitle(), Plain(pending.CardSubtitle()), pending.ThumbnailUrl(), pending.IsVideoCard());
        }

        SongInfo? song = nowPlaying.Song;
        TrackDetails? details = nowPlaying.CurrentDetails;
        bool isVideo = details?.IsVideo == true;
        return nowPlaying.IsAd || song is null
            ? new PlayerBarContent(nowPlaying.IsAd ? null : "", [], song?.ArtworkUrl, isVideo)
            : new PlayerBarContent(song.Title, SubtitleOf(song, details), song.ArtworkUrl, isVideo);
    }

    private static EquatableList<ItemRef> SubtitleOf(SongInfo song, TrackDetails? details)
    {
        if (details is null)
        {
            // An empty artist still gets its separator, as in the macOS app.
            return Plain(string.Join(MusicItemText.SubtitleSeparator, new[] { song.Artist, song.Album }.Where(part => part is not null)));
        }

        List<ItemRef> parts = [];
        foreach (ItemRef artist in details.Artists)
        {
            if (parts.Count > 0)
            {
                parts.Add(new ItemRef(ArtistSeparator, null));
            }

            parts.Add(artist);
        }

        if (parts.Count == 0 && song.Artist.Length > 0)
        {
            parts.Add(new ItemRef(song.Artist, null));
        }

        if (details.Album is { } album)
        {
            if (parts.Count > 0)
            {
                parts.Add(new ItemRef(MusicItemText.SubtitleSeparator, null));
            }

            parts.Add(album);
        }

        return new EquatableList<ItemRef>(parts);
    }

    private static EquatableList<ItemRef> Plain(string? text) => string.IsNullOrEmpty(text) ? [] : [new ItemRef(text, null)];
}
