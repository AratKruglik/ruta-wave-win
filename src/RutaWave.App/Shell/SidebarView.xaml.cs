using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using RutaWave.App.Components;
using RutaWave.App.Theme;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Library;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.Shell;
using Windows.System;

namespace RutaWave.App.Shell;

/// <summary>
/// The sections and the user's playlists (macOS <c>SidebarView</c>). The arrow keys walk through both as through one list.
/// The context menu and dropping songs on a playlist are row 4.11.
/// </summary>
[SuppressMessage("Reliability", "CA1001", Justification = "Close cancels the lookup.")]
public sealed partial class SidebarView : UserControl
{
    private const int SkeletonRows = 3;

    /// <summary>A playlist passed on the way to another one is not worth a request.</summary>
    private static readonly TimeSpan PrefetchDelay = TimeSpan.FromMilliseconds(300);

    private readonly Dictionary<SidebarSection, ListViewItem> _sections = [];

    /// <summary>The browse ids, so that a row keeps its place and the focus when its texts or its cover change.</summary>
    private readonly ObservableCollection<object> _playlists = [];

    private Dictionary<string, SidebarPlaylistRow> _rows = [];
    private ShellViewModel _shell = null!;
    private IStrings _strings = null!;
    private GuestPrompt _guestPrompt = null!;
    private Func<Func<ContentDialog>, Task<ContentDialogResult>> _showDialog = null!;
    private LibraryViewModel? _library;
    private CancellationTokenSource? _prefetch;
    private string? _prefetched;

    /// <summary>A section or a browse id that the list has just opened itself.</summary>
    private object? _openedByList;

    private bool _isArrowKey;
    private bool _isRemoving;

    public SidebarView() => InitializeComponent();

    private bool IsReachable => _shell.IsSidebarReachable;

    /// <summary>A search page, or one opened from it, belongs to no row; a playlist's page belongs to its own.</summary>
    private ListViewItem? ExpectedSection =>
        _shell.Navigation.IsShowingSearch || _shell.SelectedPlaylistId is not null ? null : _sections[_shell.Navigation.Selection];

    private object? ExpectedPlaylist => _shell.SelectedPlaylistId is { } browseId && _rows.ContainsKey(browseId) ? browseId : null;

    internal void Attach(
        ShellViewModel shell, IStrings strings, GuestPrompt guestPrompt, Func<Func<ContentDialog>, Task<ContentDialogResult>> showDialog)
    {
        _shell = shell;
        _strings = strings;
        _guestPrompt = guestPrompt;
        _showDialog = showDialog;
        PlaylistsHeading.Text = strings.GetString(StringKeys.Playlists);
        string newPlaylist = strings.GetString(StringKeys.NewPlaylist);
        NewPlaylistText.Text = newPlaylist;
        AutomationProperties.SetName(NewPlaylistButton, newPlaylist);
        ToolTipService.SetToolTip(NewPlaylistButton, newPlaylist);
        AutomationProperties.SetName(PlaylistList, strings.GetString(StringKeys.Playlists));
        foreach (SidebarSection section in SidebarSections.All)
        {
            AddSection(section);
        }

        PlaylistList.ItemsSource = _playlists;
        shell.PropertyChanged += OnShellChanged;
        shell.Sidebar.PropertyChanged += OnModelChanged;
        FollowLibrary();
        ShowPlaylists();
        UpdateReachability();
    }

    public void Close()
    {
        _prefetch?.Cancel();
        _shell.PropertyChanged -= OnShellChanged;
        _shell.Sidebar.PropertyChanged -= OnModelChanged;
        _library?.PropertyChanged -= OnLibraryChanged;
    }

    /// <summary>Returns <see langword="false"/> for a guest, after asking at the button to sign in.</summary>
    internal bool AllowsNewPlaylist() => _guestPrompt.Allows(NewPlaylistButton, StringKeys.SignInToCreatePlaylists);

    // ---- Following the models ----

