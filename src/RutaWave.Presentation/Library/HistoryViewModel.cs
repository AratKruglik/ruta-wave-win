using CommunityToolkit.Mvvm.ComponentModel;
using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Shell;

namespace RutaWave.Presentation.Library;

/// <summary>What was played, by day. Port of the macOS <c>HistoryModel</c>; used on the UI thread.</summary>
/// <param name="pageId">The channel this model's tokens are fetched under; <see langword="null"/> is the personal profile.</param>
public sealed class HistoryViewModel(LibraryLoader loader, ToastCenter toasts, IStrings strings, string? pageId) : ObservableObject
{
    private readonly HashSet<string> _hidden = [];

    /// <summary>Removals the server has not answered yet.</summary>
    private readonly HashSet<string> _pending = [];
    private readonly HashSet<string> _sending = [];
    private HistoryState _loaded = new HistoryState.Loading();
    private int _pendingEpoch;
    private int _attempt;
    private int _generation;
    private bool _lastLoadFailed;
    private bool _isRetired;

    /// <summary>Bumped by a removal, so a refresh that started before it cannot bring the row back.</summary>
    private int _removals;

    /// <summary>Without the rows being removed.</summary>
    public HistoryState State
    {
        get;
        private set => SetProperty(ref field, value);
    } = new HistoryState.Loading();

    /// <summary>A new key asks the page for another load.</summary>
    public int LoadKey => _attempt;

    /// <summary>
    /// Every visit refreshes; a pending removal waits, because a new response can carry new tokens for its rows. Never throws.
    /// </summary>
    /// <param name="notBefore">Holds the answer back until the push animation is over.</param>
    public async Task LoadAsync(Task? notBefore = null, CancellationToken cancellationToken = default)
    {
        if (_isRetired)
        {
            return;
        }

        ReleaseDropped();
        if (_pending.Count > 0)
        {
            return;
        }

        int captured = _generation;
        int knownRemovals = _removals;
        if (_loaded is HistoryState.Failed)
        {
            SetLoaded(new HistoryState.Loading());
        }

        try
        {
            EquatableList<HistoryDay> days = [.. (await loader.History(cancellationToken)).Where(day => day.Entries.Count > 0)];
            if (notBefore is not null)
            {
                await notBefore;
            }

            if (cancellationToken.IsCancellationRequested || _generation != captured || _removals != knownRemovals)
            {
                return;
            }

            SetLoaded(days.Count == 0 ? new HistoryState.Empty() : new HistoryState.Loaded(days));
            _lastLoadFailed = false;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (cancellationToken.IsCancellationRequested || _generation != captured)
            {
                return;
            }

            if (_loaded is HistoryState.Loaded or HistoryState.Empty)
            {
                _lastLoadFailed = true;
            }
            else
            {
                SetLoaded(new HistoryState.Failed());
            }
        }
    }

    public void Retry()
    {
        _attempt++;
        OnPropertyChanged(nameof(LoadKey));
    }

    /// <summary>Called when the network comes back.</summary>
    public void ReloadIfFailed()
    {
        if (_loaded is HistoryState.Failed || _lastLoadFailed)
        {
            Retry();
        }
    }

    /// <summary>
    /// Hides the rows at once and sends one request when the toast closes; Undo drops it. The client refuses the request when the
    /// session is no longer the channel this model was made for, so the tokens never go out with another account or channel.
    /// </summary>
    public void Remove(IReadOnlyList<HistoryEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (_isRetired)
        {
            return;
        }

        ReleaseDropped();
        string[] tokens = [.. entries.Select(entry => entry.FeedbackToken).OfType<string>().Where(token => !_hidden.Contains(token))];
        if (tokens.Length == 0)
        {
            return;
        }

        _hidden.UnionWith(tokens);
        _pending.UnionWith(tokens);
        _removals++;
        int captured = _generation;
        Publish();
        toasts.Show(
            tokens.Length == 1
                ? strings.GetString(StringKeys.RemovedFromHistory)
                : strings.Plural(StringKeys.RemovedCountFromHistory, tokens.Length, tokens.Length),
            strings.GetString(StringKeys.RemoveFromHistoryTitle),
            this,
            new UndoStep(() =>
            {
                Release(tokens);
                return null;
            }),
            () => SendAsync(tokens, captured));
    }

    /// <summary>Retires the model: nothing of an earlier identity is loaded or sent again.</summary>
    public void CancelInFlight()
    {
        _isRetired = true;
        _generation++;
        _hidden.Clear();
        Publish();
    }

    /// <summary><see cref="ToastCenter.Reset"/> drops a removal without sending it, so its rows come back.</summary>
    private void ReleaseDropped()
    {
        if (_pendingEpoch != toasts.Epoch)
        {
            _pendingEpoch = toasts.Epoch;
            Release([.. _pending.Except(_sending)]);
        }
    }

    private void Release(string[] tokens)
    {
        _hidden.ExceptWith(tokens);
        _pending.ExceptWith(tokens);
        Publish();
    }

    private async Task SendAsync(string[] tokens, int captured)
    {
        if (_generation != captured)
        {
            return;
        }

        _sending.UnionWith(tokens);
        try
        {
            await loader.Feedback(tokens, pageId);
            if (_generation == captured)
            {
                _pending.ExceptWith(tokens);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (_generation == captured && ex.GetRemoteFailure() != RemoteFailure.IdentityChanged)
            {
                Release(tokens);
                toasts.ShowFailure(strings.GetString(StringKeys.CouldntRemoveFromHistory), ex);
            }
        }
        finally
        {
            _sending.ExceptWith(tokens);
        }
    }

    private void SetLoaded(HistoryState state)
    {
        _loaded = state;
        Publish();
    }

    private void Publish()
    {
        if (_loaded is not HistoryState.Loaded { Days: var days } || _hidden.Count == 0)
        {
            State = _loaded;
            return;
        }

        EquatableList<HistoryDay> visible =
        [
            .. days
                .Select(day => day with
                {
                    Entries = [.. day.Entries.Where(entry => entry.FeedbackToken is not { } token || !_hidden.Contains(token))],
                })
                .Where(day => day.Entries.Count > 0),
        ];
        State = visible.Count == 0 ? new HistoryState.Empty() : new HistoryState.Loaded(visible);
    }
}
