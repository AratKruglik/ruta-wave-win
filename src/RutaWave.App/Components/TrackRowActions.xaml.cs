using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using RutaWave.App.Theme;
using RutaWave.Music.Catalog;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Localization;

namespace RutaWave.App.Components;

/// <summary>The buttons at the end of a hovered, focused or selected row: select, like, dislike and the menu.</summary>
public sealed partial class TrackRowActions : UserControl
{
    private Track? _track;
    private IItemHost? _host;
    private TrackListSelection? _list;
    private string _key = "";
    private Action? _showMenu;

    public TrackRowActions() => InitializeComponent();

    internal FrameworkElement Menu => MenuButton;

    /// <param name="list">The selection the row belongs to; the box to tick is there only with one.</param>
    /// <param name="key">The row in <paramref name="list"/>.</param>
    internal void Show(Track track, IItemHost host, TrackListSelection? list, string key, Action showMenu)
    {
        _list = list;
        _key = key;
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
        SelectButton.Visibility = list is null ? Visibility.Collapsed : Visibility.Visible;
        UpdateSelected();
        Rating? rating = host.RatingOf(track);
        LikeButton.IsChecked = rating == Rating.Like;
        DislikeButton.IsChecked = rating == Rating.Dislike;
    }

    /// <summary>A click flips the button by itself; the selection is what counts.</summary>
    private void UpdateSelected()
    {
        bool isSelected = _list?.IsSelected(_key) == true;
        SelectIcon.Glyph = AppResources.Get<string>(isSelected ? "IconCheckboxCompositeGlyph" : "IconCheckboxGlyph");
        SelectButton.IsChecked = isSelected;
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
            Show(track, host, _list, _key, _showMenu!);
        }
    }

    private void OnSelectClick(object sender, RoutedEventArgs e)
    {
        _list?.Toggle(_key);
        UpdateSelected();
    }

    private void OnLikeClick(object sender, RoutedEventArgs e) => Rate(LikeButton, Rating.Like);

    private void OnDislikeClick(object sender, RoutedEventArgs e) => Rate(DislikeButton, Rating.Dislike);

    private void OnMenuClick(object sender, RoutedEventArgs e) => _showMenu?.Invoke();
}
