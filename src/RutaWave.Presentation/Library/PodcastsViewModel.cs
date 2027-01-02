using CommunityToolkit.Mvvm.ComponentModel;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Browse;
using RutaWave.Presentation.Navigation;

namespace RutaWave.Presentation.Library;

/// <summary>
/// The Podcasts page: saved shows, Episodes for Later and subscribed channels. Port of the macOS <c>PodcastsModel</c>; used on the
/// UI thread. One section that fails never blanks the others.
/// </summary>
public sealed class PodcastsViewModel : ObservableObject
{
    private readonly Feed<Podcast> _shows;
    private readonly Feed<Episode> _episodes;
    private readonly Feed<Artist> _channels;
    private int _attempt;
    private int? _loadedAttempt;
    private bool _lastLoadFailed;
    private bool _isRetired;

    public PodcastsViewModel(LibraryLoader loader)
    {
        ArgumentNullException.ThrowIfNull(loader);
        _shows = new Feed<Podcast>(
            show => show.BrowseId,
            async cancellationToken => PodcastsIn((await loader.Page(BrowseRouting.LibraryPodcasts, cancellationToken)).Items),
            async (token, cancellationToken) => PodcastsIn(await loader.More(token, cancellationToken)),
            () => OnPropertyChanged(nameof(Shows)));
        _episodes = new Feed<Episode>(
            episode => episode.VideoId.RawValue,
            async cancellationToken =>
            {
                try
                {
                    return Batch<Episode>.Of(await loader.EpisodesForLater(cancellationToken));
                }
                catch (Exception ex) when (ex.GetRemoteFailure() == RemoteFailure.NotAvailable)
                {
                    // The account has never saved an episode, so the list does not exist yet.
                    return new Batch<Episode>([], 0, null);
                }
            },
            async (token, cancellationToken) => Batch<Episode>.Of(await loader.MoreEpisodesForLater(token, cancellationToken)),
            () => OnPropertyChanged(nameof(Episodes)));
        _channels = new Feed<Artist>(
            channel => channel.BrowseId,
            async cancellationToken => Batch<Artist>.Of(await loader.PodcastChannels(cancellationToken)),
            async (token, cancellationToken) => Batch<Artist>.Of(await loader.MorePodcastChannels(token, cancellationToken)),
            () => OnPropertyChanged(nameof(Channels)));
    }

    public PodcastsSection<Podcast> Shows => _shows.Section;

    public PodcastsSection<Episode> Episodes => _episodes.Section;

    public PodcastsSection<Artist> Channels => _channels.Section;

    public bool AllFailed => _shows.HasFailed && _episodes.HasFailed && _channels.HasFailed;

    /// <summary>A new key asks the page for another load.</summary>
    public int LoadKey => _attempt;

    /// <summary>Loads the three sections together unless they already are; never throws.</summary>
    /// <param name="notBefore">Holds the answer back until the push animation is over.</param>
    public async Task LoadAsync(Task? notBefore = null, CancellationToken cancellationToken = default)
    {
        int key = _attempt;
        if (_isRetired || _loadedAttempt == key)
        {
            return;
        }

        _shows.ShowLoading();
        _episodes.ShowLoading();
        _channels.ShowLoading();
        Task<Batch<Podcast>?> shows = _shows.FetchAsync(cancellationToken);
        Task<Batch<Episode>?> episodes = _episodes.FetchAsync(cancellationToken);
        Task<Batch<Artist>?> channels = _channels.FetchAsync(cancellationToken);
        await Task.WhenAll(shows, episodes, channels);
        if (notBefore is not null)
        {
            await notBefore;
        }

        if (_isRetired || cancellationToken.IsCancellationRequested)
        {
            return;
        }

        // Before the sections, so that whoever follows them can ask for the next pages.
        _loadedAttempt = key;
        bool areShowsFresh = _shows.Settle(await shows);
        bool areEpisodesFresh = _episodes.Settle(await episodes);
        bool areChannelsFresh = _channels.Settle(await channels);
        _lastLoadFailed = !(areShowsFresh && areEpisodesFresh && areChannelsFresh);
    }

    public void Retry()
    {
        _attempt++;
        OnPropertyChanged(nameof(LoadKey));
    }

    /// <summary>Reloads whatever is loaded while the content stays on screen.</summary>
    public void Invalidate() => Retry();

    /// <summary>Called when the network comes back: reloads a failed section, or lets a failed footer try again.</summary>
    public void ReloadIfFailed()
    {
        bool hasFailedFooter = _shows.ReleaseFooter() | _episodes.ReleaseFooter() | _channels.ReleaseFooter();
        if (_lastLoadFailed)
        {
            Retry();
        }
        else if (hasFailedFooter)
        {
            LoadMoreShows();
            LoadMoreEpisodes();
            LoadMoreChannels();
        }
    }

    public void LoadMoreShows() => _shows.LoadMore();

    public void LoadMoreEpisodes() => _episodes.LoadMore();

    public void LoadMoreChannels() => _channels.LoadMore();

    public void RetryMoreShows() => _shows.RetryMore();

