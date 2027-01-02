using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Browse;

namespace RutaWave.Presentation.Library;

/// <param name="Items">Already sorted. For playlists this excludes Liked music.</param>
/// <param name="LikedMusic">Playlists only; synthesized when the response has none.</param>
public sealed record LibraryContent(
    LibrarySectionKind Kind,
    EquatableList<MusicItem> Items,
    Playlist? LikedMusic,
    BrowsePaging Paging);
