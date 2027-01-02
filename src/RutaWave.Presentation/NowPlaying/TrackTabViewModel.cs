using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace RutaWave.Presentation.NowPlaying;

/// <summary>A tab of the player page that belongs to the playing track. It loads only while it is shown.</summary>
public abstract class TrackTabViewModel<T> : ObservableObject, IDisposable
{
    private readonly TrackTabsModel _tabs;
    private readonly Func<TrackDetails, string?> _idOf;
    private readonly Func<string, TabPhase<T>> _phaseOf;
    private readonly Func<string, CancellationToken, Task> _load;
    private (string Id, int Generation, int Attempt)? _loadKey;
    private CancellationTokenSource? _loading;
    private int _attempt;

    /// <param name="idOf">The browse id of the tab's page; <see langword="null"/> when the track has none.</param>
    private protected TrackTabViewModel(
        NowPlayingViewModel nowPlaying,
        TrackTabsModel tabs,
        Func<TrackDetails, string?> idOf,
        Func<string, TabPhase<T>> phaseOf,
        Func<string, CancellationToken, Task> load)
    {
        NowPlaying = nowPlaying;
        _tabs = tabs;
        _idOf = idOf;
        _phaseOf = phaseOf;
        _load = load;
        nowPlaying.PropertyChanged += OnNowPlayingChanged;
        tabs.PropertyChanged += OnTabsChanged;
    }

    public TabPhase<T> State
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                OnStateChanged();
            }
        }
    } = new TabPhase<T>.Loading();

    /// <summary>The track has such a page, so an empty one may be asked for again.</summary>
    public bool HasPage => PageId is not null;

    /// <summary>The tab is in sight.</summary>
    public bool IsShown
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
            {
                Follow();
                OnStateChanged();
            }
        }
    }

    private protected NowPlayingViewModel NowPlaying { get; }

    private string? PageId => NowPlaying.CurrentDetails is { } details ? _idOf(details) : null;

    /// <summary>Loads the page again, or the details of the track when those failed.</summary>
    public virtual void Retry()
    {
        if (NowPlaying.DetailsFailed)
        {
            NowPlaying.ReloadDetails();
            return;
        }

        _attempt++;
        Follow();
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        NowPlaying.PropertyChanged -= OnNowPlayingChanged;
        _tabs.PropertyChanged -= OnTabsChanged;
        StopLoad();
    }

    /// <summary>Called after <see cref="State"/> or <see cref="IsShown"/> changed.</summary>
    private protected virtual void OnStateChanged()
    {
    }

    private protected void Follow()
    {
        string? id = PageId;
        (string, int, int)? key = IsShown && id is not null ? (id, _tabs.Generation, _attempt) : null;
        if (key != _loadKey)
        {
            _loadKey = key;
            StopLoad();
            if (key is not null)
            {
                _loading = new CancellationTokenSource();
                _ = _load(id!, _loading.Token);
            }
        }

        State = NowPlaying.CurrentDetails is null
            ? NowPlaying.DetailsFailed ? new TabPhase<T>.Failed() : new TabPhase<T>.Loading()
            : id is null ? new TabPhase<T>.Empty() : _phaseOf(id);
    }

    private void StopLoad()
    {
        _loading?.Cancel();
        _loading?.Dispose();
        _loading = null;
    }

    private void OnNowPlayingChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(NowPlayingViewModel.CurrentDetails) or nameof(NowPlayingViewModel.DetailsFailed))
        {
            Follow();
        }
    }

    private void OnTabsChanged(object? sender, PropertyChangedEventArgs e) => Follow();
}
