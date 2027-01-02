using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Browse;
using RutaWave.Presentation.Entity;
using RutaWave.Presentation.Shell;
using RutaWave.Presentation.Tests.Localization;

namespace RutaWave.Presentation.Tests.Entity;

/// <summary>The pages and the loader that the entity tests share.</summary>
internal static class EntityPages
{
    public static readonly DictionaryStrings Strings = DictionaryStrings.FromResw("en-US");

    /// <summary>Every page fails; every change succeeds.</summary>
    public static EntityLoader Stub { get; } = new(
        (_, _) => throw Failure(),
        (_, _) => throw Failure(),
        (_, _) => throw Failure(),
        (_, _) => throw Failure(),
        (_, _) => throw Failure(),
        (_, _) => throw Failure(),
        (_, _) => throw Failure(),
        (_, _) => Task.CompletedTask,
        (_, _) => Task.CompletedTask,
        (_, _) => NoRows());

    public static InvalidOperationException Failure() => new();

    public static Task<IReadOnlyList<AddedPlaylistRow>> NoRows() => Rows();

    public static Task<IReadOnlyList<AddedPlaylistRow>> Rows(params AddedPlaylistRow[] rows) =>
        Task.FromResult<IReadOnlyList<AddedPlaylistRow>>(rows);

    /// <summary>What the server answers: one row for each song added.</summary>
    public static Task<IReadOnlyList<AddedPlaylistRow>> AddedRows(IReadOnlyList<PlaylistEdit> edits, string prefix = "n") =>
        Rows([.. edits.OfType<PlaylistEdit.Add>().Select(add => new AddedPlaylistRow(add.VideoId, prefix + add.VideoId.RawValue))]);

    public static Track Song(string id) => new(VideoId.Create(id), id);

    public static Task<Page<Track>> Songs(string[] ids, string? next = null) =>
        Task.FromResult(new Page<Track>([.. ids.Select(Song)], next));

    public static PlaylistPage Playlist(
        string[]? ids = null, string? next = null, string? sections = null, bool owned = false, bool saved = false) => new(
        new PageHeader("P", IsSaved: saved), new Page<Track>([.. (ids ?? ["a", "b"]).Select(Song)], next), sections, owned);

    public static PlaylistPage OwnPlaylist(string[] ids, string? sections = null) => new(
        new PageHeader("Mine", Description: "d"),
        new Page<Track>([.. ids.Select(id => Song(id).WithPlaylistSetVideoId("s" + id))], null),
        sections,
        IsOwned: true,
        PlaylistPrivacy.Private);

    public static PlaylistPage Liked(string[] ids, string count, string? next = null) => new(
        new PageHeader("Liked music", SecondSubtitle: count), new Page<Track>([.. ids.Select(Song)], next), null);

    public static Task<Page<Shelf>> Suggestions(params string[] ids) => Task.FromResult(new Page<Shelf>(
        [new Shelf("Suggestions", ShelfLayout.List, [.. ids.Select(id => new MusicItem.TrackItem(Song(id)))])], null));

    public static Episode Episode(string id, bool available = true) => new(VideoId.Create(id), id, IsAvailable: available);

    public static PodcastPage Podcast(Episode[] episodes, string? next = null, string? playlistId = "PLshow") => new(
        new PageHeader("Show"), playlistId is null ? null : PlaylistId.Create(playlistId), new Page<Episode>([.. episodes], next));

    public static AlbumPage Album(string? audio = "OLAK1", bool saved = false) => new(
        new PageHeader("A", Play: new WatchTarget(PlaylistId: PlaylistId.Create("OLAK1")), IsSaved: saved),
        "Album",
        "1997",
        audio is null ? null : PlaylistId.Create(audio),
        [],
        []);

    public static ArtistPage Artist(bool? subscribed = false) => new(
        "N", null, null, subscribed, ChannelId.Create("UCchan"), new WatchTarget(PlaylistId: PlaylistId.Create("RDshuffle")), null, [], null, null);

    public static EntityViewModel Model(
        EntityLoader loader,
        EntityKind? kind = null,
        bool signedIn = true,
        ToastCenter? toasts = null,
        LibraryService? library = null,
        Action<LibraryChange>? onLibraryChange = null) => new(
        kind ?? new EntityKind.Playlist("VLPL1"), loader, () => signedIn, toasts ?? new ToastCenter(), Strings, library, onLibraryChange);

    public static EntityContent? Content(EntityViewModel model) => (model.State as EntityState.Loaded)?.Content;

    public static string[] TrackIds(EntityViewModel model) => Ids(model.State);

    public static string[] VisibleIds(EntityViewModel model) => Ids(model.VisibleState);

    public static BrowsePaging? Paging(EntityViewModel model) => Content(model)?.Paging;

    private static string[] Ids(EntityState state) =>
        state is EntityState.Loaded { Content: var content } ? [.. content.Tracks.Select(track => track.VideoId.RawValue)] : [];
}
