using System.ComponentModel;
using System.Globalization;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Browse;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.NowPlaying;
using RutaWave.Presentation.Shell;

namespace RutaWave.Presentation.Entity;

/// <summary>An album, artist, playlist or podcast page. Port of the macOS <c>EntityModel</c>; used on the UI thread.</summary>
public sealed partial class EntityViewModel : ObservableObject
{
    private readonly EntityLoader _loader;
    private readonly Func<bool> _isSignedIn;
    private readonly ToastCenter _toasts;
    private readonly IStrings _strings;
    private readonly LibraryService? _library;
    private readonly Action<LibraryChange> _onLibraryChange;
    private readonly HashSet<string> _seen = [];
    private int _attempt;
    private bool _lastLoadFailed;
    private int _generation;
    private bool _isRetired;
    private EntityLoadKey? _loadedKey;
    private string? _continuation;
    private string? _sectionsToken;
    private CancellationTokenSource? _paging;
    private int _saveIntent;
    private int _subscribeIntent;

    public EntityViewModel(
        EntityKind kind,
        EntityLoader loader,
        Func<bool> isSignedIn,
        ToastCenter toasts,
        IStrings strings,
        LibraryService? library = null,
        Action<LibraryChange>? onLibraryChange = null)
    {
        Kind = kind;
        _loader = loader;
        _isSignedIn = isSignedIn;
        _toasts = toasts;
        _strings = strings;
        _library = library;
        _onLibraryChange = onLibraryChange ?? (static _ => { });
        if (IsLikedMusic && library is not null)
        {
            library.OnRated = OnRated;
            library.PropertyChanged += OnLibraryPropertyChanged;
        }
    }

    public EntityKind Kind { get; }

