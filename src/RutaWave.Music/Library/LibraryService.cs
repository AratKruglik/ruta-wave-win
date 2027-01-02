using CommunityToolkit.Mvvm.ComponentModel;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Library;

/// <summary>
/// Track ratings set in this session, shown on rows until the pages that carry them reload.
/// </summary>
public sealed class LibraryService : ObservableObject
{
    public const int MaxRateAllBatch = 500;

    private readonly Func<bool> _isSignedIn;
    private readonly Func<VideoId, Rating, Task> _rateVideo;
    private readonly Func<string?> _pageId;
    private readonly Dictionary<VideoId, Rating> _rowRatings = [];
    private readonly Dictionary<VideoId, (int Action, Rating? Previous)> _pending = [];
    private readonly Dictionary<VideoId, (int Action, Rating Rating)> _confirmed = [];

    private IReadOnlyDictionary<VideoId, Rating> _rowRatingsSnapshot = new Dictionary<VideoId, Rating>();
    private int _generation;
    private int _actions;
    private BulkRun? _bulk;

    /// <summary>
    /// Creates a new <see cref="LibraryService"/>.
    /// <paramref name="pageId"/> returns the channel the session acts as, or <see langword="null"/> for the personal profile.
    /// </summary>
    public LibraryService(
        Func<bool> isSignedIn,
        Func<VideoId, Rating, Task> rate,
        Func<string?>? pageId = null)
    {
        _isSignedIn = isSignedIn;
        _rateVideo = rate;
        _pageId = pageId ?? (static () => null);
    }

    public IReadOnlyDictionary<VideoId, Rating> RowRatings => _rowRatingsSnapshot;

    public Action<LibraryNotice> OnNotice { get; set; } = static _ => { };

    public Action<RatingChange> OnRated { get; set; } = static _ => { };

    /// <summary>
    /// Optimistic. Only the newest action for a song reports or rolls back, to the last rating the server accepted.
    /// </summary>
    public void Rate(VideoId videoId, Rating rating, bool announces = true)
    {
        if (!_isSignedIn())
        {
            return;
        }

        int captured = _generation;
        string? owner = _pageId();
        _actions++;
        int action = _actions;
        Rating? previous = _pending.TryGetValue(videoId, out (int Action, Rating? Previous) burst)
            ? burst.Previous
            : _rowRatings.TryGetValue(videoId, out Rating existing) ? existing : null;
        _pending[videoId] = (action, previous);
        SetRowRating(videoId, rating);
        _ = RateCoreAsync(videoId, rating, announces, captured, owner, action, previous);
    }

    /// <summary>
    /// Sequential on purpose: the service rate-limits bursts. A new run replaces the previous one and waits for its
    /// request in flight, so an old answer never lands on top of a newer rating.
    /// </summary>
    public void RateAll(Rating rating, Func<Task<RateAllList>> list) => RateAll(rating, _ => list());

    /// <inheritdoc cref="RateAll(Rating, Func{Task{RateAllList}})"/>
    /// <param name="list">Its token is cancelled when a newer run replaces this one.</param>
    public void RateAll(Rating rating, Func<CancellationToken, Task<RateAllList>> list)
    {
        if (!_isSignedIn())
        {
            return;
        }

        string? owner = _pageId();
        BulkRun? previous = _bulk;
        previous?.Cancellation.Cancel();
        CancellationTokenSource cancellation = new();
        Task task = WaitAndRunAsync(previous?.Task, rating, owner, list, cancellation.Token);
        _bulk = new BulkRun(task, cancellation);
    }

    /// <summary>
    /// Called when the content identity changes: ratings and pending rating loops belong to the old account.
    /// </summary>
    public void Reset()
    {
        _rowRatings.Clear();
        _rowRatingsSnapshot = new Dictionary<VideoId, Rating>();
        _pending.Clear();
        _confirmed.Clear();
        _generation++;
        _bulk?.Cancellation.Cancel();
        OnPropertyChanged(nameof(RowRatings));
    }

    private async Task RateCoreAsync(
        VideoId videoId,
        Rating rating,
        bool announces,
        int captured,
        string? owner,
        int action,
        Rating? previous)
    {
        await Task.Yield();
        if (_pageId() != owner)
        {
            return;
        }

        try
        {
            await _rateVideo(videoId, rating);
            if (_generation != captured || _pageId() != owner)
            {
                return;
            }

            bool isNewest = _pending.TryGetValue(videoId, out (int Action, Rating? Previous) current) && current.Action == action;
            Confirm(videoId, rating, action);
            if (isNewest && announces)
            {
                OnRated(new RatingChange(videoId, previous, rating));
            }
        }
        catch (Exception ex)
        {
            if (_generation != captured
                || _pageId() != owner
                || !_pending.TryGetValue(videoId, out (int Action, Rating? Previous) current)
                || current.Action != action)
            {
                return;
            }

            _pending.Remove(videoId);
            SetRowRating(videoId, _confirmed.TryGetValue(videoId, out (int Action, Rating Rating) confirmed) ? confirmed.Rating : null);
            if (ex.GetRemoteFailure() != RemoteFailure.SessionEnded)
            {
                OnNotice(new LibraryNotice.RatingFailed());
            }
        }
    }

