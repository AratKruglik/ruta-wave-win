using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using RutaWave.App.Components;
using RutaWave.App.Theme;
using RutaWave.Music.Lyrics;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.NowPlaying;
using Windows.Foundation;

namespace RutaWave.App.PlayerPage;

/// <summary>The Lyrics tab: lines that follow the song, or the plain text (macOS <c>LyricsView</c>, <c>TimedLyricsView</c>).</summary>
internal sealed partial class LyricsView : UserControl
{
    private readonly LyricsViewModel _model;
    private readonly IStrings _strings;
    private readonly List<LyricsLine> _lines = [];
    private ScrollViewer? _scroller;
    private LyricsLine? _current;
    private bool _isFollowingFrames;

    public LyricsView(LyricsViewModel model, IStrings strings)
    {
        _model = model;
        _strings = strings;
        IsTabStop = false;
        model.PropertyChanged += OnModelChanged;
        Show();
        FollowFrames();
    }

    public void Close()
    {
        _model.PropertyChanged -= OnModelChanged;
        StopFrames();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(LyricsViewModel.State) or nameof(LyricsViewModel.IsKaraoke):
                Show();
                break;
            case nameof(LyricsViewModel.CurrentLine):
                ShowCurrentLine();
                Center(isAnimated: true);
                break;
            case nameof(LyricsViewModel.Time):
                _current?.Fill(_model);
                break;
            case nameof(LyricsViewModel.IsClockRunning):
                FollowFrames();
                break;
            case nameof(LyricsViewModel.IsShown):
                Center(isAnimated: false);
                break;
        }
    }

    // ---- The clock ----

    private void FollowFrames()
    {
        if (!_model.IsClockRunning)
        {
            StopFrames();
        }
        else if (!_isFollowingFrames)
        {
            _isFollowingFrames = true;
            CompositionTarget.Rendering += OnRendering;
        }
    }

    private void StopFrames()
    {
        if (_isFollowingFrames)
        {
            _isFollowingFrames = false;
            CompositionTarget.Rendering -= OnRendering;
        }
    }

    private void OnRendering(object? sender, object e) => _model.Tick();

    // ---- The states ----

    private void Show()
    {
        _lines.Clear();
        _current = null;
        _scroller = null;
        Content = _model.State switch
        {
            TabPhase<LyricsContent>.Loaded { Value.Timed: { } timed } => MakeTimed(timed),
            TabPhase<LyricsContent>.Loaded { Value.Plain: { } plain } => MakePlain(plain),
            TabPhase<LyricsContent>.Failed =>
                new LoadErrorView(_strings.GetString(StringKeys.CouldntLoadLyrics), _strings, isOnline: true, _model.Retry),
            TabPhase<LyricsContent>.Loading => Skeleton.Lyrics(),
            _ => new PanelMessage(_strings.GetString(StringKeys.LyricsArentAvailable)),
        };
        ShowCurrentLine();
        Center(isAnimated: false);
    }

    private static Grid MakePlain(Lyrics lyrics)
    {
        TextBlock text = new()
        {
            Text = lyrics.Text,
            Style = AppResources.Style("LyricsTextStyle"),
            Foreground = AppResources.Get<Brush>("TextPrimaryBrush"),
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true,
        };
        return WithFade(MakeScroller(text, lyrics.Source));
    }

    private Grid MakeTimed(TimedLyrics lyrics)
    {
        StackPanel lines = new()
        {
            Spacing = AppResources.Get<double>("Space16"),
            // One tab stop; the arrows go from line to line.
            TabFocusNavigation = KeyboardNavigationMode.Once,
            XYFocusKeyboardNavigation = XYFocusKeyboardNavigationMode.Enabled,
        };
        foreach (TimedLyrics.Line line in lyrics.Lines)
        {
            LyricsLine view = new(line, _model.IsKaraoke, _model.Seek);
            _lines.Add(view);
            lines.Children.Add(view);
        }

        lines.GettingFocus += (_, e) => EnterAtCurrentLine(lines, e);
        _scroller = MakeScroller(lines, lyrics.Source);
        // Other line breaks move the current line.
        _scroller.SizeChanged += (_, _) => Center(isAnimated: false);
        Grid body = WithFade(_scroller);
        if (!_model.IsKaraoke || lyrics.Timing != TimedLyrics.TimingKind.Estimated)
        {
            return body;
        }

        TextBlock estimated = new()
        {
            Text = _strings.GetString(StringKeys.EstimatedTiming),
            Style = AppResources.Style("CaptionTextStyle"),
            Foreground = AppResources.Get<Brush>("TextTertiaryBrush"),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        ToolTipService.SetToolTip(estimated, _strings.GetString(StringKeys.WordTimingIsEstimatedFromLineTiming));
        Grid page = new() { RowSpacing = AppResources.Get<double>("Space12") };
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition());
        Grid.SetRow(body, 1);
        page.Children.Add(estimated);
        page.Children.Add(body);
        return page;
    }

    private static ScrollViewer MakeScroller(FrameworkElement text, string? source)
    {
        StackPanel content = new()
        {
            Spacing = AppResources.Get<double>("Space24"),
            Padding = new Thickness(0, 0, 0, AppResources.Get<double>("LyricsBottomFadeHeight") + AppResources.Get<double>("Space24")),
            Children = { text },
        };
        if (source is not null)
        {
            content.Children.Add(new TextBlock
            {
                Text = source,
                Style = AppResources.Style("CaptionTextStyle"),
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true,
            });
        }

        return new ScrollViewer
        {
            Content = content,
            HorizontalScrollMode = ScrollMode.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
    }

    /// <summary>The last line never meets a hard edge above the player bar.</summary>
    private static Grid WithFade(ScrollViewer scroller) => new()
    {
        Children =
        {
            scroller,
            new Rectangle
            {
                Height = AppResources.Get<double>("LyricsBottomFadeHeight"),
                VerticalAlignment = VerticalAlignment.Bottom,
                Fill = AppResources.Get<Brush>("LyricsFadeBrush"),
                IsHitTestVisible = false,
            },
        },
    };

    // ---- The current line ----

    private void ShowCurrentLine()
    {
        LyricsLine? current = _model.CurrentLine is { } index && index < _lines.Count ? _lines[index] : null;
        if (!ReferenceEquals(current, _current))
        {
            _current?.IsCurrent = false;
            _current = current;
            _current?.IsCurrent = true;
        }

        _current?.Fill(_model);
    }

    /// <summary>Tab comes to the line that is sung, so the list does not jump to its start.</summary>
    private void EnterAtCurrentLine(StackPanel lines, GettingFocusEventArgs e)
    {
        bool isInside = e.OldFocusedElement is LyricsLine old && lines.Children.Contains(old);
        bool isTab = e.Direction is FocusNavigationDirection.Next or FocusNavigationDirection.Previous;
        if (isTab && !isInside && _current is not null)
        {
            _ = e.TrySetNewFocusedElement(_current);
        }
    }

    /// <summary>Waits for the layout: the line has just changed its size, or the tab has just come into sight.</summary>
    private void Center(bool isAnimated)
    {
        if (_scroller is null || _current is null || !_model.IsShown)
        {
            return;
        }

        _ = DispatcherQueue.TryEnqueue(() =>
        {
            if (_scroller is not { Content: UIElement content } scroller || _current is not { } line || !_model.IsShown)
            {
                return;
            }

            scroller.UpdateLayout();
            double top = line.TransformToVisual(content).TransformPoint(new Point()).Y;
            _ = scroller.ChangeView(
                null,
                Math.Max(top - ((scroller.ViewportHeight - line.ActualHeight) / 2), 0),
                null,
                disableAnimation: !isAnimated || !MotionHelper.AreAnimationsEnabled);
        });
    }
}
