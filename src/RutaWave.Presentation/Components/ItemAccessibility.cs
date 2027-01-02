using System.Globalization;
using RutaWave.Music.Catalog;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.NowPlaying;

namespace RutaWave.Presentation.Components;

/// <summary>What a screen reader says for a row or a card.</summary>
public static class ItemAccessibility
{
    public static string TrackName(
        Track track, TrackRowDensity density, TrackRowState state, IStrings strings, string? hiddenArtistId = null)
    {
        ArgumentNullException.ThrowIfNull(track);
        ArgumentNullException.ThrowIfNull(strings);
        return Join(
            state.Number?.ToString(CultureInfo.CurrentCulture),
            track.Title,
            TrackRowText.ArtistLine(track, density, hiddenArtistId),
            track.Album?.Name,
            track.Duration is { } duration ? TimeText.FormatDuration(duration.TotalSeconds) : null,
            state.IsLiked ? strings.GetString(StringKeys.Liked) : null,
            state.IsCurrent ? strings.GetString(StringKeys.NowPlaying) : null,
            state is { IsCurrent: true, IsPaused: true } ? strings.GetString(StringKeys.Paused) : null,
            track.IsAvailable ? null : strings.GetString(StringKeys.Unavailable));
    }

    public static string ArtistName(Artist artist, bool isRanked, IStrings strings)
    {
        ArgumentNullException.ThrowIfNull(artist);
        ChartRank? rank = isRanked ? artist.Rank : null;
        return Join(
            rank?.Position.ToString(CultureInfo.CurrentCulture),
            artist.Name,
            artist.Subtitle,
            rank?.Trend is { } trend ? TrendLabel(trend, strings) : null);
    }

    public static string EpisodeName(Episode episode, bool isCurrent, bool isPaused, IStrings strings)
    {
        ArgumentNullException.ThrowIfNull(episode);
        ArgumentNullException.ThrowIfNull(strings);
        string? progress = (isCurrent, episode.PlayedPercent ?? 0) switch
        {
            (true, _) => strings.GetString(StringKeys.NowPlaying),
            (_, >= 100) => strings.GetString(StringKeys.Played),
            (_, > 0 and int percent) => strings.Format(StringKeys.PlayedCountPercent, percent),
            _ => null,
        };
        return Join(
            episode.Title,
            episode.Subtitle,
            episode.DurationText,
            progress,
            isCurrent && isPaused ? strings.GetString(StringKeys.Paused) : null,
            episode.IsAvailable ? null : strings.GetString(StringKeys.Unavailable));
    }

    public static string CardName(MusicItem item, bool isPlaying, IStrings strings)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(strings);
        return Join(item.CardTitle(), item.CardSubtitle(), isPlaying ? strings.GetString(StringKeys.NowPlaying) : null);
    }

    public static string TrendLabel(ChartTrend trend, IStrings strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        return strings.GetString(trend switch
        {
            ChartTrend.Up => StringKeys.Rising,
            ChartTrend.Down => StringKeys.Falling,
            _ => StringKeys.NoChange,
        });
    }

    private static string Join(params string?[] parts) => string.Join(", ", parts.Where(part => part is not null));
}
