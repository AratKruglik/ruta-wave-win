using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Catalog;

public sealed record PodcastPage(
    PageHeader Header,
    PlaylistId? PlaylistId,
    Page<Episode> Episodes);
