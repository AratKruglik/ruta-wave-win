using CommunityToolkit.Mvvm.ComponentModel;
using RutaWave.Music.Catalog;
using RutaWave.Music.Lyrics;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Presentation.NowPlaying;

/// <summary>
/// The lyrics and the Related page of the last track they were asked for. Port of the macOS <c>TrackTabsModel</c>; used on the UI thread.
/// </summary>
public sealed class TrackTabsModel(TrackTabsLoader loader) : ObservableObject
{
    public TabEntry<Lyrics>? Lyrics
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public TabEntry<TimedLyrics>? TimedLyrics
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public TabEntry<BrowsePage>? Related
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public int Generation
    {
        get;
        private set => SetProperty(ref field, value);
    }

    /// <summary>Loads what is not loaded yet; never throws. So does <see cref="LoadRelatedAsync"/>.</summary>
    public Task LoadLyricsAsync(string id, CancellationToken cancellationToken = default) => Task.WhenAll(
        LoadAsync(id, () => Lyrics, entry => Lyrics = entry, () => loader.Lyrics(id, cancellationToken), cancellationToken),
        LoadAsync(id, () => TimedLyrics, entry => TimedLyrics = entry, () => loader.TimedLyrics(id, cancellationToken), cancellationToken));

    public Task LoadRelatedAsync(string id, CancellationToken cancellationToken = default) =>
        LoadAsync(id, () => Related, entry => Related = entry, () => FetchRelatedAsync(id, cancellationToken), cancellationToken);

    /// <summary>Plain lyrics decide the screen; timed lines swap in when they arrive. Plain missing waits for the timed answer.</summary>
    public TabPhase<LyricsContent> LyricsPhase(string id)
    {
        TabPhase<TimedLyrics> timed = PhaseOf(TimedLyrics, id);
        TimedLyrics? lines = (timed as TabPhase<TimedLyrics>.Loaded)?.Value;
        return PhaseOf(Lyrics, id) switch
        {
            TabPhase<Lyrics>.Loaded { Value: var plain } => new TabPhase<LyricsContent>.Loaded(new LyricsContent(plain, lines)),
            TabPhase<Lyrics>.Failed => new TabPhase<LyricsContent>.Failed(),
            TabPhase<Lyrics>.Empty when lines is not null => new TabPhase<LyricsContent>.Loaded(new LyricsContent(null, lines)),
            TabPhase<Lyrics>.Empty when timed is not TabPhase<TimedLyrics>.Loading => new TabPhase<LyricsContent>.Empty(),
            _ => new TabPhase<LyricsContent>.Loading(),
        };
    }

    public TabPhase<BrowsePage> RelatedPhase(string id) => PhaseOf(Related, id);

    /// <summary>Drops an empty or failed Related entry, so the next load fetches again instead of keeping the answer.</summary>
    public void DiscardRelated() => Related = null;

    /// <summary>A sign-in, sign-out or account switch changes what the server returns.</summary>
    public void Reset()
    {
        Lyrics = null;
        TimedLyrics = null;
        Related = null;
        Generation++;
    }

    private static TabPhase<T> PhaseOf<T>(TabEntry<T>? entry, string id) => entry?.Id == id ? entry.Phase : new TabPhase<T>.Loading();

    private async Task<BrowsePage?> FetchRelatedAsync(string id, CancellationToken cancellationToken)
    {
        try
        {
            BrowsePage page = await loader.Related(id, cancellationToken);
            return page.Shelves.Items.Count == 0 && page.About is null ? null : page;
        }
        catch (Exception ex) when (ex.GetRemoteFailure() is RemoteFailure.UnreadableResponse or RemoteFailure.NotAvailable)
        {
            return null;
        }
    }

    private async Task LoadAsync<T>(
        string id, Func<TabEntry<T>?> read, Action<TabEntry<T>> write, Func<Task<T?>> fetch, CancellationToken cancellationToken)
        where T : class
    {
        if (read() is { Phase: TabPhase<T>.Loaded or TabPhase<T>.Empty } settled && settled.Id == id)
        {
            return;
        }

        int captured = Generation;
        write(new TabEntry<T>(id, new TabPhase<T>.Loading()));
        TabPhase<T> phase;
        try
        {
            phase = await fetch() is { } value ? new TabPhase<T>.Loaded(value) : new TabPhase<T>.Empty();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            phase = new TabPhase<T>.Failed();
        }

        if (!cancellationToken.IsCancellationRequested && Generation == captured && read()?.Id == id)
        {
            write(new TabEntry<T>(id, phase));
        }
    }
}
