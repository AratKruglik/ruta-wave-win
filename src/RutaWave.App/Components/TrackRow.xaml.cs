using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using RutaWave.App.Theme;
using RutaWave.Music.Catalog;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.NowPlaying;
using Windows.Foundation;
using Windows.System;
using Windows.UI.ViewManagement;

namespace RutaWave.App.Components;

/// <summary>
/// A track in a list. In a list with a selection a click selects, a double click or Enter plays, and a selected row drags the whole selection.
/// </summary>
public sealed partial class TrackRow : ItemControl
{
    private const string LeavesSpaceTag = "LeavesSpace";

    private static readonly UISettings UiSettings = new();

    private Track? _track;
    private MusicItem? _item;
    private TrackRowOptions _options = new(TrackRowDensity.Compact);

    private PointerDeviceType? _pressedBy;
    private long? _lastMouseClick;

    public TrackRow()
    {
        InitializeComponent();
        // The button marks the press as handled.
        RowButton.AddHandler(PointerPressedEvent, new PointerEventHandler((_, e) => _pressedBy = e.Pointer.PointerDeviceType), handledEventsToo: true);
        ItemMenuFlyout.OnContextRequested(this, position => ShowMenu(position is null ? RowButton : this, position));
        ItemDrag.SetSource(this, MakeDrag);
    }

    /// <summary>A row that plays on a double click does nothing on Space, which then plays or pauses as elsewhere.</summary>
    internal static bool LeavesSpace(object? focused) => focused is Button { Tag: LeavesSpaceTag };

    /// <summary>The row that has the element, such as the focused button of one.</summary>
    internal static TrackRow? Around(object? element)
    {
        for (DependencyObject? part = element as DependencyObject; part is not null; part = VisualTreeHelper.GetParent(part))
        {
            if (part is TrackRow row)
            {
                return row;
            }
        }

        return null;
    }

    /// <summary>The key of the row in the list; <see langword="null"/> for a row of another list.</summary>
    internal string? KeyIn(TrackListSelection list) => ReferenceEquals(Selection, list) ? _options.Key : null;

    internal void FocusRow() => RowButton.Focus(FocusState.Keyboard);

    internal void Show(Track track, TrackRowOptions options, IItemHost host)
    {
        Attach(host, options.List);
        _track = track;
        _item = new MusicItem.TrackItem(track);
        _options = options;
        _lastMouseClick = null;
        RowButton.Tag = options.List is null ? null : LeavesSpaceTag;
        RowButton.AllowFocusOnInteraction = options.List is not null;

        bool isNumbered = options.Density == TrackRowDensity.Numbered;
        double thumb = AppResources.Get<double>(isNumbered ? "RowThumbCompactSize" : "RowThumbSize");
        Height = AppResources.Get<double>(options.Density switch
        {
            TrackRowDensity.Compact => "RowHeightCompact",
            TrackRowDensity.Detailed => "RowHeightDetailed",
            _ => "RowHeightNumbered",
        });
        Root.Opacity = track.IsAvailable ? 1 : AppResources.Get<double>("UnavailableOpacity");
        // A song that no longer plays can still be selected, to remove it.
        RowButton.IsEnabled = track.IsAvailable || options.List is not null;

        Rank.Visibility = VisibleIf(isNumbered);
        Rank.Show(options.Number ?? track.Rank?.Position, track.Rank?.Trend, host.Strings);
        Cover.Visibility = VisibleIf(options.ShowsArtwork);
        if (options.ShowsArtwork)
        {
            Artwork.Show(track.ThumbnailUrl, thumb, thumb, AppResources.Get<double>("RadiusThumb"));
        }

        TitleText.Text = track.Title;
        bool isCompact = options.Density == TrackRowDensity.Compact;
        TitleText.MaxLines = isCompact ? 2 : 1;
        TitleText.TextWrapping = isCompact ? TextWrapping.Wrap : TextWrapping.NoWrap;
        Badge.Visibility = VisibleIf(track.IsExplicit);
        ShowArtists(track, host);

        bool showsAlbum = options.Density == TrackRowDensity.Detailed && track.Album is not null;
        AlbumColumn.Width = showsAlbum ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        AlbumLink.Visibility = VisibleIf(showsAlbum);
        if (showsAlbum)
        {
            AlbumLink.Show([track.Album!], TrackRowText.ArtistSeparator, host.Open);
        }

        DurationText.Text = track.Duration is { } duration ? TimeText.FormatDuration(duration.TotalSeconds) : "";
        UpdateState();
        UpdateControls();
    }

    private protected override void UpdateState()
    {
        if (_track is not { } track || _item is not { } item || Host is not { } host)
        {
            return;
        }

        bool isCurrent = IsCurrent(track, item, host);
        bool isPending = host.IsPending(item);
        bool isLiked = host.IsSignedIn && host.RatingOf(track) == Rating.Like;
        bool isSelected = IsSelected;
        LikedMark.Opacity = isLiked ? 1 : 0;
        SelectedFill.Visibility = VisibleIf(isSelected);
        Rank.ShowPlaying(isCurrent && !_options.ShowsArtwork, host.IsPaused);
        UpdateOverlay(isCurrent, isPending, host.IsPaused);
        AutomationProperties.SetName(RowButton, ItemAccessibility.TrackName(
            track,
            _options.Density,
            new TrackRowState(_options.Number, isLiked, isCurrent, host.IsPaused),
            host.Strings,
            _options.HiddenArtistId));
        AutomationProperties.SetItemStatus(RowButton, isSelected ? host.Strings.GetString(StringKeys.Selected) : "");
        UpdateActions();
    }

