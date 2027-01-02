using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using RutaWave.AppSettings;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Presentation.Browse;

/// <summary>A page of shelves. Port of the macOS <c>BrowseModel</c>; used on the UI thread.</summary>
[SuppressMessage("Reliability", "CA1001", Justification = "The store drops models without an owner to dispose them; the source is disposed when its request is over.")]
public sealed class BrowseViewModel(BrowseSource source, BrowseLoader loader, Preferences preferences) : ObservableObject
{
    private BrowseSource _source = source;
    private bool _isReady = true;
    private int _attempt;
    private bool _lastLoadFailed;
    private int _generation;
    private BrowseLoadKey? _loadedKey;
    private string? _continuation;
    private CancellationTokenSource? _more;

    public BrowseState State
    {
        get;
        private set => SetProperty(ref field, value);
    } = new BrowseState.Loading();

    public BrowseSource Source
    {
        get => _source;
        private set
        {
            if (SetProperty(ref _source, value))
            {
                OnPropertyChanged(nameof(LoadKey));
            }
        }
    }

    /// <summary>A guest browses only after the guest visitor is connected, so a page and its continuation share one visitor.</summary>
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
    public BrowseLoadKey LoadKey => new(Source, _attempt, IsReady);

    public static string? CurrentRegion => RegionInfo.CurrentRegion.TwoLetterISORegionName is { Length: 2 } code ? code : null;

    /// <summary>An explicit pick wins; otherwise <paramref name="region"/>, the system's, which is never stored.</summary>
    public static BrowseSource ChartsSource(Preferences preferences, string? region) =>
        new BrowseSource.Charts(preferences.ChartCountry ?? region);

    /// <summary>Loads the page unless it already has; never throws.</summary>
    /// <param name="notBefore">Holds the answer back until the push animation is over: building the page mid-slide drops frames.</param>
    public async Task LoadAsync(Task? notBefore = null, CancellationToken cancellationToken = default)
    {
        BrowseLoadKey key = LoadKey;
        if (!key.IsReady || _loadedKey == key)
        {
            return;
        }

        int captured = _generation;
        if (State is not BrowseState.Loaded)
        {
            State = new BrowseState.Loading();
        }

        try
        {
            ChartsPage page = await FetchAsync(cancellationToken);
            if (notBefore is not null)
            {
                await notBefore;
            }

            if (cancellationToken.IsCancellationRequested || _generation != captured)
            {
                return;
            }

            Apply(page);
            _loadedKey = key;
            _lastLoadFailed = false;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (cancellationToken.IsCancellationRequested || _generation != captured)
            {
                return;
            }

            if (State is BrowseState.Loaded)
            {
                _lastLoadFailed = true;
            }
            else
            {
                State = new BrowseState.Failed();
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
        if (State is BrowseState.Failed || _lastLoadFailed)
        {
            Retry();
        }
        else if (State is BrowseState.Loaded { Content.Paging: BrowsePaging.Failed })
        {
            SetPaging(BrowsePaging.Idle);
        }
    }

    public void LoadMore()
    {
        if (State is BrowseState.Loaded { Content.Paging: BrowsePaging.Idle } && _continuation is { } token)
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

    public void SelectChip(Chip chip)
    {
        ArgumentNullException.ThrowIfNull(chip);
        if (Source is BrowseSource.Home && chip.Target is { } target)
        {
            Invalidate();
            // First, so that whoever follows LoadKey does not find the old page still loaded.
            State = new BrowseState.Loading();
            Source = new BrowseSource.Home(chip.IsSelected ? null : target.Params);
        }
    }

    public void SelectCountry(string code)
    {
        if (Source is BrowseSource.Charts)
        {
            preferences.ChartCountry = code;
            Invalidate();
            Source = new BrowseSource.Charts(code);
        }
    }

    public void CancelInFlight() => Invalidate();

    /// <summary>A rejected country is tried once more without it; the stored pick is left alone.</summary>
    private async Task<ChartsPage> FetchAsync(CancellationToken cancellationToken)
    {
        BrowseSource requested = Source;
        try
        {
            return await loader.Page(requested, cancellationToken);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException
            && !cancellationToken.IsCancellationRequested && requested is BrowseSource.Charts { Country: not null })
        {
            return await loader.Page(new BrowseSource.Charts(null), cancellationToken);
        }
    }

    private async Task LoadMoreAsync(string token, int captured, CancellationToken cancellationToken)
    {
        try
        {
            Page<Shelf> page = await loader.More(token, cancellationToken);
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

    private void Apply(ChartsPage page)
    {
        CancelMore();
        EquatableList<Shelf> shelves = page.Page.Shelves.Items;
        _continuation = page.Page.Shelves.Continuation;
        State = shelves.Count == 0
            ? new BrowseState.Empty()
            : new BrowseState.Loaded(new BrowseContent(
                page.Page.Title,
                page.Page.Chips,
                shelves,
                page.Countries,
                page.SelectedCountry,
                _continuation is null ? BrowsePaging.Done : BrowsePaging.Idle));
    }

    private void Append(Page<Shelf> page, string requestedWith)
    {
        if (State is not BrowseState.Loaded { Content: var content })
        {
            return;
        }

        List<Shelf> fresh = [.. page.Items.Where(shelf => !content.Shelves.Contains(shelf))];
        bool isFinished = fresh.Count == 0 || page.Continuation is null || page.Continuation == requestedWith;
        _continuation = isFinished ? null : page.Continuation;
        State = new BrowseState.Loaded(content with
        {
            Shelves = [.. content.Shelves, .. fresh],
            Paging = isFinished ? BrowsePaging.Done : BrowsePaging.Idle,
        });
    }

    private void SetPaging(BrowsePaging paging)
    {
        if (State is BrowseState.Loaded { Content: var content })
        {
            State = new BrowseState.Loaded(content with { Paging = paging });
        }
    }

    /// <summary>Answers already on their way carry the old generation and are dropped.</summary>
    private void Invalidate()
    {
        _generation++;
        CancelMore();
        _continuation = null;
    }

    private void CancelMore()
    {
        _more?.Cancel();
        _more?.Dispose();
        _more = null;
    }
}
