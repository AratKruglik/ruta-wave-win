using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using RutaWave.App.Theme;
using RutaWave.Music.Catalog;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.NowPlaying;
using Windows.Foundation;

namespace RutaWave.App.Components;

/// <summary>A square cover with a title and a subtitle under it; an artist's is round and centred.</summary>
public sealed partial class MusicCard : ItemControl
{
    private MusicItem? _item;

    public MusicCard()
    {
        InitializeComponent();
        ItemMenuFlyout.OnContextRequested(this, position => ShowMenu(position is null ? CoverButton : this, position));
        ItemDrag.SetSource(this, () => _item is { } item ? TrackDrag.Of(item) : null);
    }

    internal void Show(MusicItem item, double width, IItemHost host)
    {
        Attach(host);
        _item = item;
        bool isArtist = item is MusicItem.ArtistItem;
        HorizontalAlignment side = isArtist ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        double radius = AppResources.Get<double>("RadiusCard");

        TitleText.Text = item.CardTitle();
        TitleLine.HorizontalAlignment = side;
        Badge.Visibility = VisibleIf(item.IsExplicit());
        Links.HorizontalAlignment = side;
        SubtitleText.TextAlignment = isArtist ? TextAlignment.Center : TextAlignment.Left;
        if (item.SubtitleRefs() is { } refs)
        {
            Links.Show(refs, MusicItemText.SubtitleSeparator, host.Open);
            Links.Visibility = Visibility.Visible;
            SubtitleText.Visibility = Visibility.Collapsed;
        }
        else
        {
            Links.Visibility = Visibility.Collapsed;
            // A line never starts or ends with the separator.
            SubtitleText.Text = item.CardSubtitle()?.Replace(MusicItemText.SubtitleSeparator, "\u00A0•\u00A0", StringComparison.Ordinal) ?? "";
            SubtitleText.Visibility = VisibleIf(SubtitleText.Text.Length > 0);
        }

        CoverButton.CornerRadius = new CornerRadius(isArtist ? width / 2 : radius);
        PlayButton.CornerRadius = AppResources.Get<CornerRadius>("CornerRadiusCardPlay");
        MenuButton.CornerRadius = AppResources.Get<CornerRadius>("CornerRadiusPill");
        PlayButton.Visibility = VisibleIf(item.CanPlay());
        SetLabel(PlayButton, StringKeys.Play);
        SetLabel(MenuButton, StringKeys.MoreActions);
        Resize(width);
        UpdateState();
    }

    /// <summary>A carousel changes the width of its cards with the window.</summary>
    internal void Resize(double width)
    {
        Width = width;
        Cover.Width = Cover.Height = width;
        bool isArtist = _item is MusicItem.ArtistItem;
        bool isLikedMusic = _item is MusicItem.PlaylistItem { Value.BrowseId: Route.LikedMusicBrowseId };
        CoverButton.CornerRadius = new CornerRadius(isArtist ? width / 2 : AppResources.Get<double>("RadiusCard"));
        Artwork.Show(
            _item?.ThumbnailUrl(), width, width, AppResources.Get<double>("RadiusCard"), isArtist,
            isLikedMusic ? "IconHeartFillPathData" : "IconMusicNotePathData");
    }

    private protected override void UpdateState()
    {
        if (_item is not { } item || Host is not { } host)
        {
            return;
        }

        bool isPlaying = host.IsPlaying(item);
        if (isPlaying && PlayingMark is null)
        {
            _ = FindName(nameof(PlayingMark));
        }

        if (PlayingMark is not null)
        {
            PlayingMark.Visibility = VisibleIf(isPlaying);
            Glyph.IsPaused = host.IsPaused;
        }

        AutomationProperties.SetName(CoverButton, ItemAccessibility.CardName(item, isPlaying, host.Strings));
    }

    private protected override void UpdateControls()
    {
        Fade(PlayButton, ShowsControls);
        Fade(MenuButton, ShowsControls);
        ToolTipService.SetToolTip(TextButton, TitleText.IsTextTrimmed ? TitleText.Text : null);
        if (ShowsControls && _item is { } item)
        {
            Host?.Prepare(item);
        }
    }

    private void SetLabel(Button button, string key)
    {
        string label = Host!.Strings.GetString(key);
        AutomationProperties.SetName(button, label);
        ToolTipService.SetToolTip(button, label);
    }

    private void OnActivateClick(object sender, RoutedEventArgs e)
    {
        if (_item is not null)
        {
            Host?.Activate(_item);
        }
    }

    private void OnPlayClick(object sender, RoutedEventArgs e)
    {
        if (_item is not null)
        {
            Host?.Play(_item);
        }
    }

    private void OnMenuClick(object sender, RoutedEventArgs e) => ShowMenu(MenuButton, position: null);

    private void ShowMenu(FrameworkElement anchor, Point? position)
    {
        if (_item is { } item)
        {
            // The button of the menu may be gone when the menu closes, and the focus comes back to the card.
            _ = CoverButton.Focus(FocusState.Programmatic);
            Host?.ShowMenu(anchor, item, new MenuRequest(Position: position));
        }
    }
}
