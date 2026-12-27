using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Catalog;

public sealed record AlbumPage(
    PageHeader Header,
    string? Type,
    string? Year,
    PlaylistId? AudioPlaylistId,
    EquatableList<AlbumTrack> Tracks,
    EquatableList<Shelf> Shelves);
