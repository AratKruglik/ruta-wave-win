using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Library;

/// <summary>
/// Changes to the user's library. Every call needs a signed-in session and is never retried.
/// A playlist is named by its browse id (<c>VL…</c>) or its bare id.
/// </summary>
public interface ILibraryEditing
{
    /// <summary>
    /// <paramref name="pageId"/> is the channel the rating was made on, <see langword="null"/> the personal profile.
    /// Nothing is sent when the session acts as another one.
    /// </summary>
    Task RateVideoAsync(VideoId videoId, Rating rating, string? pageId, CancellationToken cancellationToken = default);

    /// <summary>Save to library is <see cref="Rating.Like"/>, remove from library is <see cref="Rating.Indifferent"/>.</summary>
    Task RatePlaylistAsync(string playlistId, Rating rating, CancellationToken cancellationToken = default);

    Task<PlaylistId> CreatePlaylistAsync(
        string title,
        string description,
        PlaylistPrivacy privacy,
        IReadOnlyList<VideoId> videoIds,
        CancellationToken cancellationToken = default);

    Task DeletePlaylistAsync(string playlistId, CancellationToken cancellationToken = default);

    /// <summary>All edits go in one request, in order. The result lists the rows an <see cref="PlaylistEdit.Add"/> created.</summary>
    Task<IReadOnlyList<AddedPlaylistRow>> EditPlaylistAsync(
        string playlistId,
        IReadOnlyList<PlaylistEdit> edits,
        CancellationToken cancellationToken = default);

    Task SetSubscribedAsync(bool subscribed, ChannelId channelId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes history or search-history entries. Tokens are bound to the identity that fetched them:
    /// <paramref name="pageId"/> is that channel, <see langword="null"/> the personal profile; nothing is sent when the session acts as another one.
    /// </summary>
    Task SendFeedbackAsync(IReadOnlyList<string> tokens, string? pageId, CancellationToken cancellationToken = default);
}
