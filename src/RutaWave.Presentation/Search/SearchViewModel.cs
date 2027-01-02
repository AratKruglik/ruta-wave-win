using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Mvvm.ComponentModel;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Browse;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.Shell;

namespace RutaWave.Presentation.Search;

/// <summary>The results of one query with one filter. Port of the macOS <c>SearchModel</c>; used on the UI thread.</summary>
/// <param name="chips">Of another filter of the same query, so the chip row is there from the start.</param>
[SuppressMessage("Reliability", "CA1001", Justification = "The store drops models without an owner to dispose them; the source is disposed when its request is over.")]
public sealed class SearchViewModel(
    string query, string? filter, EquatableList<Chip> chips, SearchLoader loader, ToastCenter toasts, IStrings strings, Func<bool> isSignedIn)
    : ObservableObject
{
    private bool _isReady = true;
    private int _attempt;
    private bool _lastLoadFailed;
    private int _generation;
    private int _subscribeIntent;
    private SearchLoadKey? _loadedKey;
    private string? _continuation;
    private CancellationTokenSource? _more;

    public string Query { get; } = query;

    public string? Filter { get; } = filter;

    public SearchState State
    {
        get;
        private set => SetProperty(ref field, value);
    } = new SearchState.Loading();

    /// <summary>The server's filters, kept while loading so the chip row does not jump.</summary>
    public EquatableList<Chip> Chips { get; private set; } = chips;

    /// <summary>A guest searches only after the guest visitor is connected, so a page and its continuation share one visitor.</summary>
    public bool IsReady
    {
        get => _isReady;
        set
        {
            if (SetProperty(ref _isReady, value))
            {
                OnPropertyChanged(nameof(LoadKey));
            }
        }
    }

    /// <summary>The page calls <see cref="LoadAsync"/> when it is shown and whenever this changes, and cancels the call before.</summary>
    public SearchLoadKey LoadKey => new(Query, Filter, _attempt, IsReady);

    /// <summary>While loading the route decides; once loaded, the response.</summary>
    public bool IsAllSelected => State is SearchState.Loaded { Content: var content } ? !content.IsFiltered : Filter is null;

    public bool IsChipSelected(Chip chip)
    {
        ArgumentNullException.ThrowIfNull(chip);
        return State is SearchState.Loaded ? chip.IsSelected : chip.SearchParams == Filter;
    }

    /// <summary>"All" and the server's filters as the row shows them; none until the filters are known.</summary>
    public EquatableList<Chip> ChipItems() => Chips.Count == 0
        ? []
        :
        [
            new Chip(strings.GetString(StringKeys.All), IsSelected: IsAllSelected),
            .. Chips.Select(chip => chip with { IsSelected = IsChipSelected(chip) }),
        ];

    /// <summary>A filter swaps the page. Going to the filter the page came from goes back instead of stacking a third one.</summary>
    public void SelectChip(Chip chip, NavigationModel navigation)
    {
        ArgumentNullException.ThrowIfNull(chip);
        ArgumentNullException.ThrowIfNull(navigation);
        Route route = new Route.Search(Query, chip.IsSelected ? null : chip.SearchParams);
        EquatableList<Route> path = navigation.PathFor(navigation.Selection);
        if (path.Count >= 2 && path[path.Count - 2] == route)
        {
            navigation.SetPath([.. path.Take(path.Count - 1)], navigation.Selection);
        }
        else
        {
            navigation.ReplaceLast(route);
        }
    }

    /// <summary>Loads the results unless it already has; never throws.</summary>
    /// <param name="notBefore">Holds the answer back until the push animation is over.</param>
    public async Task LoadAsync(Task? notBefore = null, CancellationToken cancellationToken = default)
    {
        SearchLoadKey key = LoadKey;
        if (!key.IsReady || _loadedKey == key)
        {
            return;
        }

        int captured = _generation;
        if (State is not SearchState.Loaded)
        {
            State = new SearchState.Loading();
        }

        try
        {
            SearchResults results = await loader.Search(Query, Filter, cancellationToken);
            if (notBefore is not null)
            {
                await notBefore;
            }

            if (cancellationToken.IsCancellationRequested || _generation != captured)
            {
                return;
            }

            Apply(results);
            _loadedKey = key;
            _lastLoadFailed = false;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (cancellationToken.IsCancellationRequested || _generation != captured)
            {
                return;
            }

            if (State is SearchState.Loaded)
            {
                _lastLoadFailed = true;
            }
            else
            {
                State = new SearchState.Failed();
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
        if (State is SearchState.Failed || _lastLoadFailed)
        {
            Retry();
        }
        else if (State is SearchState.Loaded { Content.Paging: BrowsePaging.Failed })
        {
            SetPaging(BrowsePaging.Idle);
        }
    }

    public void LoadMore()
    {
        if (State is SearchState.Loaded { Content.Paging: BrowsePaging.Idle } && _continuation is { } token)
        {
            SetPaging(BrowsePaging.Loading);
            _more = new CancellationTokenSource();
            _ = LoadMoreAsync(token, _generation, _more.Token);
        }
    }

    public void RetryMore()
    {
        SetPaging(BrowsePaging.Idle);
        LoadMore();
    }

    public void CancelInFlight()
    {
        _generation++;
        CancelMore();
        _continuation = null;
    }

    /// <summary>Shown at once; goes back with a toast on failure. Does nothing for a guest or without a channel id.</summary>
    public void ToggleTopResultSubscribed()
    {
        if (State is SearchState.Loaded { Content: { IsTopResultSubscribed: { } isSubscribed, TopResult: MusicItem.ArtistItem { Value.ChannelId: { } channelId } } }
            && isSignedIn())
        {
            SetSubscribed(!isSubscribed);
            _ = SubscribeAsync(channelId, !isSubscribed, ++_subscribeIntent, _generation);
        }
    }

    private async Task SubscribeAsync(ChannelId channelId, bool isSubscribed, int intent, int captured)
    {
        try
        {
            await loader.Subscribe(channelId, isSubscribed);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (_generation == captured && _subscribeIntent == intent)
            {
                SetSubscribed(!isSubscribed);
                toasts.ShowFailure(strings.GetString(StringKeys.CouldntUpdateTheSubscription), ex);
            }
        }
    }

    private async Task LoadMoreAsync(string token, int captured, CancellationToken cancellationToken)
    {
        try
        {
            Page<MusicItem> page = await loader.More(token, cancellationToken);
            if (!cancellationToken.IsCancellationRequested && _generation == captured)
            {
                Append(page, token);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!cancellationToken.IsCancellationRequested && _generation == captured)
            {
                SetPaging(BrowsePaging.Failed);
            }
        }
    }

    private void Apply(SearchResults results)
    {
        CancelMore();
        // A fresh response is the truth; a late failure must not revert it.
        _subscribeIntent++;
        Chips = results.Chips;
        bool isFiltered = results.Chips.Any(chip => chip.IsSelected);
        _continuation = isFiltered ? results.Items.Continuation : null;
        State = results.TopResult is null && results.Items.Items.Count == 0
            ? new SearchState.Empty()
            : new SearchState.Loaded(new SearchContent(
                results.TopResult,
                results.Items.Items,
                isFiltered ? [] : SearchSections.Of(results.Items.Items, results.Chips),
                results.Correction,
                isFiltered,
                _continuation is null ? BrowsePaging.Done : BrowsePaging.Idle,
                results.TopResult is MusicItem.ArtistItem { Value: { ChannelId: not null } artist } ? artist.IsSubscribed : null));
    }

    private void Append(Page<MusicItem> page, string requestedWith)
    {
        if (State is not SearchState.Loaded { Content: var content })
        {
            return;
        }

        HashSet<MusicItem> shown = [.. content.Items];
        List<MusicItem> fresh = [.. page.Items.Where(item => !shown.Contains(item))];
        bool isFinished = fresh.Count == 0 || page.Continuation is null || page.Continuation == requestedWith;
        _continuation = isFinished ? null : page.Continuation;
        State = new SearchState.Loaded(content with
        {
            Items = [.. content.Items, .. fresh],
            Paging = isFinished ? BrowsePaging.Done : BrowsePaging.Idle,
        });
    }

    private void SetSubscribed(bool value)
    {
        if (State is SearchState.Loaded { Content: var content })
        {
            State = new SearchState.Loaded(content with { IsTopResultSubscribed = value });
        }
    }

    private void SetPaging(BrowsePaging paging)
    {
        if (State is SearchState.Loaded { Content: var content })
        {
            State = new SearchState.Loaded(content with { Paging = paging });
        }
    }

    private void CancelMore()
    {
        _more?.Cancel();
        _more?.Dispose();
        _more = null;
    }
}