    public void RetryMoreEpisodes() => _episodes.RetryMore();

    public void RetryMoreChannels() => _channels.RetryMore();

    /// <summary>Retires the model: a page of an earlier identity loads nothing again.</summary>
    public void CancelInFlight()
    {
        _isRetired = true;
        _shows.Retire();
        _episodes.Retire();
        _channels.Retire();
    }

    /// <summary>The server mixes playlists into the shows; the raw count still tells an empty page from a filtered one.</summary>
    private static Batch<Podcast> PodcastsIn(Page<MusicItem> page) =>
        new([.. page.Items.OfType<MusicItem.PodcastItem>().Select(item => item.Value)], page.Items.Count, page.Continuation);

    private sealed record Batch<T>(EquatableList<T> Items, int RawCount, string? Continuation)
    {
        public static Batch<T> Of(Page<T> page) => new(page.Items, page.Items.Count, page.Continuation);
    }

    private sealed class Feed<T>(
        Func<T, string> key,
        Func<CancellationToken, Task<Batch<T>>> first,
        Func<string, CancellationToken, Task<Batch<T>>> more,
        Action changed)
    {
        private readonly HashSet<string> _seen = [];
        private readonly HashSet<string> _requested = [];
        private string? _continuation;
        private CancellationTokenSource? _paging;
        private bool _isRetired;

        public PodcastsSection<T> Section { get; private set; } = new PodcastsSection<T>.Loading();

        public bool HasFailed => Section is PodcastsSection<T>.Failed;

        public void ShowLoading()
        {
            if (HasFailed)
            {
                Set(new PodcastsSection<T>.Loading());
            }
        }

        /// <returns><see langword="null"/> when the request failed.</returns>
        public async Task<Batch<T>?> FetchAsync(CancellationToken cancellationToken)
        {
            try
            {
                return await first(cancellationToken);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                return null;
            }
        }

        /// <summary>Shows the answer; after a failure the section keeps what it has.</summary>
        /// <returns>Whether the answer came.</returns>
        public bool Settle(Batch<T>? batch)
        {
            CancelPaging();
            if (batch is null)
            {
                if (Section is not PodcastsSection<T>.Loaded loaded)
                {
                    Set(new PodcastsSection<T>.Failed());
                }
                else if (loaded.Paging == BrowsePaging.Loading)
                {
                    // Its request has just been cancelled.
                    SetPaging(BrowsePaging.Idle);
                }

                return false;
            }

            _seen.Clear();
            _requested.Clear();
            _continuation = batch.Continuation;
            Set(new PodcastsSection<T>.Loaded(Fresh(batch.Items), batch.Continuation is null ? BrowsePaging.Done : BrowsePaging.Idle));
            return true;
        }

        public void LoadMore()
        {
            if (!_isRetired && Section is PodcastsSection<T>.Loaded { Paging: BrowsePaging.Idle } && _continuation is { } token)
            {
                SetPaging(BrowsePaging.Loading);
                _ = LoadMoreAsync(token, (_paging ??= new CancellationTokenSource()).Token);
            }
        }

        public void RetryMore()
        {
            _ = ReleaseFooter();
            LoadMore();
        }

        /// <returns>Whether the last page had failed.</returns>
        public bool ReleaseFooter()
        {
            if (Section is not PodcastsSection<T>.Loaded { Paging: BrowsePaging.Failed })
            {
                return false;
            }

            SetPaging(BrowsePaging.Idle);
            return true;
        }

        public void Retire()
        {
            _isRetired = true;
            CancelPaging();
        }

        private async Task LoadMoreAsync(string token, CancellationToken cancellationToken)
        {
            try
            {
                Batch<T> batch = await more(token, cancellationToken);
                if (!cancellationToken.IsCancellationRequested)
                {
                    Append(batch, token);
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                if (!cancellationToken.IsCancellationRequested)
                {
                    SetPaging(BrowsePaging.Failed);
                }
            }
        }

        /// <summary>Ends on an empty raw page or a token already requested in this walk; a page of known items does not end it.</summary>
        private void Append(Batch<T> batch, string token)
        {
            _ = _requested.Add(token);
            bool isFinished = batch.RawCount == 0 || batch.Continuation is null || _requested.Contains(batch.Continuation);
            _continuation = isFinished ? null : batch.Continuation;
            if (Section is PodcastsSection<T>.Loaded { Items: var items })
            {
                Set(new PodcastsSection<T>.Loaded(
                    [.. items, .. Fresh(batch.Items)], isFinished ? BrowsePaging.Done : BrowsePaging.Idle));
            }
        }

        private EquatableList<T> Fresh(EquatableList<T> items) => [.. items.Where(item => _seen.Add(key(item)))];

        private void SetPaging(BrowsePaging paging)
        {
            if (Section is PodcastsSection<T>.Loaded loaded)
            {
                Set(loaded with { Paging = paging });
            }
        }

        private void Set(PodcastsSection<T> section)
        {
            Section = section;
            changed();
        }

        private void CancelPaging()
        {
            _paging?.Cancel();
            _paging?.Dispose();
            _paging = null;
        }
    }
}
