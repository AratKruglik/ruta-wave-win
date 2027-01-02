using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using RutaWave.Music.Catalog;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Entity;
using RutaWave.Presentation.Navigation;

namespace RutaWave.Presentation.NowPlaying;

/// <summary>
/// The queue on the player page (macOS <c>UpNextView</c>). It shows only what the player reports: an edit is sent, and the rows
/// change when the player has done it, so a refused one leaves them as they were.
/// </summary>
public sealed class UpNextViewModel : ObservableObject, IDisposable
{
    /// <summary>Marks a drag of the queue's own rows, in the place of a playlist id.</summary>
    public const string DragSource = "queue";

    /// <summary>A step that the queue has not shown by then was refused, and the next one is sent without waiting for it.</summary>
    private static readonly TimeSpan StepLimit = TimeSpan.FromSeconds(2);

    private readonly NowPlayingViewModel _nowPlaying;
    private readonly NavigationModel _navigation;
    private readonly TimeProvider _timeProvider;
    private readonly QueueRowKeys _keys = new();

    /// <summary>When the last keyboard step was sent; <see langword="null"/> once the queue has changed.</summary>
    private long? _stepSentAt;

    /// <summary>Steps pressed since, down counted as positive.</summary>
    private int _waitingSteps;

    public UpNextViewModel(NowPlayingViewModel nowPlaying, NavigationModel navigation, TimeProvider? timeProvider = null)
    {
        _nowPlaying = nowPlaying;
        _navigation = navigation;
        _timeProvider = timeProvider ?? TimeProvider.System;
        Selection = new TrackListSelection(new SelectionScope());
        UpdateRows();
        UpdateState();
        nowPlaying.PropertyChanged += OnNowPlayingChanged;
        navigation.PropertyChanged += OnNavigationChanged;
    }

    /// <summary>The list should scroll to put the playing row in its middle; the argument tells whether someone sees it move.</summary>
    public event EventHandler<bool>? CenterRequested;

    public TrackListSelection Selection { get; }

    public EquatableList<QueueRow> Rows
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public string? CurrentKey
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public int? CurrentIndex => CurrentKey is { } key ? IndexOf(key) : null;

    public UpNextState State
    {
        get;
        private set => SetProperty(ref field, value);
    }

    /// <summary>The name of what the queue plays from.</summary>
    public string? PlayingFrom
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public bool HasSourcePage
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public bool IsSourceLoading
    {
        get;
        private set => SetProperty(ref field, value);
    }

    /// <summary>The filters of a radio.</summary>
    public EquatableList<QueueChip> Chips
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public bool CanEdit
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public bool CanSave => Rows.Count > 0;

    // shortcut: the page reports at most 500 rows, so a long radio saves only those.
    public IReadOnlyList<VideoId> SongsToSave => [.. Rows.Where(row => row.Song.IsAvailable).Select(row => row.Song.VideoId)];

    /// <summary>The page is open or still slides away.</summary>
    public bool IsPageVisible
    {
        get;
        set
        {
            if (SetProperty(ref field, value) && value)
            {
                RequestCenter(isAnimated: false);
            }
        }
    }

    private bool IsSelectedTab => _navigation.PlayerPageTab == PlayerPageTab.UpNext;

    public void Dispose()
    {
        _nowPlaying.PropertyChanged -= OnNowPlayingChanged;
        _navigation.PropertyChanged -= OnNavigationChanged;
    }

    /// <summary>The page the queue plays from. Opening it closes the player page.</summary>
    public void OpenSource()
    {
        if (_nowPlaying.SourceRoute is { } route)
        {
            _navigation.Push(route);
        }
    }

    public void SelectChip(QueueChip chip) => _nowPlaying.SelectChip(chip);

    public void Jump(string key) => WithIndex(key, _nowPlaying.Jump);

    public void PlayNext(string key) => WithIndex(key, _nowPlaying.PlayNext);

    public void Remove(IReadOnlyList<string> keys) =>
        _nowPlaying.RemoveQueueItems([.. keys.Select(IndexOf).Where(index => index >= 0)]);

