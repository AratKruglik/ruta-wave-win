using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using RutaWave.App.Theme;
using RutaWave.Music.Catalog;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.NowPlaying;

namespace RutaWave.App.Components;

/// <summary>A podcast episode: plays on a click. No drag, selection or ratings.</summary>
public sealed partial class EpisodeRow : ItemControl
{
    private Episode? _episode;
    private MusicItem? _item;

    public EpisodeRow()
    {
        InitializeComponent();
        ItemMenuFlyout.OnContextRequested(this, position =>
        {
            if (_item is { } item)
            {
                Host?.ShowMenu(position is null ? RowButton : this, item, new MenuRequest(Position: position));
            }
        });
    }

    internal void Show(Episode episode, IItemHost host)
    {
        Attach(host);
        _episode = episode;
        _item = new MusicItem.EpisodeItem(episode);
        Root.Opacity = episode.IsAvailable ? 1 : AppResources.Get<double>("UnavailableOpacity");
        RowButton.IsEnabled = episode.IsAvailable;
        double thumb = AppResources.Get<double>("RowThumbSize");
        Artwork.Show(episode.ThumbnailUrl, thumb, thumb, AppResources.Get<double>("RadiusThumb"));
        TitleText.Text = episode.Title;

        Links.Visibility = Visibility.Collapsed;
        SubtitleText.Visibility = Visibility.Collapsed;
        if (_item.SubtitleRefs() is { } refs)
        {
            Links.Show(refs, MusicItemText.SubtitleSeparator, host.Open);
            Links.Visibility = Visibility.Visible;
        }
        else if (episode.Subtitle is { } subtitle)
        {
            SubtitleText.Text = subtitle;
            SubtitleText.Visibility = Visibility.Visible;
        }

        DescriptionText.Text = episode.Description ?? "";
        DescriptionText.Visibility = VisibleIf(!string.IsNullOrEmpty(episode.Description));
        DurationText.Text = episode.DurationText ?? "";
        PlayedText.Text = host.Strings.GetString(StringKeys.Played);
        int played = Math.Clamp(episode.PlayedPercent ?? 0, 0, 100);
        PlayedColumn.Width = new GridLength(played, GridUnitType.Star);
        LeftColumn.Width = new GridLength(100 - played, GridUnitType.Star);
        UpdateState();
    }

    private protected override void UpdateState()
    {
        if (_episode is not { } episode || _item is not { } item || Host is not { } host)
        {
            return;
        }

        bool isCurrent = host.IsPlaying(item);
        int played = episode.PlayedPercent ?? 0;
        CurrentFill.Visibility = VisibleIf(isCurrent);
        // The live position is in the bar; a stored one here would compete with it.
        PlayedMark.Visibility = VisibleIf(!isCurrent && played >= 100);
        ProgressLine.Visibility = VisibleIf(!isCurrent && played is > 0 and < 100);
        AutomationProperties.SetName(RowButton, ItemAccessibility.EpisodeName(episode, isCurrent, host.IsPaused, host.Strings));
        UpdateControls();
    }

    private protected override void UpdateControls()
    {
        if (_episode is not { } episode || _item is not { } item || Host is not { } host)
        {
            return;
        }

        bool isCurrent = host.IsPlaying(item);
        Fade(HoverFill, IsHovering && !isCurrent);
        PlaybackOverlayKind kind = host.IsPending(item) ? PlaybackOverlayKind.Loading
            : isCurrent ? PlaybackOverlayKind.Playing
            : IsHovering && episode.IsAvailable ? PlaybackOverlayKind.Play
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

        Overlay.Show(kind, host.IsPaused);
    }

    private void Play()
    {
        if (_item is { } item)
        {
            Host?.Play(item);
        }
    }

    private void OnRowClick(object sender, RoutedEventArgs e) => Play();
}
