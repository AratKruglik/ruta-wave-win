using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.NowPlaying;

namespace RutaWave.Presentation.Components;

/// <summary>The selectable rows of one list and what is selected in it (the macOS <c>.trackSelection</c> modifier without its view).</summary>
public sealed class TrackListSelection(SelectionScope scope)
{
    private readonly TrackSelection _selection = new();

    /// <summary>Another selection or other rows.</summary>
    public event EventHandler? Changed;

    /// <summary>A click: the list takes the keyboard focus.</summary>
    public event EventHandler? FocusRequested;

    public IReadOnlyList<Track> Songs { get; private set; } = [];

    /// <summary>The row of <see cref="Songs"/> at the same index.</summary>
    public IReadOnlyList<string> Keys { get; private set; } = [];

    public int Count => _selection.Count;

    public string? ActiveCursor => _selection.ActiveCursor;

    /// <summary>The row under the pointer when the last drag began.</summary>
    public string? DraggedKey { get; private set; }

    public IReadOnlyList<string> SelectedKeys => _selection.OrderedIn(Keys);

    public IReadOnlyList<Track> SelectedSongs => [.. Songs.Where((_, i) => _selection.Contains(Keys[i]))];

    /// <summary>A song YouTube no longer plays can be selected, to remove it, but goes nowhere else.</summary>
    public IReadOnlyList<Track> QueueableSongs => [.. SelectedSongs.Where(song => song.IsAvailable)];

    public bool IsSelected(string key) => _selection.Contains(key);

    /// <param name="keys">For rows that are not told apart by <c>RowKey</c>; unique.</param>
    public void Show(IReadOnlyList<Track> songs, IReadOnlyList<string>? keys = null)
    {
        Songs = songs;
        Keys = keys ?? TrackSelection.DistinctKeys(songs.Select(song => song.RowKey()));
        int count = Count;
        _selection.Retain(Keys);
        if (Count != count)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Selects what the click selects. Playing is left to the caller.</summary>
    public RowClick Click(string key, bool isCtrl, bool isShift, bool isMouse, int clickCount)
    {
        RowClick click = RowClicks.Decide(isCtrl, isShift, isMouse, clickCount);
        switch (click)
        {
            case RowClick.SelectOnly:
                Change(() => _selection.SelectOnly(key));
                break;
            case RowClick.Toggle:
                Toggle(key);
                break;
            case RowClick.Extend:
                Change(() => _selection.ExtendTo(key, Keys));
                break;
        }

        if (isMouse)
        {
            FocusRequested?.Invoke(this, EventArgs.Empty);
        }

        return click;
    }

    public void Toggle(string key) => Change(() => _selection.Toggle(key));

    public void SelectAll() => Change(() => _selection.SelectAll(Keys));

    public void Clear() => Change(_selection.Clear);

    /// <inheritdoc cref="TrackSelection.Move"/>
    public string? Move(bool isUp, bool isExtending)
    {
        string? cursor = null;
        Change(() => cursor = _selection.Move(isUp, isExtending, Keys));
        return cursor;
    }

    /// <inheritdoc cref="TrackSelection.BlockMove"/>
    public (int From, int To)? BlockMove(bool isUp) => _selection.BlockMove(Keys, isUp);

    /// <summary>A selected row drags the whole selection, any other row itself.</summary>
    /// <param name="key">The row under the pointer.</param>
    /// <param name="sourcePlaylistId">The browse id of the user's own playlist these rows are in.</param>
    public TrackDrag? DragOf(string key, string? sourcePlaylistId)
    {
        DraggedKey = key;
        Track[] songs = [.. (IsSelected(key) ? SelectedSongs : Songs.Where((_, i) => Keys[i] == key)).Take(TrackDrag.MaxRows)];
        return songs.Length == 0
            ? null
            : new TrackDrag(
                new EquatableList<string>(songs.Select(song => song.VideoId.RawValue)),
                SourcePlaylistId: sourcePlaylistId,
                SetVideoIds: new EquatableList<string>(songs.Select(song => song.PlaylistSetVideoId).OfType<string>()));
    }

    private void Change(Action change)
    {
        change();
        if (!_selection.IsEmpty)
        {
            scope.Claim(this, Clear);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }
}
