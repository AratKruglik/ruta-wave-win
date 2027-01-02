using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.NowPlaying;

namespace RutaWave.Presentation.Components;

/// <summary>The second line of a track row.</summary>
public static class TrackRowText
{
    public const string ArtistSeparator = ", ";

    /// <summary>The artists as links, unless the row hides them (an artist's own page) or has none.</summary>
    public static EquatableList<ItemRef>? LinkedArtists(Track track, string? hiddenArtistId = null)
    {
        ArgumentNullException.ThrowIfNull(track);
        return track.Artists.Count == 0 || IsHidden(track, hiddenArtistId) ? null : track.Artists;
    }

    public static string? ArtistLine(Track track, TrackRowDensity density, string? hiddenArtistId = null)
    {
        ArgumentNullException.ThrowIfNull(track);
        if (IsHidden(track, hiddenArtistId))
        {
            return density == TrackRowDensity.Detailed && track.Subtitle is { } own
                ? Without(own, [.. track.Artists.Select(artist => artist.Name), track.Album?.Name])
                : null;
        }

        string names = string.Join(ArtistSeparator, track.Artists.Select(artist => artist.Name));
        if (names.Length > 0)
        {
            return names;
        }

        // The album has a column of its own there.
        return density == TrackRowDensity.Detailed && track.Album is { } album && track.Subtitle is { } subtitle
            ? Without(subtitle, [album.Name])
            : track.Subtitle;
    }

    private static bool IsHidden(Track track, string? hiddenArtistId) =>
        hiddenArtistId is not null && track.Artists.Count > 0 && track.Artists.All(artist => artist.BrowseId == hiddenArtistId);

    private static string? Without(string subtitle, string?[] omitted)
    {
        string kept = string.Join(
            MusicItemText.SubtitleSeparator,
            subtitle.Split(MusicItemText.SubtitleSeparator).Where(part => !omitted.Contains(part)));
        return kept.Length == 0 ? null : kept;
    }
}
