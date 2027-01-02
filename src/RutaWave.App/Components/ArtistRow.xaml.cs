using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using RutaWave.App.Theme;
using RutaWave.Music.Catalog;
using RutaWave.Presentation.Components;

namespace RutaWave.App.Components;

/// <summary>An artist in a list, with the chart position in a ranked one. A click opens the artist's page.</summary>
public sealed partial class ArtistRow : ItemControl
{
    private Artist? _artist;

    public ArtistRow()
    {
        InitializeComponent();
        ItemMenuFlyout.OnContextRequested(this, position =>
        {
            if (_artist is { } artist)
            {
                Host?.ShowMenu(position is null ? RowButton : this, new MusicItem.ArtistItem(artist), new MenuRequest(Position: position));
            }
        });
    }

    internal void Show(Artist artist, bool isRanked, IItemHost host)
    {
        Attach(host);
        _artist = artist;
        Height = AppResources.Get<double>(isRanked ? "RowHeightNumbered" : "RowHeightDetailed");
        Rank.Visibility = VisibleIf(isRanked && artist.Rank is not null);
        Rank.Show(artist.Rank?.Position, artist.Rank?.Trend, host.Strings);
        double thumb = AppResources.Get<double>("RowThumbSize");
        Artwork.Show(artist.ThumbnailUrl, thumb, thumb, 0, isCircle: true);
        NameText.Text = artist.Name;
        SubtitleText.Text = artist.Subtitle ?? "";
        SubtitleText.Visibility = VisibleIf(artist.Subtitle is not null);
        AutomationProperties.SetName(RowButton, ItemAccessibility.ArtistName(artist, isRanked, host.Strings));
    }

    private protected override void UpdateState()
    {
    }

    private protected override void UpdateControls()
    {
        Fade(HoverFill, ShowsControls);
        ToolTipService.SetToolTip(RowButton, NameText.IsTextTrimmed ? NameText.Text : null);
    }

    private void OnClick(object sender, RoutedEventArgs e)
    {
        if (_artist is { } artist)
        {
            Host?.Activate(new MusicItem.ArtistItem(artist));
        }
    }
}
