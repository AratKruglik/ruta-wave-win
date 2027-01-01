using System.Collections.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Presentation.Navigation;

/// <summary>
/// Where the user is: one stack per section, and Back and Forward across them like a browser. The source of truth for
/// the frames that follow it. Used on the UI thread; <c>PropertyChanged</c> comes after a step is complete.
/// </summary>
public sealed class NavigationModel : ObservableObject
{
    public const int MaxRestoredDepth = 32;

    private static readonly (string Name, Func<NavigationModel, object?> Read)[] Observed =
    [
        (nameof(Selection), m => m.Selection),
        (nameof(Paths), m => m.Paths),
        (nameof(CanGoBack), m => m.CanGoBack),
        (nameof(CanGoForward), m => m.CanGoForward),
        (nameof(IsShowingSearch), m => m.IsShowingSearch),
        (nameof(PlayerPageTab), m => m.PlayerPageTab),
        (nameof(IsPlayerPagePresented), m => m.IsPlayerPagePresented),
        (nameof(IsFullScreenPlayer), m => m.IsFullScreenPlayer),
        (nameof(FullScreenRequests), m => m.FullScreenRequests),
        (nameof(ScrollToTopRequests), m => m.ScrollToTopRequests),
        (nameof(IsRevealPending), m => m.IsRevealPending),
        (nameof(IsSearchFocused), m => m.IsSearchFocused),
        (nameof(IsFilterFocused), m => m.IsFilterFocused),
        (nameof(IsEditingText), m => m.IsEditingText),
        (nameof(SearchFocusRequests), m => m.SearchFocusRequests),
        (nameof(FilterOwner), m => m.FilterOwner),
        (nameof(HasPageFilter), m => m.HasPageFilter),
        (nameof(FilterFocusRequests), m => m.FilterFocusRequests),
        (nameof(PendingPlaylistVideoIds), m => m.PendingPlaylistVideoIds),
        (nameof(NewPlaylistRequests), m => m.NewPlaylistRequests),
    ];

    /// <summary>
    /// Ordered by <see cref="Reveal.Position"/>. A page covered by a pushed one does not appear again after Back,
    /// so its registration has to outlive the cover. The page names itself: a rebuilt stack shows covered pages too,
    /// when the current path is not theirs.
    /// </summary>
    private readonly List<Reveal> _reveals = [];

    private ImmutableDictionary<SidebarSection, EquatableList<Route>> _paths = ImmutableDictionary<SidebarSection, EquatableList<Route>>.Empty;
    private ImmutableDictionary<SidebarSection, int> _scrollToTopRequests = ImmutableDictionary<SidebarSection, int>.Empty;

    /// <summary>Screens visited across sections, the newest last. Not restored after a relaunch.</summary>
    private List<Location> _back = [];

    /// <summary>The first location is the next one forward.</summary>
    private List<Location> _forward = [];

    /// <summary>The page state Full Screen Player restores on leaving; <see langword="null"/> while the mode is off.</summary>
    private (bool IsPresented, PlayerPageTab Tab)? _fullScreenPlayerReturn;
    private bool _isPlayerPagePresented;
    private PlayerPageTab _playerPageTab;
    private bool _isSearchFocused;
    private bool _isFilterFocused;
    private bool _isChanging;

    /// <param name="Page">The route the page was pushed with; <see langword="null"/> for a section root.</param>
    /// <param name="Position">The page's index in its stack, -1 for a root.</param>
    /// <param name="Scroll">Returns <see langword="false"/> when the page does not list the playing row.</param>
    private sealed record Reveal(Guid Owner, SidebarSection Section, Route? Page, int Position, Func<bool> Scroll);

    private readonly record struct Location(SidebarSection Section, EquatableList<Route> Path);

    public SidebarSection Selection { get; private set; }

    /// <summary>The stacks by section; a section without an entry is at its root.</summary>
    public IReadOnlyDictionary<SidebarSection, EquatableList<Route>> Paths => _paths;

    public bool CanGoBack => _back.Count > 0 || PathFor(Selection).Count > 0;

    public bool CanGoForward => _forward.Count > 0;

    /// <summary>A search page, or one opened from it, belongs to no sidebar row.</summary>
    public bool IsShowingSearch => PathFor(Selection).Any(route => route is Route.Search);

    public bool IsPlayerPagePresented
    {
        get => _isPlayerPagePresented;
        set => Change(() => PresentPlayerPage(value));
    }

    /// <summary>Kept for the window's session only; not part of the snapshot.</summary>
    public PlayerPageTab PlayerPageTab
    {
        get => _playerPageTab;
        set => Change(() => _playerPageTab = value);
    }

