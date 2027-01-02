using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Localization;

namespace RutaWave.Presentation.Search;

public static class SearchSections
{
    public const int RowLimit = 4;

    // A list is ordered by preference: Community playlists first, Featured as the fallback.
    private static readonly (SearchSectionKind Kind, string[] Prefixes)[] ParamsPrefixes =
    [
        (SearchSectionKind.Songs, ["EgWKAQII"]),
        (SearchSectionKind.Videos, ["EgWKAQIQ"]),
        (SearchSectionKind.Albums, ["EgWKAQIY"]),
        (SearchSectionKind.Artists, ["EgWKAQIg"]),
        (SearchSectionKind.Playlists, ["EgeKAQQoAEAB", "EgeKAQQoADgB"]),
        (SearchSectionKind.Podcasts, ["EgWKAQJQ"]),
        (SearchSectionKind.Episodes, ["EgWKAQJI"]),
    ];

    /// <summary>What a filter shows; <see langword="null"/> without a filter or for one the app does not know.</summary>
    public static SearchSectionKind? KindOf(string? filter)
    {
        foreach ((SearchSectionKind kind, string[] prefixes) in ParamsPrefixes)
        {
            if (filter is not null && prefixes.Any(prefix => filter.StartsWith(prefix, StringComparison.Ordinal)))
            {
                return kind;
            }
        }

        return null;
    }

    /// <summary>Fixed-order sections of an unfiltered response; empty kinds and links are dropped.</summary>
    public static EquatableList<SearchSection> Of(IReadOnlyList<MusicItem> items, IReadOnlyList<Chip> chips)
    {
        ILookup<SearchSectionKind?, MusicItem> found = items.ToLookup(KindOf);
        return
        [
            .. ParamsPrefixes
                .Where(entry => found.Contains(entry.Kind))
                .Select(entry => new SearchSection(
                    entry.Kind, [.. found[entry.Kind].Take(RowLimit)], ShowAllParams(entry.Prefixes, chips))),
        ];
    }

    /// <summary>A <see cref="StringKeys"/> key.</summary>
    public static string TitleKey(this SearchSectionKind kind) => kind switch
    {
        SearchSectionKind.Songs => StringKeys.Songs,
        SearchSectionKind.Videos => StringKeys.Videos,
        SearchSectionKind.Albums => StringKeys.Albums,
        SearchSectionKind.Artists => StringKeys.Artists,
        SearchSectionKind.Playlists => StringKeys.Playlists,
        SearchSectionKind.Podcasts => StringKeys.Podcasts,
        SearchSectionKind.Episodes => StringKeys.Episodes,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static SearchSectionKind? KindOf(MusicItem item) => item switch
    {
        MusicItem.TrackItem { Value.IsVideo: true } => SearchSectionKind.Videos,
        MusicItem.TrackItem => SearchSectionKind.Songs,
        MusicItem.AlbumItem => SearchSectionKind.Albums,
        MusicItem.ArtistItem => SearchSectionKind.Artists,
        MusicItem.PlaylistItem => SearchSectionKind.Playlists,
        MusicItem.PodcastItem => SearchSectionKind.Podcasts,
        MusicItem.EpisodeItem => SearchSectionKind.Episodes,
        _ => null,
    };

    private static string? ShowAllParams(string[] prefixes, IReadOnlyList<Chip> chips) => prefixes
        .Select(prefix => chips.Select(chip => chip.SearchParams)
            .FirstOrDefault(value => value?.StartsWith(prefix, StringComparison.Ordinal) == true))
        .FirstOrDefault(value => value is not null);
}
