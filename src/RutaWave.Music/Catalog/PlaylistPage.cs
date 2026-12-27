namespace RutaWave.Music.Catalog;

public sealed record PlaylistPage(
    PageHeader Header,
    Page<Track> Tracks,
    string? SectionsContinuation,
    bool IsOwned = false,
    PlaylistPrivacy? Privacy = null);