    public bool IsFullScreenPlayer => _fullScreenPlayerReturn is not null;

    /// <summary>Bumped whenever the window should follow <see cref="IsFullScreenPlayer"/> into or out of full screen.</summary>
    public int FullScreenRequests { get; private set; }

    /// <summary>A section without an entry has had no request.</summary>
    public IReadOnlyDictionary<SidebarSection, int> ScrollToTopRequests => _scrollToTopRequests;

    /// <summary>Set when "Show current track" opened the playback source; the page scrolls to the playing row once it lists it.</summary>
    public bool IsRevealPending { get; private set; }

    public bool IsSearchFocused
    {
        get => _isSearchFocused;
        set => Change(() => _isSearchFocused = value);
    }

    public bool IsFilterFocused
    {
        get => _isFilterFocused;
        set => Change(() => _isFilterFocused = value);
    }

    public bool IsEditingText => IsSearchFocused || IsFilterFocused;

    public int SearchFocusRequests { get; private set; }

    /// <summary>The visible page's filter field; a page without one leaves it <see langword="null"/> and Ctrl+F falls back to search.</summary>
    public Guid? FilterOwner { get; private set; }

    public bool HasPageFilter => FilterOwner is not null;

    public int FilterFocusRequests { get; private set; }

    public IReadOnlyList<VideoId> PendingPlaylistVideoIds { get; private set; } = [];

    public int NewPlaylistRequests { get; private set; }

    private Location CurrentLocation => new(Selection, PathFor(Selection));

    public NavigationSnapshot Snapshot(bool isSignedIn) =>
        new(Selection, _paths.Where(pair => pair.Value.Count > 0).ToDictionary(), isSignedIn);

    /// <summary>
    /// Anything unreadable, of another version or implausibly deep starts at Home. Routes that belonged to another
    /// identity than the current one are dropped with the same rules sign-out uses. A launch keeps only the active
    /// section's stack, so a sidebar click never lands on a stale page; a window reopen keeps every stack.
    /// A <paramref name="startingPage"/> opens at the root of that section.
    /// </summary>
    public static NavigationModel Restored(byte[]? data, bool isSignedIn, SidebarSection? startingPage = null, bool isLaunch = true)
    {
        NavigationModel model = new();
        if (NavigationSnapshot.FromJson(data) is { Version: NavigationSnapshot.CurrentVersion } saved
            && saved.Paths.Values.All(path => path.Count <= MaxRestoredDepth))
        {
            model.Selection = saved.Section;
            model._paths = saved.Paths.Where(pair => !isLaunch || pair.Key == saved.Section).ToImmutableDictionary();
            if (saved.IsSignedIn && !isSignedIn)
            {
                model.DropAccountRoutes();
            }
            else if (saved.IsSignedIn != isSignedIn)
            {
                model.DropIdentityRoutes();
            }
        }

        if (startingPage is { } page)
        {
            model.Selection = page.RequiresAccount() && !isSignedIn ? SidebarSection.Home : page;
            model._paths = isLaunch ? model._paths.Clear() : model._paths.Remove(model.Selection);
        }

        return model;
    }

    public EquatableList<Route> PathFor(SidebarSection section) => _paths.GetValueOrDefault(section);

    /// <summary>The frame's own changes. A shorter path is the system Back, with or without a recorded visit to return to.</summary>
    public void SetPath(EquatableList<Route> path, SidebarSection section) =>
        Change(() => ChangePath(path, section, popsAsBack: true));

    public void Select(SidebarSection section) => Change(() =>
    {
        PresentPlayerPage(false);
        if (section == Selection)
        {
            ChangePath([], section, popsAsBack: false);
            _scrollToTopRequests = _scrollToTopRequests.SetItem(section, _scrollToTopRequests.GetValueOrDefault(section) + 1);
        }
        else
        {
            Record();
            Selection = section;
        }
    });

    public void Push(Route route) => Change(() =>
    {
        PresentPlayerPage(false);
        IsRevealPending = false;
        Record();
        _paths = _paths.SetItem(Selection, [.. PathFor(Selection), route]);
    });

    /// <summary>A filter change swaps the page instead of stacking another one.</summary>
    public void ReplaceLast(Route route) => Change(() =>
    {
        PresentPlayerPage(false);
        EquatableList<Route> path = PathFor(Selection);
        if (path.Count == 0)
        {
            Push(route);
            return;
        }

        // A page reused for the new route does not register again.
        int top = path.Count - 1;
        int index = _reveals.FindLastIndex(r => r.Section == Selection && r.Page == path[top] && r.Position == top);
        if (index >= 0)
        {
            _reveals[index] = _reveals[index] with { Page = route };
        }

        _paths = _paths.SetItem(Selection, [.. path.Take(top), route]);
        _forward.Clear();
    });

