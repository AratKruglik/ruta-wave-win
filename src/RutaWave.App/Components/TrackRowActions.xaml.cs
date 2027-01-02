using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using RutaWave.App.Theme;
using RutaWave.Music.Catalog;
using RutaWave.Presentation.Localization;

namespace RutaWave.App.Components;

/// <summary>The buttons at the end of a hovered, focused or selected row: select, like, dislike and the menu.</summary>
public sealed partial class TrackRowActions : UserControl
{
    private Track? _track;
    private IItemHost? _host;
    private Action<FrameworkElement>? _showMenu;

    public TrackRowActions() => InitializeComponent();

    /// <param name="showMenu">Replaces the host's menu of the track.</param>
    internal void Show(Track track, IItemHost host, Action<FrameworkElement>? showMenu)
    {
        _showMenu = showMenu;
        if (!ReferenceEquals(_host, host))
        {
            _host = host;
            SetLabel(SelectButton, StringKeys.Select);
            SetLabel(LikeButton, StringKeys.Like);
            SetLabel(DislikeButton, StringKeys.Dislike);
            SetLabel(MenuButton, StringKeys.MoreActions);
        }

        _track = track;
        bool? isSelected = host.IsSelected(track);
        SelectButton.Visibility = isSelected is null ? Visibility.Collapsed : Visibility.Visible;
        SelectIcon.Glyph = AppResources.Get<string>(isSelected == true ? "IconCheckboxCompositeGlyph" : "IconCheckboxGlyph");
        // A click flips the button by itself; the host's answer is what counts.
        SelectButton.IsChecked = isSelected == true;
        Rating? rating = host.RatingOf(track);
        LikeButton.IsChecked = rating == Rating.Like;
        DislikeButton.IsChecked = rating == Rating.Dislike;
    }

    private void SetLabel(ButtonBase button, string key)
    {
        string label = _host!.Strings.GetString(key);
        AutomationProperties.SetName(button, label);
        ToolTipService.SetToolTip(button, label);
    }

    private void Rate(ToggleButton button, Rating rating)
    {
        if (_track is { } track && _host is { } host)
        {
            host.Rate(button, track, rating);
            Show(track, host, _showMenu);
        }
    }

    private void OnSelectClick(object sender, RoutedEventArgs e)
    {
        if (_track is { } track && _host is { } host)
        {
            host.ToggleSelection(track);
            Show(track, host, _showMenu);
        }
    }

    private void OnLikeClick(object sender, RoutedEventArgs e) => Rate(LikeButton, Rating.Like);

    private void OnDislikeClick(object sender, RoutedEventArgs e) => Rate(DislikeButton, Rating.Dislike);

    private void OnMenuClick(object sender, RoutedEventArgs e)
    {
        if (_showMenu is not null)
        {
            _showMenu(MenuButton);
        }
        else if (_track is { } track)
        {
            _host?.ShowMenu(MenuButton, new MusicItem.TrackItem(track));
        }
    }
}
