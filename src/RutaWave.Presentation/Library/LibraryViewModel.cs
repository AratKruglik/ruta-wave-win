using CommunityToolkit.Mvvm.ComponentModel;
using RutaWave.AppSettings;
using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Browse;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;

namespace RutaWave.Presentation.Library;

/// <summary>The sections of the Library page. Port of the macOS <c>LibraryModel</c>; used on the UI thread.</summary>
public sealed class LibraryViewModel(LibraryLoader loader, Preferences preferences, IStrings strings) : ObservableObject
{
    public const string LocalAscending = "local.az";
    public const string LocalDescending = "local.za";

    private readonly HashSet<string> _seen = [];
    private readonly Dictionary<string, CachedSection> _cache = [];
    private EquatableList<Chip> _sectionChips = [];
    private EquatableList<LibrarySort> _serverSorts = [];
    private List<MusicItem> _rawItems = [];
    private string? _requestedSection;
    private string? _requestedSort;
    private string? _appliedSort;
    private string? _continuation;
    private LibraryLoadKey? _loadedKey;
    private int _attempt;
    private int _generation;
    private bool _lastLoadFailed;
    private bool _isRetired;
    private CancellationTokenSource? _paging;

    public static string DefaultSection { get; } = BrowseTarget.LikedPlaylists.BrowseId;