    /// <summary>A page's way to scroll to the playing row; <paramref name="scroll"/> returns <see langword="false"/> when the page does not list it.</summary>
    /// <param name="owner">The page's own token, for <see cref="ClearReveal"/>.</param>
    /// <param name="scroll">Scrolls to the row.</param>
    /// <param name="page">The route the page was pushed with; <see langword="null"/> for a section root.</param>
    public void SetReveal(Guid owner, Func<bool> scroll, Route? page = null)
    {
        ClearReveal(owner);
        // A rebuilt stack appears top first, so the order of calls says nothing about the order of pages.
        EquatableList<Route> path = PathFor(Selection);
        List<int> copies = [.. Enumerable.Range(0, path.Count).Where(i => path[i] == page)];
        HashSet<int> taken = [.. _reveals.Where(r => r.Section == Selection && r.Page == page).Select(r => r.Position)];
        int free = copies.FindLastIndex(i => !taken.Contains(i));
        int position = copies.Count == 0 ? -1 : copies[free >= 0 ? free : ^1];
        int index = _reveals.FindIndex(r => r.Section == Selection && r.Position > position);
        _reveals.Insert(index >= 0 ? index : _reveals.Count, new Reveal(owner, Selection, page, position, scroll));
    }

    public void ClearReveal(Guid owner) => _reveals.RemoveAll(r => r.Owner == owner);

    public void RevealDone() => Change(() => IsRevealPending = false);

    /// <summary>
    /// The visible page scrolls to the playing row if it lists it; otherwise the playback source opens and scrolls
    /// once loaded; with no source page, the player page opens.
    /// </summary>
    public void ShowCurrentTrack(Route? source) => Change(() =>
    {
        PresentPlayerPage(false);
        EquatableList<Route> path = PathFor(Selection);
        Route? visible = path.Count > 0 ? path[^1] : null;
        if (_reveals.FindLast(r => r.Section == Selection && r.Page == visible)?.Scroll() == true)
        {
            return;
        }

        if (source is not null && visible != source)
        {
            Push(source);
            IsRevealPending = true;
        }
        else
        {
            _playerPageTab = PlayerPageTab.UpNext;
            PresentPlayerPage(true);
        }
    });

    /// <summary>Opens the page on <paramref name="tab"/>, or closes it when it already shows that tab.</summary>
    public void TogglePlayerPage(PlayerPageTab tab) => Change(() =>
    {
        if (_isPlayerPagePresented && _playerPageTab == tab)
        {
            PresentPlayerPage(false);
        }
        else
        {
            _playerPageTab = tab;
            PresentPlayerPage(true);
        }
    });

    public void ToggleFullScreenPlayer()
    {
        if (IsFullScreenPlayer)
        {
            LeaveFullScreenPlayer();
            return;
        }

        Change(() =>
        {
            _fullScreenPlayerReturn = (_isPlayerPagePresented, _playerPageTab);
            PresentPlayerPage(true);
            FullScreenRequests++;
        });
    }

    public void LeaveFullScreenPlayer() => Change(() =>
    {
        if (_fullScreenPlayerReturn is not { } saved)
        {
            return;
        }

        _fullScreenPlayerReturn = null;
        _playerPageTab = saved.Tab;
        PresentPlayerPage(saved.IsPresented);
        FullScreenRequests++;
    });

    public void SetFilter(Guid owner) => Change(() => FilterOwner = owner);

    public void ClearFilter(Guid owner) => Change(() => FilterOwner = FilterOwner == owner ? null : FilterOwner);

    /// <summary>Ctrl+F: the page's filter when it has one, otherwise search.</summary>
    public void RequestFind() => Change(() =>
    {
        if (!HasPageFilter)
        {
            RequestSearchFocus();
            return;
        }

        PresentPlayerPage(false);
        FilterFocusRequests++;
    });

    public void RequestSearchFocus() => Change(() =>
    {
        PresentPlayerPage(false);
        SearchFocusRequests++;
    });

    public void RequestNewPlaylist(IReadOnlyList<VideoId>? videoIds = null) => Change(() =>
    {
        PendingPlaylistVideoIds = videoIds ?? [];
        NewPlaylistRequests++;
    });

    /// <summary>With the player page open, Back only closes it.</summary>
    public void Back() => Change(() =>
    {
        if (_isPlayerPagePresented)
        {
            PresentPlayerPage(false);
            return;
        }

        Location current = CurrentLocation;
        Location target;
        if (_back.Count > 0)
        {
            target = _back[^1];
            _back.RemoveAt(_back.Count - 1);
        }
        else if (current.Path.Count > 0)
        {
            // A restored stack has no history, so Back walks the stack itself.
            target = current with { Path = [.. current.Path.SkipLast(1)] };
        }
        else
        {
            return;
        }

        _forward.Insert(0, current);
        Show(target);
    });

