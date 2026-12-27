using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Catalog;

public sealed record Artist(
    string BrowseId,
    string Name,
    string? Subtitle = null,
    Uri? ThumbnailUrl = null,
    ChartRank? Rank = null,
    bool? IsSubscribed = null,
    ChannelId? ChannelId = null);