    private protected override void UpdateControls()
    {
        Fade(HoverFill, IsHovering);
        ToolTipService.SetToolTip(RowButton, TitleText.IsTextTrimmed ? TitleText.Text : null);
        if (_track is { } track && _item is { } item && Host is { } host)
        {
            UpdateOverlay(IsCurrent(track, item, host), host.IsPending(item), host.IsPaused);
        }

        UpdateActions();
    }

    private bool IsSelected => _options.List?.IsSelected(_options.Key) == true;

    private bool IsCurrent(Track track, MusicItem item, IItemHost host) => _options.IsCurrent?.Invoke(track) ?? host.IsPlaying(item);

    private void ShowArtists(Track track, IItemHost host)
    {
        if (TrackRowText.LinkedArtists(track, _options.HiddenArtistId) is { } artists)
        {
            Artists.Show(artists, TrackRowText.ArtistSeparator, host.Open);
            Artists.Visibility = Visibility.Visible;
            ArtistText.Visibility = Visibility.Collapsed;
            return;
        }

        Artists.Visibility = Visibility.Collapsed;
        ArtistText.Text = TrackRowText.ArtistLine(track, _options.Density, _options.HiddenArtistId) ?? "";
        ArtistText.Visibility = VisibleIf(ArtistText.Text.Length > 0);
    }

    private void UpdateOverlay(bool isCurrent, bool isPending, bool isPaused)
    {
        // Without a cover the mark takes the place of the number, and only the play button covers it.
        bool showsMark = _options.ShowsArtwork;
        bool offersPlay = IsHovering && _track is { IsAvailable: true } && (_options.OnPlay is null || Host?.CanEditQueue == true);
        PlaybackOverlayKind kind = isPending && showsMark ? PlaybackOverlayKind.Loading
            : isCurrent && showsMark ? PlaybackOverlayKind.Playing
            : offersPlay && !isCurrent && !isPending ? PlaybackOverlayKind.Play
            : PlaybackOverlayKind.None;
        if (Overlay is null)
        {
            if (kind == PlaybackOverlayKind.None)
            {
                return;
            }

            _ = FindName(nameof(Overlay));
            Overlay!.PlayRequested += (_, _) => Play();
        }

        Grid.SetColumn(Overlay, showsMark ? 1 : 0);
        Overlay.Width = showsMark ? Artwork.Width : AppResources.Get<double>("RankColumnWidth");
        Overlay.Height = AppResources.Get<double>(_options.Density == TrackRowDensity.Numbered ? "RowThumbCompactSize" : "RowThumbSize");
        Overlay.Show(kind, isPaused, hidesContent: !showsMark);
    }

    private void UpdateActions()
    {
        if (_track is not { } track || Host is not { } host)
        {
            return;
        }

        bool isShown = ShowsControls || IsSelected;
        if (Actions is null)
        {
            if (!isShown)
            {
                return;
            }

            _ = FindName(nameof(Actions));
        }

        Actions!.Visibility = VisibleIf(isShown);
        if (isShown)
        {
            Actions.Show(track, host, _options.List, _options.Key, () => ShowMenu(Actions.Menu, position: null));
        }
    }

    private void Play()
    {
        if (_track is not { IsAvailable: true } track || _item is not { } item)
        {
            return;
        }

        if (_options.OnPlay is { } onPlay)
        {
            onPlay();
        }
        else if (_options.StartsRadio)
        {
            Host?.StartRadio(track);
        }
        else
        {
            Host?.Play(item);
        }
    }

    private void ShowMenu(FrameworkElement anchor, Point? position)
    {
        if (_item is { } item)
        {
            // The button of the menu may be gone when the menu closes, and the focus comes back to the row.
            _ = RowButton.Focus(FocusState.Programmatic);
            Host?.ShowMenu(anchor, item, new MenuRequest(_options.Place, _options.OnAction, position));
        }
    }

    private TrackDrag? MakeDrag() =>
        _options.List is { } list ? list.DragOf(_options.Key, _options.SourcePlaylistId)
        : _item is { } item ? TrackDrag.Of(item)
        : null;

    private void OnRowClick(object sender, RoutedEventArgs e)
    {
        bool isMouse = _pressedBy is PointerDeviceType.Mouse or PointerDeviceType.Touchpad or PointerDeviceType.Pen;
        _pressedBy = null;
        if (_options.List is not { } list)
        {
            Play();
            return;
        }

        long now = Environment.TickCount64;
        bool isDouble = isMouse && now - _lastMouseClick <= UiSettings.DoubleClickTime;
        _lastMouseClick = isMouse && !isDouble ? now : null;
        if (list.Click(
            _options.Key,
            ModifierKeys.IsDown(VirtualKey.Control),
            ModifierKeys.IsDown(VirtualKey.Shift),
            isMouse,
            isDouble ? 2 : 1) == RowClick.Play)
        {
            Play();
        }
    }

    private void OnRowPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        // A press that ended outside the row never became a click.
        _pressedBy = null;
        e.Handled = _options.List is not null && e.Key == VirtualKey.Space;
    }
}
