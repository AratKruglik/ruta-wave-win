using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using RutaWave.App.Theme;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.NowPlaying;
using RutaWave.Presentation.Search;
using RutaWave.Presentation.Shell;
using Windows.System;

namespace RutaWave.App.Search;

/// <summary>
/// The search field of the title bar with its list of history and suggestions (macOS <c>SearchField</c>).
/// Not an <see cref="AutoSuggestBox"/>: that one opens its list whenever focus returns to a field with text, and reports
/// typing 150 ms late, on top of the debounce of <see cref="Model"/>.
/// </summary>
[SuppressMessage("Reliability", "CA1001", Justification = "Close releases the source with the window.")]
public sealed partial class SearchField : UserControl
{
    private ShellViewModel? _shell;
    private NowPlayingViewModel? _nowPlaying;
    private SearchDropdown? _list;
    private CancellationTokenSource? _suggest;
    private Route? _shownRoute;
    private int _focusRequestsSeen;

    public SearchField()
    {
        InitializeComponent();
        SizeChanged += (_, _) => PlaceList();
    }

    /// <summary>The field gives up the focus; the window puts it on nothing in particular.</summary>
    public event EventHandler? FocusReleased;

    private SearchFieldViewModel Model => _shell!.SearchField;

    private Route? CurrentRoute =>
        _shell!.Navigation.PathFor(_shell.Navigation.Selection) is { Count: > 0 } path ? path[path.Count - 1] : null;

    private bool HasFocus => Box.FocusState != FocusState.Unfocused;

    internal void Attach(ShellViewModel shell, NowPlayingViewModel nowPlaying, IStrings strings)
    {
        _shell = shell;
        _nowPlaying = nowPlaying;
        _focusRequestsSeen = shell.Navigation.SearchFocusRequests;
        Box.PlaceholderText = strings.GetString(StringKeys.SearchSongsAlbumsArtists);
        AutomationProperties.SetName(Box, strings.GetString(StringKeys.Search));
        string clear = strings.GetString(StringKeys.ClearSearch);
        AutomationProperties.SetName(ClearButton, clear);
        ToolTipService.SetToolTip(ClearButton, clear);

        _list = new SearchDropdown(row => Perform(Model.Activate(row)), Model.Remove, strings);
        ListPopup.Child = _list;
        Model.PropertyChanged += OnModelChanged;
        shell.Navigation.PropertyChanged += OnNavigationChanged;
        FollowRoute();
    }

    public void Close()
    {
        if (_shell is not null)
        {
            Model.PropertyChanged -= OnModelChanged;
            _shell.Navigation.PropertyChanged -= OnNavigationChanged;
        }

        StopSuggest();
        ListPopup.IsOpen = false;
    }

    /// <summary>A press on the field opens the list, one elsewhere closes it.</summary>
    public void OnWindowPointerPressed(DependencyObject? source)
    {
        if (!IsWithin(source, _list))
        {
            Model.PointerPressed(IsWithin(source, Capsule));
        }
    }

    private static bool IsWithin(DependencyObject? element, UIElement? parent)
    {
        for (; element is not null; element = VisualTreeHelper.GetParent(element))
        {
            if (ReferenceEquals(element, parent))
            {
                return true;
            }
        }

        return false;
    }

