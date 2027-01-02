#if DEBUG
using Microsoft.UI.Xaml;
using RutaWave.App.Components;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.NowPlaying;
using Windows.Foundation;

namespace RutaWave.App.Gallery;

/// <summary>Keeps playback and ratings in memory and writes each command in a line, so every hook can be checked.</summary>
internal sealed class GalleryHost(IStrings strings, Action<string> log) : IItemHost
{
    private readonly Dictionary<string, Rating> _ratings = [];
    private MusicItem? _current;
    private MusicItem? _pending;

    public event EventHandler? Changed;

    public IStrings Strings => strings;

    public bool IsSignedIn => true;

    public bool CanEditQueue => true;

    public bool IsPaused { get; private set; }

    public void SetPaused(bool isPaused)
    {
        IsPaused = isPaused;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void SetPending(MusicItem? item)
    {
        _pending = item;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void SetCurrent(MusicItem? item)
    {
        _current = item;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void SetRating(Track track, Rating rating) => _ratings[track.VideoId.RawValue] = rating;

    public bool IsPlaying(MusicItem item) => item == _current;

    public bool IsPending(MusicItem item) => item == _pending;

    public Rating? RatingOf(Track track) => _ratings.TryGetValue(track.VideoId.RawValue, out Rating rating) ? rating : track.Rating;

    public void Play(MusicItem item)
    {
        log($"Play: {item.CardTitle()}");
        SetCurrent(item);
    }

    public void StartRadio(Track track)
    {
        log($"Start radio: {track.Title}");
        SetCurrent(new MusicItem.TrackItem(track));
    }

    public void StartRadio(MusicItem item) => log($"Start radio: {item.CardTitle()}");

    public void Shuffle(MusicItem item) => log($"Shuffle: {item.CardTitle()}");

    public bool AllowsAccountAction(FrameworkElement anchor, string reasonKey) => true;

    public void Activate(MusicItem item) => log($"Activate: {item.CardTitle()}");

    public void Open(BrowseTarget target) => log($"Open: {target.BrowseId}");

    public void Rate(FrameworkElement anchor, Track track, Rating rating)
    {
        log($"Rate {rating}: {track.Title}");
        _ratings[track.VideoId.RawValue] = RatingOf(track) == rating ? Rating.Indifferent : rating;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Enqueue(IReadOnlyList<VideoId> songs, bool playNext) => log($"Queue {songs.Count}, next: {playNext}");

    public void AddToPlaylist(FrameworkElement anchor, IReadOnlyList<VideoId> songs, Point? position = null) =>
        log($"Add to a playlist: {songs.Count}");

    public void Prepare(MusicItem item)
    {
    }

    public void ShowMenu(FrameworkElement anchor, MusicItem item, MenuRequest? request = null)
    {
        request ??= new MenuRequest();
        ItemMenuFlyout.Show(
            ItemMenuFlyout.Make(
                ItemMenuBuilder.Build(item, request.Place ?? new ItemPlace.Plain(), new ItemMenuContext(IsSignedIn, CanEditQueue)),
                Strings,
                entry => log($"{entry.Action}: {item.CardTitle()}")),
            anchor,
            request);
    }
}
#endif