    private void OnShellChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ShellViewModel.IsSidebarReachable):
                UpdateReachability();
                break;
            case nameof(ShellViewModel.ContentGeneration):
                FollowLibrary();
                ShowPlaylists();
                break;
        }
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SidebarViewModel.State))
        {
            ShowPlaylists();
        }
    }

    private void OnLibraryChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LibraryViewModel.PlaylistCovers))
        {
            ShowPlaylists();
        }
    }

    /// <summary>Another identity gets a Library of its own.</summary>
    private void FollowLibrary()
    {
        _library?.PropertyChanged -= OnLibraryChanged;
        _library = _shell.Browse.Library;
        _library.PropertyChanged += OnLibraryChanged;
    }

    // ---- Sections ----

    private void AddSection(SidebarSection section)
    {
        string title = _strings.GetString(section.TitleKey());
        StackPanel content = new() { Orientation = Orientation.Horizontal, Spacing = AppResources.Get<double>("Space12") };
        content.Children.Add(new FontIcon { Glyph = section.Glyph(), FontSize = AppResources.Get<double>("IconRowSize") });
        content.Children.Add(new TextBlock
        {
            Text = title,
            Style = AppResources.Style("NavTextStyle"),
            VerticalAlignment = VerticalAlignment.Center,
        });
        ListViewItem row = new() { Content = content, Style = AppResources.Style("SidebarListViewItemStyle") };
        AutomationProperties.SetName(row, title);
        _sections[section] = row;
        SectionList.Items.Add(row);
    }

    // The arrow keys move the selection and so open the section, as on macOS.
    private void OnSectionSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ReferenceEquals(SectionList.SelectedItem, ExpectedSection))
        {
            return;
        }

        if (SectionOf(SectionList.SelectedItem) is { } section)
        {
            NoteOpened(section);
            _shell.Navigation.Select(section);
        }

        SyncSelection();
    }

    // Selecting the active section again pops it to its root, so a click already handled as a selection must not count twice.
    private void OnSectionClick(object sender, ItemClickEventArgs e)
    {
        if (SectionOf(e.ClickedItem) is { } section && !Equals(_openedByList, section))
        {
            _shell.Navigation.Select(section);
        }
    }

    /// <param name="item">A row, or its content: a click reports the latter.</param>
    private SidebarSection? SectionOf(object? item)
    {
        foreach ((SidebarSection section, ListViewItem row) in _sections)
        {
            if (item is not null && (ReferenceEquals(row, item) || ReferenceEquals(row.Content, item)))
            {
                return section;
            }
        }

        return null;
    }

    // ---- Selection ----

    /// <summary>Call when the page shown has changed.</summary>
    public void SyncSelection()
    {
        if (!ReferenceEquals(SectionList.SelectedItem, ExpectedSection))
        {
            SectionList.SelectedItem = ExpectedSection;
        }

        if (!Equals(PlaylistList.SelectedItem, ExpectedPlaylist))
        {
            PlaylistList.SelectedItem = ExpectedPlaylist;
        }

        PrefetchOwnership();
    }

    private void NoteOpened(object item)
    {
        _openedByList = item;
        _ = DispatcherQueue.TryEnqueue(() => _openedByList = null);
    }

    private void OnPlaylistSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Equals(PlaylistList.SelectedItem, ExpectedPlaylist))
        {
            return;
        }

        // A row that has just gone leaves no selection; the page decides what comes next.
        if (PlaylistList.SelectedItem is string browseId)
        {
            NoteOpened(browseId);
            _shell.OpenPlaylist(browseId, _isArrowKey);
        }

        SyncSelection();
    }

    private void OnPlaylistClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is string browseId && !Equals(_openedByList, browseId))
        {
            _shell.OpenPlaylist(browseId, isFromKeyboard: false);
        }
    }

    // ---- Keyboard ----

    /// <summary>Down on the last section goes on to the first playlist.</summary>
    private void OnSectionPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Down && _playlists.Count > 0
            && ReferenceEquals(FocusManager.GetFocusedElement(XamlRoot), _sections[SidebarSections.All[^1]]))
        {
            e.Handled = true;
            NoteArrowKey();
            PlaylistList.SelectedItem = _playlists[0];
            PlaylistList.ScrollIntoView(_playlists[0]);
            PlaylistList.UpdateLayout();
            _ = (PlaylistList.ContainerFromIndex(0) as Control)?.Focus(FocusState.Keyboard);
        }
    }

    /// <summary>Up on the first playlist goes back to the last section.</summary>
    private void OnPlaylistPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        int index = FocusManager.GetFocusedElement(XamlRoot) is ListViewItem row ? PlaylistList.IndexFromContainer(row) : -1;
        if (index < 0)
        {
            return;
        }

        if (e.Key == VirtualKey.Up && index == 0)
        {
            e.Handled = true;
            ListViewItem section = _sections[SidebarSections.All[^1]];
            SectionList.SelectedItem = section;
            _ = section.Focus(FocusState.Keyboard);
        }
        else if (e.Key is VirtualKey.Up or VirtualKey.Down or VirtualKey.Home or VirtualKey.End or VirtualKey.PageUp or VirtualKey.PageDown)
        {
            NoteArrowKey();
        }
    }

    private void NoteArrowKey()
    {
        _isArrowKey = true;
        _ = DispatcherQueue.TryEnqueue(() => _isArrowKey = false);
    }

    private void OnPlaylistKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Delete && ExpectedPlaylist is string browseId && browseId != Route.LikedMusicBrowseId)
        {
            e.Handled = true;
            _ = RemoveAsync(browseId, _rows[browseId].Title);
        }
    }

    // ---- Playlists ----

    private void ShowPlaylists()
    {
        IReadOnlyList<SidebarPlaylistRow> rows = _shell.IsSignedIn && _shell.Sidebar.State is SidebarState.Loaded { Playlists: var playlists }
            ? SidebarPlaylistRow.Of(playlists, _shell.Browse.Library.PlaylistCovers, _strings)
            : [];
        _rows = rows.ToDictionary(row => row.Playlist.BrowseId);
        List<object> wanted = [.. rows.Select(row => row.Playlist.BrowseId)];
        _playlists.Apply(ListChange.Between(_playlists, wanted), wanted);
        foreach (string browseId in _rows.Keys)
        {
            if (PlaylistList.ContainerFromItem(browseId) is ListViewItem container)
            {
                ShowRow(container, browseId);
            }
        }

        Note.Child = !_shell.IsSignedIn ? MakeGuestCard()
            : _shell.Sidebar.State switch
            {
                SidebarState.Loading => MakeSkeleton(),
                SidebarState.Failed => MakeError(),
                _ => rows.Count == 0 ? MakeText(StringKeys.YourPlaylistsWillShowUpHere) : null,
            };
        Note.Visibility = Note.Child is null ? Visibility.Collapsed : Visibility.Visible;
        SyncSelection();
    }

    private void OnPlaylistContainerChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (!args.InRecycleQueue && args.ItemContainer is ListViewItem container && args.Item is string browseId)
        {
            ShowRow(container, browseId);
        }
    }

    private void ShowRow(ListViewItem container, string browseId)
    {
        if (_rows.TryGetValue(browseId, out SidebarPlaylistRow? row) && container.ContentTemplateRoot is PlaylistRowView view)
        {
            view.Show(row);
            AutomationProperties.SetName(container, row.Subtitle is null ? row.Title : $"{row.Title}, {row.Subtitle}");
            ToolTipService.SetToolTip(container, row.Title);
            SetReachable(container);
        }
    }

    private TextBlock MakeText(string key) => new()
    {
        Text = _strings.GetString(key),
        Style = AppResources.Style("CaptionTextStyle"),
        Foreground = AppResources.Get<Brush>("TextSecondaryBrush"),
        TextWrapping = TextWrapping.Wrap,
    };

    private static StackPanel MakeSkeleton()
    {
        StackPanel rows = new();
        for (int i = 0; i < SkeletonRows; i++)
        {
            rows.Children.Add(PlaylistRowView.Placeholder());
        }

        return rows;
    }

    private StackPanel MakeError()
    {
        Button retry = new() { Content = _strings.GetString(StringKeys.Retry), Style = AppResources.Style("LinkButtonStyle") };
        retry.Click += (_, _) => _shell.RetrySidebar();
        SetReachable(retry);
        StackPanel error = new() { Spacing = AppResources.Get<double>("Space8") };
        error.Children.Add(MakeText(StringKeys.CouldntLoadPlaylists));
        error.Children.Add(retry);
        return error;
    }

    private StackPanel MakeGuestCard()
    {
        Button signIn = new() { Content = _strings.GetString(StringKeys.SignIn), Style = AppResources.Style("PillButtonStyle") };
        signIn.Click += (_, _) => _shell.RequestSignIn();
        SetReachable(signIn);
        StackPanel card = new() { Spacing = AppResources.Get<double>("Space12") };
        card.Children.Add(MakeText(StringKeys.SignInToCreateAndSavePlaylistsAndToSeeYourLibrary));
        card.Children.Add(signIn);
        return card;
    }

    private void OnNewPlaylistClick(object sender, RoutedEventArgs e) => _shell.Navigation.RequestNewPlaylist();

    // ---- Removal ----

    /// <summary>By the time Delete is pressed on a playlist its owner is usually known.</summary>
    private void PrefetchOwnership()
    {
        string? browseId = ExpectedPlaylist as string;
        if (_prefetched == browseId)
        {
            return;
        }

        _prefetched = browseId;
        _prefetch?.Cancel();
        _prefetch?.Dispose();
        _prefetch = null;
        if (browseId is not null)
        {
            _prefetch = new CancellationTokenSource();
            _ = PrefetchOwnershipAsync(browseId, _prefetch.Token);
        }
    }

    private async Task PrefetchOwnershipAsync(string browseId, CancellationToken cancellationToken)
    {
        await Task.Delay(PrefetchDelay, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        if (!cancellationToken.IsCancellationRequested)
        {
            _ = await _shell.Sidebar.ResolveOwnershipAsync(browseId);
        }
    }

    private async Task RemoveAsync(string browseId, string title)
    {
        if (_isRemoving)
        {
            return;
        }

        _isRemoving = true;
        try
        {
            int generation = _shell.ContentGeneration;
            if (await _shell.Sidebar.ResolveRemovalAsync(browseId) is not { } deletes || generation != _shell.ContentGeneration)
            {
                return;
            }

            ContentDialogResult result = await _showDialog(() => new ContentDialog
            {
                Title = _strings.GetString(deletes ? StringKeys.DeleteThisPlaylist : StringKeys.RemoveThisPlaylistFromYourLibrary),
                Content = new TextBlock
                {
                    Text = _strings.Format(
                        deletes ? StringKeys.ValueWillBeDeletedForGood : StringKeys.ValueWillBeRemovedFromYourLibraryYouCanSaveItAgainLater,
                        title),
                    TextWrapping = TextWrapping.Wrap,
                },
                PrimaryButtonText = _strings.GetString(deletes ? StringKeys.Delete : StringKeys.Remove),
                CloseButtonText = _strings.GetString(StringKeys.Cancel),
                DefaultButton = ContentDialogButton.Close,
            });
            if (result == ContentDialogResult.Primary && generation == _shell.ContentGeneration)
            {
                await _shell.RemovePlaylistAsync(browseId, deletes);
            }
        }
        finally
        {
            _isRemoving = false;
        }
    }

    // ---- Under the player page ----

    private void UpdateReachability()
    {
        foreach (Control control in _sections.Values.Cast<Control>().Append(NewPlaylistButton))
        {
            SetReachable(control);
        }

        foreach (string browseId in _rows.Keys)
        {
            if (PlaylistList.ContainerFromItem(browseId) is ListViewItem container)
            {
                SetReachable(container);
            }
        }

        if (Note.Child is Panel { Children: var parts })
        {
            foreach (Button button in parts.OfType<Button>())
            {
                SetReachable(button);
            }
        }
    }

    private void SetReachable(Control control)
    {
        control.IsTabStop = IsReachable;
        AutomationProperties.SetAccessibilityView(control, IsReachable ? AccessibilityView.Content : AccessibilityView.Raw);
    }
}