    /// <summary>The row under the pointer when the drag began goes to <paramref name="target"/>, also when it is one of several selected.</summary>
    public void DropRow(PlaylistDropTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (Selection.DraggedKey is not { } key || IndexOf(key) is not (>= 0 and var from))
        {
            return;
        }

        int before = target.RowBelow(Selection.Keys) is { } below ? IndexOf(below) : Rows.Count;
        _nowPlaying.MoveQueueItem(from, before > from ? before - 1 : before);
    }

    /// <summary>Songs from elsewhere go to the end. False when the queue is locked or there is nothing to add.</summary>
    public bool Append(TrackDrag drag) => _nowPlaying.Enqueue([drag], playNext: false);

    /// <summary>A keyboard step of the selected block: the neighbour at <paramref name="from"/> jumps over it.</summary>
    public void Step(int from, int to)
    {
        if (_stepSentAt is { } sent && _timeProvider.GetElapsedTime(sent) < StepLimit)
        {
            _waitingSteps += from > to ? 1 : -1;
            return;
        }

        _waitingSteps = 0;
        _stepSentAt = _timeProvider.GetTimestamp();
        _nowPlaying.MoveQueueItem(from, to);
    }

    private void OnNowPlayingChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(NowPlayingViewModel.QueueSongs):
                UpdateRows();
                UpdateState();
                break;
            case nameof(NowPlayingViewModel.QueueInfo) or nameof(NowPlayingViewModel.Song) or nameof(NowPlayingViewModel.DetailsFailed)
                or nameof(NowPlayingViewModel.CanEditQueue):
                UpdateState();
                break;
        }
    }

    private void OnNavigationChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(NavigationModel.PlayerPageTab) && IsSelectedTab)
        {
            RequestCenter(isAnimated: false);
        }
    }

    private void UpdateRows()
    {
        string[] before = [.. Selection.Keys];
        string? current = CurrentKey;
        IReadOnlyList<QueueEntry> queue = _nowPlaying.Player.Queue;
        IReadOnlyList<string> keys = _keys.Update(queue);
        QueueRow[] rows = [.. _nowPlaying.QueueSongs.Select((song, i) => new QueueRow(keys[i], song with { PlaylistSetVideoId = keys[i] }))];
        // The rows come last: whoever shows them asks for the other two.
        Selection.Show([.. rows.Select(row => row.Song)], keys);
        CurrentKey = keys.Where((_, i) => queue[i].IsCurrent).FirstOrDefault();
        Rows = [.. rows];
        if (CurrentKey is not null && CurrentKey != current)
        {
            RequestCenter(isAnimated: IsPageVisible && IsSelectedTab);
        }

        if (!keys.SequenceEqual(before))
        {
            TakeWaitingStep();
        }
    }

    private void TakeWaitingStep()
    {
        _stepSentAt = null;
        if (_waitingSteps != 0)
        {
            bool isUp = _waitingSteps < 0;
            int left = _waitingSteps - Math.Sign(_waitingSteps);
            if (Selection.BlockMove(isUp) is { } move)
            {
                Step(move.From, move.To);
                _waitingSteps = left;
            }
            else
            {
                _waitingSteps = 0;
            }
        }
    }

    private void UpdateState()
    {
        QueueInfo? info = _nowPlaying.QueueInfo;
        IsSourceLoading = info is null && _nowPlaying.Song is not null && !_nowPlaying.DetailsFailed;
        PlayingFrom = info?.PlayingFrom;
        HasSourcePage = _nowPlaying.SourceRoute is not null;
        Chips = info?.Chips ?? [];
        CanEdit = _nowPlaying.CanEditQueue;
        State = Rows.Count > 0 ? UpNextState.Queue : IsSourceLoading ? UpNextState.Loading : UpNextState.Empty;
    }

    private void RequestCenter(bool isAnimated)
    {
        if (CurrentKey is not null)
        {
            CenterRequested?.Invoke(this, isAnimated);
        }
    }

    private void WithIndex(string key, Action<int> action)
    {
        if (IndexOf(key) is >= 0 and var index)
        {
            action(index);
        }
    }

    private int IndexOf(string key)
    {
        for (int i = 0; i < Rows.Count; i++)
        {
            if (Rows[i].Key == key)
            {
                return i;
            }
        }

        return -1;
    }
}
