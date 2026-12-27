using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Catalog;

public sealed record ArtistPage(
    string Name,
    Uri? ThumbnailUrl,
    string? SubscriberCountText,
    bool? IsSubscribed,
    ChannelId? ChannelId,
    WatchTarget? Shuffle,
    WatchTarget? Radio,
    EquatableList<Shelf> Shelves,
    string? Description,
    string? ViewCountText);