    public EntityState State
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(VisibleState));
            }
        }
    } = new EntityState.Loading();

    /// <summary>A guest loads only after the guest visitor is connected, so a page and its continuation share one visitor.</summary>
    public bool IsReady
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(LoadKey));
            }
        }
    } = true;

    /// <summary>While a filter has text the track list pages to its end, one page at a time. Playlists only.</summary>
    public bool LoadsAll
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
            {
                ContinueLoadingAll();
            }
        }
    }

    /// <summary>False once the page left the screen: its undo entries are gone, so an edit that finishes later offers no Undo.</summary>
    public bool IsOnScreen { get; set; } = true;

    /// <summary>A new key asks the page for another load.</summary>
    public EntityLoadKey LoadKey => new(Kind, _attempt, IsReady);

    /// <summary>Loads the page unless it already has; never throws.</summary>
    /// <param name="notBefore">Holds the answer back until the push animation is over.</param>
    public async Task LoadAsync(Task? notBefore = null, CancellationToken cancellationToken = default)
    {
        EntityLoadKey key = LoadKey;
        if (_isRetired || !key.IsReady || _loadedKey == key)
        {
            return;
        }

        int captured = _generation;
        if (State is not EntityState.Loaded)
        {
            State = new EntityState.Loading();
        }

        try
        {
            EntityContent content = await FetchAsync(cancellationToken);
            if (notBefore is not null)
            {
                await notBefore;
            }

            if (cancellationToken.IsCancellationRequested || _generation != captured)
            {
                return;
            }

            CancelPaging();
            Prime(content);
            State = new EntityState.Loaded(content);
            _loadedKey = key;
            _lastLoadFailed = false;
            ContinueLoadingAll();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (cancellationToken.IsCancellationRequested || _generation != captured)
            {
                return;
            }

            if (ex.GetRemoteFailure() == RemoteFailure.NotAvailable)
            {
                State = new EntityState.NotAvailable();
            }
            else if (State is EntityState.Loaded)
            {
                _lastLoadFailed = true;
            }
            else
            {
                State = new EntityState.Failed();
            }
        }
    }

    public void Retry()
    {
        _attempt++;
        OnPropertyChanged(nameof(LoadKey));
    }

    /// <summary>Called when the network comes back: reloads a failed page, or lets the footer retry a failed continuation.</summary>
    public void ReloadIfFailed()
    {
        if (State is EntityState.Failed || _lastLoadFailed)
        {
            Retry();
        }
        else if (State is EntityState.Loaded { Content.Paging: BrowsePaging.Failed })
        {
            SetPaging(BrowsePaging.Idle);
            ContinueLoadingAll();
        }
    }

    public void LoadMore()
    {
        if (!_isRetired && State is EntityState.Loaded { Content.Paging: BrowsePaging.Idle } && _continuation is { } token)
        {
            SetPaging(BrowsePaging.Loading);
            _ = LoadMoreAsync(token, _generation, PagingToken());
        }
    }

    public void RetryMore()
    {
        SetPaging(BrowsePaging.Idle);
        LoadMore();
    }

    /// <summary>Suggestions or Related: non-essential, so a failure leaves the shelves out. Starts once, after the last track page.</summary>
    public void LoadSections()
    {
        if (!_isRetired && State is EntityState.Loaded { Content.Paging: BrowsePaging.Done } && _sectionsToken is { } token)
        {
            _sectionsToken = null;
            _ = LoadSectionsAsync(token, _generation, PagingToken());
        }
    }

    /// <summary>Retires the model: a page of an earlier identity neither loads nor sends anything again.</summary>
    public void CancelInFlight()
    {
        _isRetired = true;
        _generation++;
        CancelPaging();
        _continuation = null;
        _sectionsToken = null;
        _library?.PropertyChanged -= OnLibraryPropertyChanged;
    }

    /// <summary>
    /// A card elsewhere saved or removed this page's item. It counts as the newest intent, so a pending header toggle cannot revert it.
    /// </summary>
    public void LibraryChanged(bool isSaved)
    {
        if (!_isRetired && State is EntityState.Loaded)
        {
            _saveIntent++;
            SetSaved(isSaved);
        }
    }

    /// <summary>Shown at once. The last intent wins, so an older failure never reverts a newer toggle.</summary>
    public void ToggleSaved()
    {
        if (!_isRetired && State is EntityState.Loaded { Content: var content } && SaveId is { } id && _isSignedIn())
        {
            bool isSaved = !content.IsSaved;
            SetSaved(isSaved);
            _ = SaveAsync(id, isSaved, ChangeOf(content.Page, isSaved), ++_saveIntent, _generation);
        }
    }

    /// <summary>The playlist was deleted or removed from the library elsewhere (the sidebar).</summary>
    public void PlaylistRemoved(bool isDeleted)
    {
        if (Kind is not EntityKind.Playlist)
        {
            return;
        }

        if (isDeleted)
        {
            _toasts.DropUndo(this);
            CancelInFlight();
            State = new EntityState.NotAvailable();
        }
        else
        {
            SetSaved(false);
        }
    }

    /// <summary>Shown at once; goes back with a toast on failure. Does nothing for a guest or without a channel id.</summary>
    public void ToggleSubscribed()
    {
        if (!_isRetired
            && State is EntityState.Loaded
            {
                Content: { IsSubscribed: { } isSubscribed, Page: EntityPage.Artist { Value.ChannelId: { } channelId } },
            }
            && _isSignedIn())
        {
            SetSubscribed(!isSubscribed);
            _ = SubscribeAsync(channelId, !isSubscribed, ++_subscribeIntent, _generation);
        }
    }

    /// <summary>
    /// The new row is appended with the <c>setVideoId</c> from the response; a skipped duplicate appends nothing.
    /// An empty response for a song not in the list means the response wasn't understood, so the page reloads.
    /// </summary>
    /// <remarks>"Not in the list" trusts the tracks to be complete, which holds while Suggestions load only after the last page.</remarks>
    public void Add(Track song)
    {
        if (!_isRetired && Kind is EntityKind.Playlist { BrowseId: var browseId } && _isSignedIn())
        {
            _ = AddAsync(browseId, song, _generation);
        }
    }

    /// <summary>
    /// Every track id for Like all: an album has them all, a playlist is paged to the end first. A page that fails
    /// leaves the loaded ones; a rejected session throws, since no rating could go through.
    /// </summary>
    public async Task<RateAllList> AllTrackIdsAsync(CancellationToken cancellationToken = default)
    {
        int captured = _generation;
        bool isComplete = true;
        while (_continuation is { } token)
        {
            try
            {
                Page<Track> page = await _loader.MoreTracks(token, cancellationToken);
                if (!IsCurrent(captured, cancellationToken))
                {
                    break;
                }

                Append(page, token);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                if (!IsCurrent(captured, cancellationToken))
                {
                    break;
                }

                if (ex.GetRemoteFailure() is RemoteFailure.SessionEnded or RemoteFailure.Unauthorized)
                {
                    throw;
                }

                // The scroll's own request may have brought this page in meanwhile.
                if (_continuation == token)
                {
                    isComplete = false;
                    break;
                }
            }
        }

        if (_isRetired || !IsCurrent(captured, cancellationToken) || State is not EntityState.Loaded { Content: var content })
        {
            return new RateAllList([]);
        }

        return content.Page is EntityPage.Album { Value: var album }
            ? new RateAllList([.. album.Tracks.Select(row => row.Track.VideoId)], isComplete)
            : new RateAllList([.. content.Tracks.Select(track => track.VideoId).Where(id => !IsHidden(id))], isComplete);
    }

    // ---- Liked music ----

    public bool IsLikedMusic => Kind is EntityKind.Playlist { BrowseId: Route.LikedMusicBrowseId };

    public bool IsPodcast => Kind is EntityKind.Podcast;

    /// <summary>
    /// What the page shows: <see cref="State"/> without the songs unliked in this session. They stay there, so a song
    /// returns to its place when the like does.
    /// </summary>
    public EntityState VisibleState => IsLikedMusic && State is EntityState.Loaded { Content: var content }
        ? new EntityState.Loaded(content with { Tracks = [.. content.Tracks.Where(track => !IsHidden(track.VideoId))] })
        : State;

    /// <summary>
    /// The server's "117 songs • 7+ hours" minus the hidden rows; <see langword="null"/> when the count in it cannot be read.
    /// </summary>
    public string? SecondSubtitle(PageHeader header)
    {
        ArgumentNullException.ThrowIfNull(header);
        int hidden = State is EntityState.Loaded { Content: var content } ? content.Tracks.Count(track => IsHidden(track.VideoId)) : 0;
        if (header.SecondSubtitle is not { } subtitle || hidden == 0)
        {
            return header.SecondSubtitle;
        }

        string[] parts = subtitle.Split(" • ");
        Match match = SongCount().Match(parts[0]);
        if (!int.TryParse(
            string.Concat(match.Groups[1].Value.Where(char.IsAsciiDigit)), NumberStyles.None, CultureInfo.InvariantCulture, out int count))
        {
            return null;
        }

        int shown = count - hidden;
        parts[0] = _strings.Plural(StringKeys.CountSongs, shown, shown);
        return string.Join(" • ", parts);
    }

    // ---- What the header offers ----

    private EntityPage? Page => (State as EntityState.Loaded)?.Content.Page;

    private string? BarePlaylistId => Kind is EntityKind.Playlist { BrowseId: var browseId } ? PlaylistLink.BareId(browseId) : null;

    /// <summary>The id that Save sends: an album's audio playlist, a playlist's own id.</summary>
    public string? SaveId => Page switch
    {
        EntityPage.Album { Value: var album } => album.AudioPlaylistId?.RawValue,
        EntityPage.Playlist when CanSave => BarePlaylistId,
        EntityPage.Podcast { Value: var podcast } => podcast.PlaylistId?.RawValue,
        _ => null,
    };

    /// <summary>Not for Liked music or an own playlist; an album needs its audio playlist.</summary>
    public bool CanSave => Page switch
    {
        EntityPage.Album { Value: var album } => album.AudioPlaylistId is not null,
        EntityPage.Playlist { Value: var playlist } => !IsLikedMusic && !playlist.IsOwned,
        EntityPage.Podcast { Value: var podcast } => podcast.PlaylistId is not null,
        _ => false,
    };

    public bool CanAddSuggestions => Page is EntityPage.Playlist { Value.IsOwned: true };

    public WatchTarget? PlayTarget => Page switch
    {
        EntityPage.Album { Value: var album } => album.Header.Play,
        EntityPage.Playlist { Value: var playlist } => playlist.Header.Play
            ?? (PlaylistId.TryCreate(BarePlaylistId, out PlaylistId id) ? new WatchTarget(PlaylistId: id) : null),
        EntityPage.Podcast { Value: var podcast } =>
            podcast.Episodes.Items.FirstOrDefault(episode => episode.IsAvailable) is { } first ? new WatchTarget(first.VideoId) : null,
        _ => null,
    };

    public WatchTarget? ShuffleTarget => Page switch
    {
        EntityPage.Album { Value: var album } => album.Header.Shuffle ?? PlayTarget,
        EntityPage.Playlist { Value: var playlist } => playlist.Header.Shuffle ?? PlayTarget,
        EntityPage.Artist { Value: var artist } => artist.Shuffle,
        _ => null,
    };

    /// <summary><see langword="null"/> when the page has no public URL (Liked music, an album without an audio playlist).</summary>
    public Uri? ShareUrl => Kind switch
    {
        EntityKind.Artist { BrowseId: var browseId } => SiteUrl("channel", browseId),
        EntityKind.Album => Page is EntityPage.Album { Value.AudioPlaylistId: { } id } ? PlaylistLink.ListUrl(id.RawValue) : null,
        EntityKind.Playlist { BrowseId: var browseId } => PlaylistLink.ShareUrl(browseId),
        EntityKind.Podcast { BrowseId: var browseId } => SiteUrl("browse", browseId),
        _ => null,
    };

    [GeneratedRegex(@"^([0-9]{1,3}(?:[,. \u00A0\u202F][0-9]{3})+|[0-9]+)[ \u00A0]\p{L}+$")]
    private static partial Regex SongCount();

    private static Uri SiteUrl(string path, string id) => new($"https://music.youtube.com/{path}/{Uri.EscapeDataString(id)}");

    private static EquatableList<Shelf> Without(EquatableList<Shelf> shelves, VideoId videoId) =>
        [.. shelves.Select(shelf => shelf with
        {
            Items = [.. shelf.Items.Where(item => item is not MusicItem.TrackItem { Value: var song } || song.VideoId != videoId)],
        })];

    private static BrowsePaging PagingOf(string? continuation) => continuation is null ? BrowsePaging.Done : BrowsePaging.Idle;

    private bool IsCurrent(int captured, CancellationToken cancellationToken) =>
        _generation == captured && !cancellationToken.IsCancellationRequested;

    private async Task<EntityContent> FetchAsync(CancellationToken cancellationToken)
    {
        switch (Kind)
        {
            case EntityKind.Album { Target: var target }:
                AlbumPage album = await _loader.Album(target, cancellationToken);
                return new EntityContent(new EntityPage.Album(album), [], [], BrowsePaging.Done, [], album.Header.IsSaved, null);
            case EntityKind.Artist { BrowseId: var browseId }:
                ArtistPage artist = await _loader.Artist(browseId, cancellationToken);
                return new EntityContent(new EntityPage.Artist(artist), [], [], BrowsePaging.Done, [], false, artist.IsSubscribed);
            case EntityKind.Playlist { BrowseId: var browseId }:
                PlaylistPage playlist = await _loader.Playlist(browseId, cancellationToken);
                return new EntityContent(
                    new EntityPage.Playlist(playlist), playlist.Tracks.Items, [], PagingOf(playlist.Tracks.Continuation), [],
                    playlist.Header.IsSaved, null);
            case EntityKind.Podcast { BrowseId: var browseId }:
                PodcastPage podcast = await _loader.Podcast(browseId, cancellationToken);
                return new EntityContent(
                    new EntityPage.Podcast(podcast), [], podcast.Episodes.Items, PagingOf(podcast.Episodes.Continuation), [],
                    podcast.Header.IsSaved, null);
            default:
                throw new InvalidOperationException();
        }
    }

    private void Prime(EntityContent content)
    {
        _seen.Clear();
        _continuation = null;
        _sectionsToken = null;
        switch (content.Page)
        {
            case EntityPage.Playlist { Value: var playlist }:
                _continuation = playlist.Tracks.Continuation;
                _sectionsToken = playlist.SectionsContinuation;
                _seen.UnionWith(content.Tracks.Select(track => track.RowKey()));
                break;
            case EntityPage.Podcast { Value: var podcast }:
                _continuation = podcast.Episodes.Continuation;
                _seen.UnionWith(content.Episodes.Select(episode => episode.VideoId.RawValue));
                break;
        }
    }

    private async Task LoadMoreAsync(string token, int captured, CancellationToken cancellationToken)
    {
        try
        {
            if (Kind is EntityKind.Podcast)
            {
                Page<Episode> page = await _loader.MoreEpisodes(token, cancellationToken);
                if (IsCurrent(captured, cancellationToken))
                {
                    AppendEpisodes(page, token);
                }
            }
            else
            {
                Page<Track> page = await _loader.MoreTracks(token, cancellationToken);
                if (IsCurrent(captured, cancellationToken))
                {
                    Append(page, token);
                }
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (IsCurrent(captured, cancellationToken) && _continuation == token)
            {
                SetPaging(BrowsePaging.Failed);
            }
        }
    }

    private async Task LoadSectionsAsync(string token, int captured, CancellationToken cancellationToken)
    {
        try
        {
            Page<Shelf> page = await _loader.Sections(token, cancellationToken);
            if (IsCurrent(captured, cancellationToken))
            {
                Update(content => content with { Sections = page.Items });
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The page is complete without them.
        }
    }

    // The set of seen rows also catches the guest continuation that silently returns page 1 again.
    private void Append(Page<Track> page, string requestedWith)
    {
        // LoadMore and AllTrackIdsAsync can ask for the same page; the late copy would read as the end of the list.
        if (_continuation != requestedWith)
        {
            return;
        }

        List<Track> fresh = [.. page.Items.Where(track => _seen.Add(track.RowKey()))];
        _continuation = Next(page, fresh.Count, requestedWith);
        Update(content => content with { Tracks = [.. content.Tracks, .. fresh], Paging = PagingOf(_continuation) });
        ContinueLoadingAll();
    }

    private void AppendEpisodes(Page<Episode> page, string requestedWith)
    {
        List<Episode> fresh = [.. page.Items.Where(episode => _seen.Add(episode.VideoId.RawValue))];
        _continuation = Next(page, fresh.Count, requestedWith);
        Update(content => content with { Episodes = [.. content.Episodes, .. fresh], Paging = PagingOf(_continuation) });
    }

    private static string? Next<T>(Page<T> page, int fresh, string requestedWith) =>
        fresh == 0 || page.Continuation == requestedWith ? null : page.Continuation;

    private void ContinueLoadingAll()
    {
        if (LoadsAll)
        {
            LoadMore();
        }
    }

    private async Task SaveAsync(string id, bool isSaved, LibraryChange? change, int intent, int captured)
    {
        try
        {
            await _loader.Save(id, isSaved);
            if (_generation == captured && _saveIntent == intent && change is not null)
            {
                _onLibraryChange(change);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (_generation == captured && _saveIntent == intent)
            {
                SetSaved(!isSaved);
                _toasts.ShowFailure(_strings.GetString(StringKeys.CouldntUpdateYourLibrary), ex);
            }
        }
    }

    private async Task SubscribeAsync(ChannelId channelId, bool isSubscribed, int intent, int captured)
    {
        try
        {
            await _loader.Subscribe(channelId, isSubscribed);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (_generation == captured && _subscribeIntent == intent)
            {
                SetSubscribed(!isSubscribed);
                _toasts.ShowFailure(_strings.GetString(StringKeys.CouldntUpdateTheSubscription), ex);
            }
        }
    }

    private async Task AddAsync(string browseId, Track song, int captured)
    {
        try
        {
            IReadOnlyList<AddedPlaylistRow> added = await _loader.Edit(browseId, [new PlaylistEdit.Add(song.VideoId)]);
            if (_generation != captured)
            {
                return;
            }

            bool needsReload = false;
            Update(content =>
            {
                EquatableList<Track> tracks = content.Tracks;
                if (added.FirstOrDefault(row => row.VideoId == song.VideoId) is { } row)
                {
                    Track newSong = song.WithPlaylistSetVideoId(row.SetVideoId);
                    if (_seen.Add(newSong.RowKey()))
                    {
                        tracks = [.. tracks, newSong];
                    }
                }
                else
                {
                    needsReload = !tracks.Any(track => track.VideoId == song.VideoId);
                }

                return content with { Tracks = tracks, Sections = Without(content.Sections, song.VideoId) };
            });
            _toasts.Show(_strings.GetString(StringKeys.AddedToPlaylist));
            if (needsReload)
            {
                Retry();
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (_generation == captured)
            {
                _toasts.ShowFailure(_strings.GetString(StringKeys.CouldntAddToThePlaylist), ex);
            }
        }
    }

    private LibraryChange? ChangeOf(EntityPage page, bool isSaved) => (Kind, page) switch
    {
        (EntityKind.Album { Target: var target }, _) => new LibraryChange.Album(target.BrowseId, isSaved),
        (EntityKind.Podcast, _) => new LibraryChange.Podcast(),
        (EntityKind.Playlist { BrowseId: var browseId }, EntityPage.Playlist { Value.Header: var header }) =>
            new LibraryChange.Playlist(new Playlist(browseId, header.Title, ThumbnailUrl: header.ThumbnailUrl), isSaved),
        _ => null,
    };

    private bool IsHidden(VideoId videoId) =>
        IsLikedMusic && _library is not null && _library.RowRatings.TryGetValue(videoId, out Rating rating) && rating != Rating.Like;

    private void OnLibraryPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LibraryService.RowRatings))
        {
            OnPropertyChanged(nameof(VisibleState));
        }
    }

    private void OnRated(RatingChange change)
    {
        if (!_isRetired
            && IsOnScreen
            && change.Previous is null or Rating.Like
            && State is EntityState.Loaded { Content: var content }
            && content.Tracks.Any(track => track.VideoId == change.VideoId)
            && IsHidden(change.VideoId)
            && _library!.RowRatings[change.VideoId] == change.Rating)
        {
            _toasts.Show(
                _strings.GetString(StringKeys.RemovedFromLikedMusic),
                _strings.GetString(StringKeys.RemoveFromLikedMusic),
                this,
                RateStep(change.VideoId, Rating.Like, change.Rating));
        }
    }

    // Silent: an announced redo would add a second entry and wipe the redo stack.
    private UndoStep RateStep(VideoId videoId, Rating rating, Rating inverse) => new(() =>
    {
        if (_isRetired || !_isSignedIn() || _library is null)
        {
            return null;
        }

        _library.Rate(videoId, rating, announces: false);
        return RateStep(videoId, inverse, rating);
    });

    private void SetPaging(BrowsePaging paging) => Update(content => content with { Paging = paging });

    private void SetSaved(bool isSaved) => Update(content => content with { IsSaved = isSaved });

    private void SetSubscribed(bool isSubscribed) => Update(content => content with { IsSubscribed = isSubscribed });

    private void Update(Func<EntityContent, EntityContent> change)
    {
        if (State is EntityState.Loaded { Content: var content })
        {
            State = new EntityState.Loaded(change(content));
        }
    }

    private CancellationToken PagingToken() => (_paging ??= new CancellationTokenSource()).Token;

    private void CancelPaging()
    {
        _paging?.Cancel();
        _paging?.Dispose();
        _paging = null;
    }
}