    // ---- Following the models ----

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(SearchFieldViewModel.Text):
                ShowText();
                break;
            case nameof(SearchFieldViewModel.SuggestKey):
                StartSuggest();
                break;
            case nameof(SearchFieldViewModel.Rows) or nameof(SearchFieldViewModel.IsDropdownVisible):
                ShowList();
                break;
            case nameof(SearchFieldViewModel.Highlighted):
                ShowHighlight();
                break;
        }
    }

    private void OnNavigationChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(NavigationModel.Selection) or nameof(NavigationModel.Paths):
                FollowRoute();
                break;
            case nameof(NavigationModel.SearchFocusRequests) when _focusRequestsSeen != _shell!.Navigation.SearchFocusRequests:
                _focusRequestsSeen = _shell.Navigation.SearchFocusRequests;
                _ = Box.Focus(FocusState.Programmatic);
                Model.Open();
                break;
        }
    }

    /// <summary>The field shows the query of the page on screen, and is empty over any other page.</summary>
    private void FollowRoute()
    {
        Route? route = CurrentRoute;
        if (route == _shownRoute)
        {
            return;
        }

        _shownRoute = route;
        Model.ShowQuery(route is Route.Search { Query: var query } ? query : "");
        ReleaseFocus();
    }

    private void StartSuggest()
    {
        StopSuggest();
        _suggest = new CancellationTokenSource();
        _ = Model.SuggestAsync(_suggest.Token);
    }

    private void StopSuggest()
    {
        _suggest?.Cancel();
        _suggest?.Dispose();
        _suggest = null;
    }

    private void ShowText()
    {
        if (Box.Text != Model.Text)
        {
            Box.Text = Model.Text;
            Box.SelectionStart = Box.Text.Length;
        }

        ClearButton.Visibility = Model.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowList();
    }

    // ---- List ----

    private void ShowList()
    {
        bool isVisible = Model.IsDropdownVisible;
        if (isVisible)
        {
            _list!.Show(Model.Rows, Model.Text.Trim());
            _list.Highlight(Model.Highlighted);
            PlaceList();
        }

        ListPopup.IsOpen = isVisible;
    }

    private void PlaceList()
    {
        if (_list is not null)
        {
            _list.Width = ActualWidth;
            ListPopup.VerticalOffset = ActualHeight + AppResources.Get<double>("Space4");
        }
    }

    private void ShowHighlight()
    {
        _list!.Highlight(Model.Highlighted);
        // The focus stays in the field, so Narrator hears of the row from here.
        if (Model.Highlighted is { } index && FrameworkElementAutomationPeer.CreatePeerForElement(Box) is { } peer)
        {
            peer.RaiseNotificationEvent(
                AutomationNotificationKind.Other,
                AutomationNotificationProcessing.ImportantMostRecent,
                SearchDropdown.NameOf(Model.Rows[index]),
                "Suggestion");
        }
    }

    private void Perform(SearchFieldAction? action)
    {
        if (action is null)
        {
            return;
        }

        NavigationModel navigation = _shell!.Navigation;
        switch (action)
        {
            case SearchFieldAction.Search { Query: var query }:
                Route results = new Route.Search(query, null);
                if (CurrentRoute != results)
                {
                    navigation.Push(results);
                }

                navigation.IsPlayerPagePresented = false;
                break;
            case SearchFieldAction.Open { Route: var route }:
                navigation.Push(route);
                navigation.IsPlayerPagePresented = false;
                break;
            case SearchFieldAction.Radio { Track: var track }:
                _nowPlaying!.StartRadio(track);
                break;
            case SearchFieldAction.Play { Item: var item }:
                _nowPlaying!.Play(item);
                break;
        }

        ReleaseFocus();
    }

    // ---- Input ----

    private void ReleaseFocus()
    {
        if (HasFocus)
        {
            FocusReleased?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnBoxTextChanged(object sender, TextChangedEventArgs e) => _shell?.SearchField.Edit(Box.Text);

    private void OnBoxPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        switch (e.Key)
        {
            case VirtualKey.Down:
                Model.MoveHighlight(1);
                break;
            case VirtualKey.Up:
                Model.MoveHighlight(-1);
                break;
            case VirtualKey.Enter:
                Perform(Model.Submit());
                break;
            case VirtualKey.Escape:
                if (!Model.Escape())
                {
                    ReleaseFocus();
                }

                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void OnBoxGotFocus(object sender, RoutedEventArgs e)
    {
        _shell!.Navigation.IsSearchFocused = true;
        Model.FocusChanged(true);
    }

    private void OnBoxLostFocus(object sender, RoutedEventArgs e)
    {
        _shell!.Navigation.IsSearchFocused = false;
        Model.FocusChanged(false);
    }

    private void OnCapsulePressed(object sender, PointerRoutedEventArgs e)
    {
        _ = Box.Focus(FocusState.Programmatic);
        e.Handled = true;
    }

    private void OnClearClick(object sender, RoutedEventArgs e)
    {
        _ = Box.Focus(FocusState.Programmatic);
        Model.Edit("");
    }
}
