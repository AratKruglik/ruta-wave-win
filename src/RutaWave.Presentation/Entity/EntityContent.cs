using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Browse;

namespace RutaWave.Presentation.Entity;

/// <param name="Tracks">The playlist rows; empty for an album and an artist.</param>
/// <param name="Episodes">The podcast rows; empty for everything else.</param>
/// <param name="Sections">Suggestions for an own playlist, Related for any other; playlist only.</param>
public sealed record EntityContent(
    EntityPage Page,
    EquatableList<Track> Tracks,
    EquatableList<Episode> Episodes,
    BrowsePaging Paging,
    EquatableList<Shelf> Sections,
    bool IsSaved,
    bool? IsSubscribed);
