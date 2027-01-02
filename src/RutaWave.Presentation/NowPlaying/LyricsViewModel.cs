using System.ComponentModel;
using RutaWave.AppSettings;
using RutaWave.Music.Lyrics;

namespace RutaWave.Presentation.NowPlaying;

/// <summary>The Lyrics tab: the text, the line being sung and how much of each word is (macOS <c>LyricsView</c>, <c>TimedLyricsView</c>).</summary>
public sealed class LyricsViewModel : TrackTabViewModel<LyricsContent>
{
    private readonly Preferences _preferences;
    private readonly TimeProvider _timeProvider;

    /// <summary>The player's last report; the clock runs on from it.</summary>
    private (double Elapsed, DateTimeOffset At) _anchor;

    public LyricsViewModel(NowPlayingViewModel nowPlaying, TrackTabsModel tabs, Preferences preferences, TimeProvider? timeProvider = null)
        : base(nowPlaying, tabs, details => details.LyricsBrowseId, tabs.LyricsPhase, tabs.LoadLyricsAsync)
    {
        _preferences = preferences;
        _timeProvider = timeProvider ?? TimeProvider.System;
        IsKaraoke = preferences.KaraokeEnabled;
        SetAnchor();
        nowPlaying.PropertyChanged += OnNowPlayingChanged;
        preferences.Changed += OnPreferenceChanged;
        Follow();
        UpdateClock();
    }

    public TimedLyrics? Timed => (State as TabPhase<LyricsContent>.Loaded)?.Value.Timed;

    /// <summary>The words fill as they are sung.</summary>
    public bool IsKaraoke
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(IsTimingEstimated));
            }
        }
    }

    public bool IsTimingEstimated => IsKaraoke && Timed is { Timing: TimedLyrics.TimingKind.Estimated };

    /// <summary>While it runs, the view calls <see cref="Tick"/> with every frame.</summary>
    public bool IsClockRunning
    {
        get;
        private set => SetProperty(ref field, value);
    }

    /// <summary>The position in the song, in seconds.</summary>
    public double Time
    {
        get;
        private set => SetProperty(ref field, value);
    }

    /// <summary>The index of the line being sung; <see langword="null"/> before the first one.</summary>
    public int? CurrentLine
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public void Tick()
    {
        Time = TimeText.ExtrapolatedElapsed(_anchor.Elapsed, _anchor.At, _timeProvider.GetUtcNow(), IsClockRunning);
        CurrentLine = Timed?.LineIndexAt(Time);
    }

    /// <summary>The share of the word sung by now, 0...1.</summary>
    /// <param name="isStepped">The word fills at once, for when animations are off.</param>
    public double ProgressOf(TimedLyrics.Word word, bool isStepped)
    {
        double progress = word.ProgressAt(Time);
        return isStepped ? Math.Ceiling(progress) : progress;
    }

    /// <summary>An ad has no lines to go to.</summary>
    public void Seek(double seconds)
    {
        if (!NowPlaying.IsAd)
        {
            NowPlaying.Seek(seconds);
        }
    }

    protected override void Dispose(bool disposing)
    {
        NowPlaying.PropertyChanged -= OnNowPlayingChanged;
        _preferences.Changed -= OnPreferenceChanged;
        base.Dispose(disposing);
    }

    private protected override void OnStateChanged()
    {
        OnPropertyChanged(nameof(IsTimingEstimated));
        UpdateClock();
    }

    private void OnNowPlayingChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(NowPlayingViewModel.Elapsed) or nameof(NowPlayingViewModel.ShowsPlay):
                SetAnchor();
                UpdateClock();
                break;
            case nameof(NowPlayingViewModel.IsAd) or nameof(NowPlayingViewModel.ShowsSpinner):
                UpdateClock();
                break;
        }
    }

    private void OnPreferenceChanged(object? sender, string key)
    {
        if (key == Preferences.Keys.KaraokeEnabled)
        {
            IsKaraoke = _preferences.KaraokeEnabled;
            UpdateClock();
        }
    }

    private void SetAnchor()
    {
        if (!NowPlaying.IsAd)
        {
            _anchor = (NowPlaying.Elapsed, _timeProvider.GetUtcNow());
        }
    }

    private void UpdateClock()
    {
        IsClockRunning = IsShown && IsKaraoke && Timed is not null
            && !NowPlaying.Player.IsPaused && !NowPlaying.IsAd && !NowPlaying.Player.IsBuffering;
        Tick();
    }
}
