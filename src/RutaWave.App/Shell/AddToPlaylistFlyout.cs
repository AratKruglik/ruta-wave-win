using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using RutaWave.App.Components;
using RutaWave.App.Theme;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.Shell;
using Windows.Foundation;

namespace RutaWave.App.Shell;

/// <summary>
/// The user's playlists with a search field (macOS <c>AddToPlaylistPopover</c>). A playlist whose owner is not yet known is listed too:
/// the server refuses a song for someone else's, and the toast says so.
/// </summary>
internal sealed class AddToPlaylistFlyout
{
    private readonly IReadOnlyList<VideoId> _songs;
    private readonly SidebarViewModel _sidebar;
    private readonly Flyout _flyout;
    private readonly TextBox _query;
    private readonly StackPanel _playlists = new();

    public AddToPlaylistFlyout(IReadOnlyList<VideoId> songs, SidebarViewModel sidebar, NavigationModel navigation, IStrings strings)
    {
        _songs = songs;
        _sidebar = sidebar;
        string search = strings.GetString(StringKeys.SearchPlaylists);
        _query = new TextBox { PlaceholderText = search };
        AutomationProperties.SetName(_query, search);
        _query.TextChanged += (_, _) => ShowPlaylists();

        StackPanel title = new() { Orientation = Orientation.Horizontal, Spacing = AppResources.Get<double>("Space8") };
        title.Children.Add(new FontIcon { Glyph = AppResources.Get<string>("IconAddGlyph"), FontSize = AppResources.Get<double>("IconRowSize") });
        title.Children.Add(new TextBlock
        {
            Text = strings.GetString(StringKeys.NewPlaylistEllipsis),
            Style = AppResources.Style("TitleTextStyle"),
            VerticalAlignment = VerticalAlignment.Center,
        });
        Button create = MakeRow(title, strings.GetString(StringKeys.NewPlaylistEllipsis), () => navigation.RequestNewPlaylist(songs));

        double width = AppResources.Get<double>("AddToPlaylistWidth");
        double padding = AppResources.Get<double>("Space12");
        // The presenter gives its content any width it asks for.
        StackPanel content = new() { Spacing = AppResources.Get<double>("Space8"), Width = width - (2 * (padding + 1)) };
        content.Children.Add(_query);
        content.Children.Add(create);
        content.Children.Add(new ScrollViewer { Content = _playlists, MaxHeight = AppResources.Get<double>("AddToPlaylistListMaxHeight") });

        Style presenter = new(typeof(FlyoutPresenter));
        presenter.Setters.Add(new Setter(FrameworkElement.MinWidthProperty, width));
        presenter.Setters.Add(new Setter(FrameworkElement.MaxWidthProperty, width));
        presenter.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(padding)));
        _flyout = new Flyout { Content = content, FlyoutPresenterStyle = presenter };
        _flyout.Opened += (_, _) => _query.Focus(FocusState.Programmatic);
        ShowPlaylists();
    }

    public void ShowAt(FrameworkElement anchor, Point? position)
    {
        FlyoutShowOptions options = ItemMenuFlyout.OptionsOf(position, FlyoutPlacementMode.Bottom);
        // Opened from a menu or by a pointer it would otherwise not take the focus.
        options.ShowMode = FlyoutShowMode.Standard;
        _flyout.ShowAt(anchor, options);
    }

    private void ShowPlaylists()
    {
        _playlists.Children.Clear();
        foreach (Playlist playlist in _sidebar.PlaylistsToAddTo(_query.Text))
        {
            TextBlock title = new()
            {
                Text = playlist.Title,
                Style = AppResources.Style("BodyTextStyle"),
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            _playlists.Children.Add(MakeRow(title, playlist.Title, () => _ = _sidebar.AddAsync(_songs, playlist.BrowseId)));
        }
    }

    private Button MakeRow(FrameworkElement content, string name, Action onClick)
    {
        Button row = new()
        {
            Content = content,
            Style = AppResources.Style("IconButtonHighlightStyle"),
            Height = AppResources.Get<double>("HitTargetMinSize"),
            Padding = new Thickness(AppResources.Get<double>("Space8"), 0, AppResources.Get<double>("Space8"), 0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
        };
        AutomationProperties.SetName(row, name);
        ToolTipService.SetToolTip(row, name);
        row.Click += (_, _) =>
        {
            _flyout.Hide();
            onClick();
        };
        return row;
    }
}