    private void Confirm(VideoId videoId, Rating rating, int action)
    {
        if (!_confirmed.TryGetValue(videoId, out (int Action, Rating Rating) existing) || action > existing.Action)
        {
            _confirmed[videoId] = (action, rating);
        }

        int pendingAction = _pending.TryGetValue(videoId, out (int Action, Rating? Previous) pending) ? pending.Action : 0;
        if (action < pendingAction)
        {
            return;
        }

        _pending.Remove(videoId);
        SetRowRating(videoId, _confirmed[videoId].Rating);
    }

    private void SetRowRating(VideoId videoId, Rating? rating)
    {
        if (rating is Rating value)
        {
            _rowRatings[videoId] = value;
        }
        else
        {
            _rowRatings.Remove(videoId);
        }

        _rowRatingsSnapshot = new Dictionary<VideoId, Rating>(_rowRatings);
        OnPropertyChanged(nameof(RowRatings));
    }

    /// <summary>False once the run is replaced, or the account or channel that started it is gone; checked after every suspension.</summary>
    private bool IsRunLive(string? owner, CancellationToken cancellationToken) =>
        !cancellationToken.IsCancellationRequested && _isSignedIn() && _pageId() == owner;

    private async Task WaitAndRunAsync(
        Task? previous,
        Rating rating,
        string? owner,
        Func<CancellationToken, Task<RateAllList>> list,
        CancellationToken cancellationToken)
    {
        await Task.Yield();
        if (previous is not null)
        {
            // A previous run that faulted must not stop this one.
            await previous.ConfigureAwait(
                ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        }

        await RunAsync(rating, owner, list, cancellationToken);
    }

    private async Task RunAsync(
        Rating rating,
        string? owner,
        Func<CancellationToken, Task<RateAllList>> list,
        CancellationToken cancellationToken)
    {
        if (!IsRunLive(owner, cancellationToken))
        {
            return;
        }

        RateAllList loaded;
        try
        {
            loaded = await list(cancellationToken);
        }
        catch (Exception ex)
        {
            if (IsRunLive(owner, cancellationToken) && ex.GetRemoteFailure() != RemoteFailure.SessionEnded)
            {
                OnNotice(new LibraryNotice.RatingFailed());
            }

            return;
        }

        HashSet<VideoId> seen = [];
        List<VideoId> ids = [];
        foreach (VideoId id in loaded.Ids)
        {
            if (seen.Add(id))
            {
                ids.Add(id);
            }
        }

        if (!IsRunLive(owner, cancellationToken) || ids.Count == 0)
        {
            return;
        }

        int done = 0;
        bool isRateLimited = false;
        int limit = Math.Min(ids.Count, MaxRateAllBatch);
        for (int i = 0; i < limit; i++)
        {
            VideoId videoId = ids[i];
            _actions++;
            int action = _actions;
            try
            {
                await _rateVideo(videoId, rating);
                if (!IsRunLive(owner, cancellationToken))
                {
                    return;
                }

                Confirm(videoId, rating, action);
                done++;
            }
            catch (Exception ex)
            {
                if (!IsRunLive(owner, cancellationToken))
                {
                    return;
                }

                RemoteFailure failure = ex.GetRemoteFailure();
                if (failure == RemoteFailure.SessionEnded)
                {
                    return;
                }

                if (failure == RemoteFailure.Unauthorized)
                {
                    break;
                }

                if (failure == RemoteFailure.RateLimited)
                {
                    isRateLimited = true;
                    break;
                }
            }
        }

        RateAllShortfall? shortfall = (isRateLimited, loaded.IsComplete) switch
        {
            (true, true) => RateAllShortfall.RateLimited,
            (true, false) => RateAllShortfall.RateLimitedIncompleteList,
            (false, false) => RateAllShortfall.IncompleteList,
            (false, true) => null,
        };
        OnNotice(new LibraryNotice.RatedAll(rating, done, ids.Count, shortfall));
    }

    private sealed record BulkRun(Task Task, CancellationTokenSource Cancellation);
}