    public void Forward() => Change(() =>
    {
        PresentPlayerPage(false);
        if (_forward.Count == 0)
        {
            return;
        }

        Location target = _forward[0];
        _forward.RemoveAt(0);
        _back.Add(CurrentLocation);
        Show(target);
    });

    /// <summary>Sign-out.</summary>
    public void DropAccountRoutes() => Change(() =>
    {
        _paths = _paths.RemoveRange(SidebarSections.All.Where(section => section.RequiresAccount()));
        TruncateAtAccountRoutes();
        if (Selection.RequiresAccount())
        {
            Selection = SidebarSection.Home;
        }

        DropLocations(location => location.Section.RequiresAccount() || location.Path.Any(route => route.RequiresAccount));
    });

    /// <summary>Another account or channel: what the last one could see goes, its sections stay.</summary>
    public void DropIdentityRoutes() => Change(() =>
    {
        TruncateAtAccountRoutes();
        DropLocations(location => location.Path.Any(route => route.RequiresAccount));
    });

    /// <summary>Runs one step and announces what it changed once it is complete; a step inside another one joins it.</summary>
    private void Change(Action step)
    {
        if (_isChanging)
        {
            step();
            return;
        }

        object?[] before = Array.ConvertAll(Observed, property => property.Read(this));
        _isChanging = true;
        try
        {
            step();
        }
        finally
        {
            _isChanging = false;
        }

        object?[] after = Array.ConvertAll(Observed, property => property.Read(this));
        for (int i = 0; i < Observed.Length; i++)
        {
            if (!Equals(before[i], after[i]))
            {
                OnPropertyChanged(Observed[i].Name);
            }
        }
    }

    private void PresentPlayerPage(bool isPresented)
    {
        _isPlayerPagePresented = isPresented;
        if (!isPresented)
        {
            _fullScreenPlayerReturn = null;
        }
    }

    private void ChangePath(EquatableList<Route> path, SidebarSection section, bool popsAsBack)
    {
        EquatableList<Route> old = PathFor(section);
        if (path == old)
        {
            return;
        }

        if (section == Selection)
        {
            bool isPop = path.Count < old.Count && old.Take(path.Count).SequenceEqual(path);
            if (isPop && EarlierVisit(new Location(section, path)) is { } index)
            {
                _forward = [.. _back[(index + 1)..], CurrentLocation, .. _forward];
                _back.RemoveRange(index, _back.Count - index);
            }
            else if (isPop && popsAsBack)
            {
                _forward.Insert(0, CurrentLocation);
            }
            else
            {
                Record();
            }
        }

        _paths = _paths.SetItem(section, path);
    }

    /// <summary>Cuts each stack at the first account page, because later pages were reached through it.</summary>
    private void TruncateAtAccountRoutes()
    {
        foreach ((SidebarSection section, EquatableList<Route> path) in _paths)
        {
            _paths = _paths.SetItem(section, [.. path.TakeWhile(route => !route.RequiresAccount)]);
        }
    }

    private void DropLocations(Predicate<Location> isDropped)
    {
        _back = WithoutRepeats(_back, isDropped);
        _forward = WithoutRepeats(_forward, isDropped);
        while (_back.Count > 0 && _back[^1] == CurrentLocation)
        {
            _back.RemoveAt(_back.Count - 1);
        }

        while (_forward.Count > 0 && _forward[0] == CurrentLocation)
        {
            _forward.RemoveAt(0);
        }
    }

    private static List<Location> WithoutRepeats(List<Location> locations, Predicate<Location> isDropped)
    {
        List<Location> kept = [];
        foreach (Location location in locations)
        {
            if (!isDropped(location) && (kept.Count == 0 || kept[^1] != location))
            {
                kept.Add(location);
            }
        }

        return kept;
    }

    private void Record()
    {
        if (_back.Count == 0 || _back[^1] != CurrentLocation)
        {
            _back.Add(CurrentLocation);
        }

        _forward.Clear();
    }

    /// <summary>The latest visit to <paramref name="target"/> with nothing but its own section in between.</summary>
    private int? EarlierVisit(Location target)
    {
        for (int index = _back.Count - 1; index >= 0 && _back[index].Section == target.Section; index--)
        {
            if (_back[index] == target)
            {
                return index;
            }
        }

        return null;
    }

    private void Show(Location location)
    {
        Selection = location.Section;
        _paths = _paths.SetItem(location.Section, location.Path);
    }
}
