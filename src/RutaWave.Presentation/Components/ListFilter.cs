using System.Globalization;
using System.Text;
using RutaWave.Music.Catalog;

namespace RutaWave.Presentation.Components;

/// <summary>The match rule of the Library, playlist and album filter fields. Every word of the query must be found in some field.</summary>
public sealed class ListFilter(string query)
{
    private readonly string[] _words = WithoutMarks(query).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    public bool IsActive => _words.Length > 0;

    public bool Matches(Track song)
    {
        ArgumentNullException.ThrowIfNull(song);
        return Matches([song.Title, .. song.Artists.Select(artist => artist.Name), song.Album?.Name]);
    }

    public bool Matches(MusicItem item) => item switch
    {
        MusicItem.TrackItem { Value: var song } => Matches(song),
        MusicItem.AlbumItem { Value: var album } => Matches([album.Title, .. album.Artists.Select(artist => artist.Name)]),
        MusicItem.PlaylistItem { Value: var playlist } => Matches([playlist.Title]),
        MusicItem.ArtistItem { Value: var artist } => Matches([artist.Name]),
        MusicItem.LinkItem { Value: var link } => Matches([link.Title]),
        MusicItem.PodcastItem { Value: var podcast } => Matches([podcast.Title]),
        MusicItem.EpisodeItem { Value: var episode } => Matches([episode.Title]),
        _ => throw new ArgumentOutOfRangeException(nameof(item)),
    };

    private bool Matches(string?[] fields) => _words.All(word => fields.Any(field =>
        field is not null && WithoutMarks(field).Contains(word, StringComparison.OrdinalIgnoreCase)));

    // By decomposition: the culture comparison keeps й apart from и, which Finder and the macOS app fold.
    // By runes first: normalising half of a surrogate pair throws.
    private static string WithoutMarks(string text) => Ascii.IsValid(text)
        ? text
        : string.Concat(string.Concat(text.EnumerateRunes()).Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));
}
