using System.Security.Cryptography;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Entity;

namespace RutaWave.Presentation.NowPlaying;

/// <summary>What a dragged row, selection or card carries.</summary>
/// <param name="PlaylistId">A card drag: the album or playlist, without its tracks.</param>
/// <param name="SourcePlaylistId">An own-playlist row drag: the playlist the rows came from.</param>
/// <param name="SetVideoIds">The rows' ids in <paramref name="SourcePlaylistId"/>, for reordering.</param>
public sealed record TrackDrag(
    EquatableList<string> VideoIds = default,
    string? PlaylistId = null,
    string? SourcePlaylistId = null,
    EquatableList<string> SetVideoIds = default)
{
    public const int MaxRows = 500;

    /// <summary>What another app gets: the page of the list or of the first song.</summary>
    public Uri ExternalUrl => PlaylistId is { } list ? PlaylistLink.ListUrl(list)
        : VideoIds.Count > 0 ? PlaylistLink.WatchUrl(VideoIds[0])
        : new Uri("https://music.youtube.com");

    public bool IsValid =>
        VideoIds.Count <= MaxRows
        && SetVideoIds.Count <= VideoIds.Count
        && VideoIds.All(id => VideoId.TryCreate(id, out _))
        && SetVideoIds.All(IsListId)
        && (PlaylistId is null || IsListId(PlaylistId))
        && (SourcePlaylistId is null || IsListId(SourcePlaylistId));

    /// <summary><see langword="null"/> for a card that does not drag: an artist, a link, a podcast, an episode.</summary>
    public static TrackDrag? Of(MusicItem item) => item switch
    {
        MusicItem.TrackItem { Value.VideoId.RawValue: var id } => new TrackDrag([id]),
        MusicItem.AlbumItem { Value.PlayTarget.PlaylistId: { } id } => new TrackDrag(PlaylistId: id.RawValue),
        MusicItem.PlaylistItem { Value: var playlist } => new TrackDrag(
            PlaylistId: playlist.PlayTarget?.PlaylistId?.RawValue ?? PlaylistLink.BareId(playlist.BrowseId)),
        _ => null,
    };

    private static bool IsListId(string id) => BrowseId.TryCreate(id, out _);
}

/// <summary>
/// Keeps the payload of the running drag inside the app. Windows lets every app read every format of a drag,
/// so the drag itself carries only a random token.
/// </summary>
public sealed class TrackDragBox
{
    private string? _token;
    private TrackDrag? _drag;

    public string Put(TrackDrag drag)
    {
        _drag = drag;
        _token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        return _token;
    }

    /// <summary><see langword="null"/> for the token of another drag and for a payload with malformed ids.</summary>
    public TrackDrag? Get(string? token) => token is not null && token == _token && _drag is { IsValid: true } ? _drag : null;
}