    public LibraryState State
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                CollectCovers();
            }
        }
    } = new LibraryState.Loading();

    /// <summary>
    /// The covers seen so far, for the sidebar, whose own answer has none. Kept apart from <see cref="State"/>, which empties
    /// during a new sort; a new account gets a new model.
    /// </summary>
    public IReadOnlyDictionary<string, Uri> PlaylistCovers
    {
        get;
        private set => SetProperty(ref field, value);
    } = new Dictionary<string, Uri>();

    public EquatableList<LibrarySortOption> SortOptions
    {
        get;
        private set => SetProperty(ref field, value);
    } = [];

    /// <summary>The browse id of the section shown.</summary>
    public string Section
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(Sections));
            }
        }
    } = DefaultSection;

    /// <summary>Kept across loads so that the switcher never jumps.</summary>
    public EquatableList<Chip> Sections =>
        [.. _sectionChips.Select(chip => new Chip(chip.Title, chip.Target, IsSelected: chip.Target?.BrowseId == Section))];

    /// <summary>While a filter has text the list pages to its end, one page at a time.</summary>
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

    /// <summary>A new key asks the page for another load.</summary>
    public LibraryLoadKey LoadKey => new(_requestedSection, _requestedSort, _attempt);

    public static LibrarySectionKind KindOf(string browseId) =>
        browseId == BrowseTarget.LikedSongs.BrowseId ? LibrarySectionKind.Songs
        : browseId == BrowseTarget.LikedAlbums.BrowseId ? LibrarySectionKind.Albums
        : browseId == BrowseTarget.LibraryArtists.BrowseId || browseId == BrowseTarget.LibrarySubscriptions.BrowseId ? LibrarySectionKind.Artists
        : LibrarySectionKind.Playlists;

    /// <summary>Known sections carry the app's own wording, which matches the sidebar; others keep the server's.</summary>
    public string TitleOf(Chip chip)
    {
        ArgumentNullException.ThrowIfNull(chip);
        string? id = chip.Target?.BrowseId;
        string? key = id == BrowseTarget.LikedPlaylists.BrowseId ? StringKeys.Playlists
            : id == BrowseTarget.LikedSongs.BrowseId ? StringKeys.Songs
            : id == BrowseTarget.LikedAlbums.BrowseId ? StringKeys.Albums
            : id == BrowseTarget.LibraryArtists.BrowseId ? StringKeys.Artists
            : id == BrowseTarget.LibrarySubscriptions.BrowseId ? StringKeys.Subscriptions
            : null;
        return key is null ? chip.Title : strings.GetString(key);
    }

    // ---- Loading ----

    /// <summary>Loads the section unless it already has; never throws.</summary>
    /// <param name="notBefore">Holds the answer back until the push animation is over.</param>
    public async Task LoadAsync(Task? notBefore = null, CancellationToken cancellationToken = default)
    {
        LibraryLoadKey key = LoadKey;
        if (_isRetired || _loadedKey == key)
        {
            return;
        }

        int captured = _generation;
        if (State is not LibraryState.Loaded)
        {
            State = new LibraryState.Loading();
        }

        try
        {
            Fetched fetched = await FetchFirstPageAsync(cancellationToken);
            if (notBefore is not null)
            {
                await notBefore;
            }

            if (cancellationToken.IsCancellationRequested || _generation != captured)
            {
                return;
            }

            CancelPaging();
            Apply(fetched);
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

            if (State is LibraryState.Loaded)
            {
                _lastLoadFailed = true;
            }
            else
            {
                State = new LibraryState.Failed();
            }
        }
    }

    public void Retry()
    {
        _attempt++;
        OnPropertyChanged(nameof(LoadKey));
    }

    /// <summary>Reloads whatever is loaded while the content stays on screen.</summary>
    public void Invalidate() => Retry();

    /// <summary>Called when the network comes back: reloads a failed page, or lets the footer retry a failed continuation.</summary>
    public void ReloadIfFailed()
    {
        if (State is LibraryState.Failed || _lastLoadFailed)
        {
            Retry();
        }
        else if (State is LibraryState.Loaded { Content.Paging: BrowsePaging.Failed })
        {
            SetPaging(BrowsePaging.Idle);
            ContinueLoadingAll();
        }
    }

    public void SelectSection(Chip chip)
    {
        ArgumentNullException.ThrowIfNull(chip);
        if (_isRetired || chip.Target?.BrowseId is not { } browseId || browseId == Section)
        {
            return;
        }

        Stash();
        // Before the state, so that whoever follows it finds the section it belongs to.
        Section = browseId;
        Restart();
        Restore(browseId);
        _requestedSection = browseId;
        _requestedSort = null;
        preferences.LibrarySection = browseId;
        OnPropertyChanged(nameof(LoadKey));
    }

    public void SelectSort(LibrarySortOption option)
    {
        ArgumentNullException.ThrowIfNull(option);
        if (_isRetired)
        {
            return;
        }

        if (IsLocal(option.Id))
        {
            _appliedSort = option.IsSelected ? null : option.Id;
            preferences.SetLibrarySort(_appliedSort, Section);
            SortOptions = LocalOptions(_appliedSort);
            RebuildItems();
        }
        else if (!option.IsSelected)
        {
            Restart();
            _requestedSort = option.Id;
            preferences.SetLibrarySort(option.Id, Section);
            OnPropertyChanged(nameof(LoadKey));
        }
    }

    public void LoadMore()
    {
        if (!_isRetired && State is LibraryState.Loaded { Content.Paging: BrowsePaging.Idle } && _continuation is { } token)
        {
            SetPaging(BrowsePaging.Loading);
            _ = LoadMoreAsync(token, _generation, (_paging ??= new CancellationTokenSource()).Token);
        }
    }

    public void RetryMore()
    {
        SetPaging(BrowsePaging.Idle);
        LoadMore();
    }

    /// <summary>A playlist or album deleted or removed elsewhere.</summary>
    public void Remove(string browseId)
    {
        foreach (CachedSection cached in _cache.Values)
        {
            cached.RawItems.RemoveAll(item => LibraryItems.Key(item) == browseId);
        }

        _rawItems.RemoveAll(item => LibraryItems.Key(item) == browseId);
        RebuildItems();
    }

    /// <summary>Whether the loaded Albums section holds the album.</summary>
    public bool ContainsAlbum(string browseId) =>
        State is LibraryState.Loaded { Content.Kind: LibrarySectionKind.Albums } && _rawItems.Exists(item => LibraryItems.Key(item) == browseId);

    /// <summary>Retires the model: a page of an earlier identity loads nothing again.</summary>
    public void CancelInFlight()
    {
        _isRetired = true;
        _generation++;
        CancelPaging();
        _continuation = null;
    }

    // ---- Internals ----

    private sealed record Fetched(
        string Section, LibraryPage Page, string? AppliedSort, EquatableList<LibrarySort> Sorts, EquatableList<Chip> Sections);

    /// <summary>A section already loaded this session, shown while it refreshes.</summary>
    private sealed record CachedSection(
        LibraryContent Content,
        EquatableList<LibrarySortOption> SortOptions,
        EquatableList<LibrarySort> ServerSorts,
        string? AppliedSort,
        List<MusicItem> RawItems,
        string[] Seen,
        string? Continuation);

    private void CollectCovers()
    {
        if (State is not LibraryState.Loaded { Content: { Kind: LibrarySectionKind.Playlists } content })
        {
            return;
        }

        Dictionary<string, Uri> covers = new(PlaylistCovers);
        bool isChanged = false;
        foreach (MusicItem item in content.Items)
        {
            if (item is MusicItem.PlaylistItem { Value: { ThumbnailUrl: { } cover, BrowseId: var browseId } }
                && covers.GetValueOrDefault(browseId) != cover)
            {
                covers[browseId] = cover;
                isChanged = true;
            }
        }

        if (isChanged)
        {
            PlaylistCovers = covers;
        }
    }

    private void Stash()
    {
        if (State is not LibraryState.Loaded { Content: var content })
        {
            return;
        }

        // Its request dies with the switch, so a kept Loading would never page again.
        _cache[Section] = new CachedSection(
            content.Paging == BrowsePaging.Loading ? content with { Paging = BrowsePaging.Idle } : content,
            SortOptions,
            _serverSorts,
            _appliedSort,
            _rawItems,
            [.. _seen],
            _continuation);
    }

    private void Restore(string browseId)
    {
        if (!_cache.TryGetValue(browseId, out CachedSection? cached))
        {
            return;
        }

        SortOptions = cached.SortOptions;
        _serverSorts = cached.ServerSorts;
        _appliedSort = cached.AppliedSort;
        _rawItems = cached.RawItems;
        _seen.Clear();
        _seen.UnionWith(cached.Seen);
        _continuation = cached.Continuation;
        State = new LibraryState.Loaded(cached.Content with { Items = Sorted(_rawItems) });
    }

    private void Restart()
    {
        _generation++;
        CancelPaging();
        _continuation = null;
        _loadedKey = null;
        State = new LibraryState.Loading();
    }

    private async Task<Fetched> FetchFirstPageAsync(CancellationToken cancellationToken)
    {
        bool isExplicit = _requestedSection is not null;
        string section = _requestedSection ?? preferences.LibrarySection ?? DefaultSection;
        string? requestedSort = _requestedSort;
        EquatableList<LibrarySort> knownSorts = _serverSorts;
        EquatableList<Chip> sections = _sectionChips;
        LibraryPage page = requestedSort is not null && knownSorts.FirstOrDefault(sort => sort.Title == requestedSort) is { } wanted
            ? KeepingSorts(await loader.Reload(wanted.Continuation, cancellationToken), requestedSort, knownSorts)
            : await loader.Page(new BrowseTarget(section), cancellationToken);

        // A section page offers only its own chips (Artists adds Subscriptions); the landing page lists every section.
        if (sections.Count == 0)
        {
            sections = (await loader.Page(BrowseTarget.LibraryLanding, cancellationToken)).Sections;
        }

        sections = [.. Merge(sections, page.Sections).Where(chip => chip.Target?.BrowseId != BrowseRouting.LibraryPodcasts.BrowseId)];
        // Only the Artists page lists it; adding it up front keeps the switcher from changing under the pointer.
        if (sections.Any(chip => chip.Target?.BrowseId == BrowseTarget.LibraryArtists.BrowseId))
        {
            sections = Merge(
                sections,
                [
                    new Chip(strings.GetString(StringKeys.Artists), BrowseTarget.LibraryArtists),
                    new Chip(strings.GetString(StringKeys.Subscriptions), BrowseTarget.LibrarySubscriptions),
                ]);
        }

        if (!isExplicit && sections.Count > 0 && !sections.Any(chip => chip.Target?.BrowseId == section))
        {
            section = DefaultSection;
            page = await loader.Page(new BrowseTarget(section), cancellationToken);
        }

        string? remembered = preferences.GetLibrarySort(section);
        string? applied;
        if (page.SortOptions.Count == 0)
        {
            applied = IsLocal(remembered) ? remembered : null;
        }
        else
        {
            if (requestedSort is null && page.SortOptions.FirstOrDefault(sort => sort.Title == remembered) is { IsSelected: false } sort)
            {
                page = KeepingSorts(await loader.Reload(sort.Continuation, cancellationToken), sort.Title, page.SortOptions);
            }

            applied = page.SortOptions.FirstOrDefault(option => option.IsSelected)?.Title;
        }

        return new Fetched(section, page, applied, page.SortOptions, sections);
    }

    // A reload may come without the header; the order chosen is then the selected one.
    private static LibraryPage KeepingSorts(LibraryPage page, string selected, EquatableList<LibrarySort> previous) =>
        page.SortOptions.Count > 0
            ? page
            : page with { SortOptions = [.. previous.Select(sort => sort with { IsSelected = sort.Title == selected })] };

    // Sub-filters a section page adds (Artists offers Subscriptions) go right after their sibling.
    private static EquatableList<Chip> Merge(EquatableList<Chip> first, EquatableList<Chip> extra)
    {
        List<Chip> merged = [.. first];
        int? anchor = null;
        foreach (Chip chip in extra)
        {
            int index = merged.FindIndex(known => known.Target?.BrowseId == chip.Target?.BrowseId);
            if (index < 0)
            {
                index = anchor + 1 ?? merged.Count;
                merged.Insert(index, chip);
            }

            anchor = index;
        }

        return [.. merged];
    }

    private void Apply(Fetched fetched)
    {
        bool hasNewSections = fetched.Sections.Count > 0 && fetched.Sections != _sectionChips;
        if (hasNewSections)
        {
            _sectionChips = fetched.Sections;
        }

        if (Section != fetched.Section)
        {
            Section = fetched.Section;
        }
        else if (hasNewSections)
        {
            OnPropertyChanged(nameof(Sections));
        }

        LibraryPage page = fetched.Page;
        _serverSorts = fetched.Sorts;
        _appliedSort = fetched.AppliedSort;
        SortOptions = page.SortOptions.Count == 0
            ? LocalOptions(_appliedSort)
            : [.. page.SortOptions.Select(sort => new LibrarySortOption(sort.Title, sort.Title, sort.Title == _appliedSort))];
        _seen.Clear();
        _seen.Add(Route.LikedMusicBrowseId);
        _seen.Add(BrowseTarget.EpisodesForLater.BrowseId);
        _rawItems = Fresh(page.Items.Items);
        _continuation = page.Items.Continuation;
        LibrarySectionKind kind = KindOf(fetched.Section);
        State = new LibraryState.Loaded(new LibraryContent(
            kind,
            Sorted(_rawItems),
            kind == LibrarySectionKind.Playlists ? LikedMusic(page) : null,
            _continuation is null ? BrowsePaging.Done : BrowsePaging.Idle));
    }

    private Playlist LikedMusic(LibraryPage page)
    {
        Playlist? server = page.Items.Items.OfType<MusicItem.PlaylistItem>()
            .FirstOrDefault(item => item.Value.BrowseId == Route.LikedMusicBrowseId)?.Value;
        return new Playlist(
            Route.LikedMusicBrowseId,
            strings.GetString(StringKeys.LikedMusic),
            strings.GetString(StringKeys.AutoGenerated),
            server?.ThumbnailUrl,
            server?.PlayTarget);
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

    private void Append(Page<MusicItem> page, string token)
    {
        List<MusicItem> items = Fresh(page.Items);
        bool isFinished = items.Count == 0 || page.Continuation is null || page.Continuation == token;
        _rawItems.AddRange(items);
        _continuation = isFinished ? null : page.Continuation;
        Update(content => content with
        {
            Items = Sorted(_rawItems),
            Paging = isFinished ? BrowsePaging.Done : BrowsePaging.Idle,
        });
        ContinueLoadingAll();
    }

    private void ContinueLoadingAll()
    {
        if (LoadsAll)
        {
            LoadMore();
        }
    }

    private List<MusicItem> Fresh(EquatableList<MusicItem> items) => [.. items.Where(item => _seen.Add(LibraryItems.Key(item)))];

    private void RebuildItems() => Update(content => content with { Items = Sorted(_rawItems) });

    private EquatableList<MusicItem> Sorted(List<MusicItem> items)
    {
        Comparer<MusicItem> byTitle = Comparer<MusicItem>.Create(LibraryItems.CompareTitles);
        return _appliedSort switch
        {
            LocalAscending => [.. items.Order(byTitle)],
            LocalDescending => [.. items.OrderDescending(byTitle)],
            _ => [.. items],
        };
    }

    private static bool IsLocal(string? sort) => sort is LocalAscending or LocalDescending;

    private EquatableList<LibrarySortOption> LocalOptions(string? selected) =>
    [
        new LibrarySortOption(LocalAscending, strings.GetString(StringKeys.AToZ), selected == LocalAscending),
        new LibrarySortOption(LocalDescending, strings.GetString(StringKeys.ZToA), selected == LocalDescending),
    ];

    private void SetPaging(BrowsePaging paging) => Update(content => content with { Paging = paging });

    private void Update(Func<LibraryContent, LibraryContent> change)
    {
        if (State is LibraryState.Loaded { Content: var content })
        {
            State = new LibraryState.Loaded(change(content));
        }
    }

    private void CancelPaging()
    {
        _paging?.Cancel();
        _paging?.Dispose();
        _paging = null;
    }
}
