using CommunityToolkit.Mvvm.ComponentModel;
using RutaWave.Music.Catalog;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.Shell;

namespace RutaWave.Presentation.Search;

/// <summary>The search field and the list under it. Port of the macOS <c>SearchFieldModel</c>; used on the UI thread.</summary>
/// <param name="pageId">The session's channel; <see langword="null"/> is the personal profile.</param>
/// <param name="delay">Waits out the debounce; <see cref="Task.Delay(TimeSpan, CancellationToken)"/> unless given.</param>
public sealed class SearchFieldViewModel(
    SearchLoader loader,
    Func<bool> isSignedIn,
    Func<string?> pageId,
    ToastCenter toasts,
    IStrings strings,
    Func<TimeSpan, CancellationToken, Task>? delay = null) : ObservableObject
{
    public const int HistoryLimit = 7;

    public static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(150);

    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;
    private readonly List<SearchHistoryEntry> _history = [];
    private readonly HashSet<string> _pendingRemovals = [];
    private IReadOnlyList<string> _queries = [];
    private IReadOnlyList<MusicItem> _items = [];
    private int _generation;
    private int _identityGeneration;

    public string Text
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(SuggestKey));
            }
        }
    } = "";

    public IReadOnlyList<SearchFieldRow> Rows
    {
        get;
        private set
        {
            if (!field.SequenceEqual(value))
            {
                field = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsDropdownVisible));
            }
        }
    } = [];

    public bool IsOpen
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(SuggestKey));
                OnPropertyChanged(nameof(IsDropdownVisible));
            }
        }
    }

    /// <summary>The index of the row the arrow keys are on.</summary>
    public int? Highlighted
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public bool IsDropdownVisible => IsOpen && Rows.Count > 0;

    /// <summary>The field calls <see cref="SuggestAsync"/> whenever this changes, and cancels the call before.</summary>
    public SuggestKey SuggestKey => new(Text, IsOpen);

    public void Edit(string text)
    {
        if (text != Text)
        {
            Highlighted = null;
            _generation++;
            Text = text;
            IsOpen = true;
        }
    }

    /// <summary>Loads the rows for the text; never throws, and an error only empties the list.</summary>
    public async Task SuggestAsync(CancellationToken cancellationToken = default)
    {
        if (!IsOpen)
        {
            return;
        }

        int captured = _generation;
        string input = Text.Trim();
        if (input.Length == 0 && !isSignedIn())
        {
            ClearRows();
            return;
        }

        try
        {
            if (input.Length > 0)
            {
                await _delay(Debounce, cancellationToken);
                if (cancellationToken.IsCancellationRequested || _generation != captured)
                {
                    return;
                }
            }

            SearchSuggestions suggestions = await loader.Suggestions(input, cancellationToken);
            if (cancellationToken.IsCancellationRequested || _generation != captured)
            {
                return;
            }

            _history.Clear();
            _history.AddRange(suggestions.History);
            _queries = suggestions.Queries;
            _items = suggestions.Items;
            RebuildRows();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!cancellationToken.IsCancellationRequested && _generation == captured)
            {
                ClearRows();
            }
        }
    }

    /// <summary>Gaining focus never opens the list: focus also returns after a flyout or a dialog closes.</summary>
    public void FocusChanged(bool isFocused)
    {
        if (!isFocused)
        {
            Close();
        }
    }

    public void Open() => IsOpen = true;

    public void MoveHighlight(int delta)
    {
        IsOpen = true;
        if (Rows.Count > 0)
        {
            Highlighted = Highlighted is { } current ? (current + delta + Rows.Count) % Rows.Count
                : delta > 0 ? 0
                : Rows.Count - 1;
        }
    }

    /// <summary>Runs the highlighted row, or the text; <see langword="null"/> when there is neither.</summary>
    public SearchFieldAction? Submit()
    {
        if (Highlighted is { } index && index < Rows.Count)
        {
            return Activate(Rows[index]);
        }

        string trimmed = Text.Trim();
        if (trimmed.Length == 0)
        {
            return null;
        }

        Close();
        return new SearchFieldAction.Search(trimmed);
    }

    public SearchFieldAction Activate(SearchFieldRow row)
    {
        Close();
        switch (row)
        {
            case SearchFieldRow.History { Entry.Query: var query }:
                Text = query;
                return new SearchFieldAction.Search(query);
            case SearchFieldRow.Query { Text: var query }:
                Text = query;
                return new SearchFieldAction.Search(query);
            case SearchFieldRow.Item { Value: var item }:
                return item.ToRoute() is { } route ? new SearchFieldAction.Open(route)
                    : item is MusicItem.TrackItem { Value: var track } ? new SearchFieldAction.Radio(track)
                    : new SearchFieldAction.Play(item);
            default:
                throw new ArgumentOutOfRangeException(nameof(row));
        }
    }

    /// <summary>Esc closes the list, then clears the text; <see langword="false"/> means the field gives up focus.</summary>
    public bool Escape()
    {
        if (IsDropdownVisible)
        {
            Close();
            return true;
        }

        if (Text.Length == 0)
        {
            return false;
        }

        Close();
        Text = "";
        return true;
    }

    /// <summary>The row goes at once and comes back with a toast when the server refuses.</summary>
    public void Remove(SearchHistoryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        int index = _history.IndexOf(entry);
        if (index >= 0 && _pendingRemovals.Add(entry.FeedbackToken))
        {
            _history.RemoveAt(index);
            RebuildRows();
            _ = RemoveAsync(entry, index, _identityGeneration);
        }
    }

    public void Close()
    {
        IsOpen = false;
        Highlighted = null;
        _generation++;
    }

    /// <summary>A press anywhere in the window.</summary>
    public void PointerPressed(bool isOnField)
    {
        if (isOnField)
        {
            Open();
        }
        else if (IsOpen)
        {
            Close();
        }
    }

    /// <summary>The query of the page on screen, or nothing.</summary>
    public void ShowQuery(string query)
    {
        Close();
        Text = query;
    }

    /// <summary>Called when the content identity changes.</summary>
    public void Reset()
    {
        _identityGeneration++;
        _pendingRemovals.Clear();
        ClearRows();
        Close();
        Text = "";
    }

    private async Task RemoveAsync(SearchHistoryEntry entry, int index, int identity)
    {
        Exception? failure = null;
        try
        {
            await loader.Feedback(entry.FeedbackToken, pageId());
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            failure = ex;
        }

        // A session that now acts as another channel sends nothing and has reset this model.
        if (_identityGeneration != identity)
        {
            return;
        }

        _pendingRemovals.Remove(entry.FeedbackToken);
        _history.RemoveAll(other => other.FeedbackToken == entry.FeedbackToken);
        if (failure is not null)
        {
            _history.Insert(Math.Min(index, _history.Count), entry);
        }

        RebuildRows();
        if (failure is not null)
        {
            toasts.ShowFailure(strings.GetString(StringKeys.CouldntRemoveTheSearch), failure);
        }
    }

    private void ClearRows()
    {
        _history.Clear();
        _queries = [];
        _items = [];
        RebuildRows();
    }

    private void RebuildRows()
    {
        Highlighted = null;
        Rows =
        [
            .. _history.Where(entry => !_pendingRemovals.Contains(entry.FeedbackToken)).Take(HistoryLimit)
                .Select(entry => new SearchFieldRow.History(entry)),
            .. _queries.Select(query => new SearchFieldRow.Query(query)),
            .. _items.Select(item => new SearchFieldRow.Item(item)),
        ];
    }
}
