using System.ComponentModel;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RutaWave.App.Components;
using RutaWave.App.Library;
using RutaWave.App.Theme;
using RutaWave.Music.Catalog;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Entity;
using RutaWave.Presentation.Library;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.NowPlaying;
using Windows.System;
using Windows.UI.Core;

namespace RutaWave.App.Entity;

/// <summary>The header of an album or a playlist: cover, names, description and the actions (macOS <c>EntityHeader</c>).</summary>
internal sealed partial class EntityHeaderView : UserControl
{
    private readonly EntityViewModel _model;
    private readonly PageContext _context;
    private readonly FilterField _filter;
    private PageHeader? _header;
    private string? _secondSubtitle;
    private bool _isSaved;
    private bool _isFiltered;
    private bool _isWide;
    private Grid? _layout;
    private ArtworkImage? _cover;
    private ActionRow? _actions;
    private Button? _play;
    private ActionPill? _shuffle;
    private ActionPill? _save;
    private bool _isFollowing;

    public EntityHeaderView(EntityViewModel model, PageContext context, FilterField filter)
    {
        _model = model;
        _context = context;
        _filter = filter;
        IsTabStop = false;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private IStrings Strings => _context.Items.Strings;

    private NowPlayingViewModel NowPlaying => _context.NowPlaying;

    private MusicItem? PageItem => (_model.Kind, _header) switch
    {
        (EntityKind.Album { Target: var target }, { } header) =>
            new MusicItem.AlbumItem(new Album(target.BrowseId, header.Title, PlayTarget: _model.PlayTarget)),
        (EntityKind.Playlist { BrowseId: var browseId }, { } header) =>
            new MusicItem.PlaylistItem(new Playlist(browseId, header.Title, PlayTarget: _model.PlayTarget)),
        _ => null,
    };

    private bool IsCurrentPage => PageItem is { } item && NowPlaying.IsPlaying(item);

    /// <summary>The header before the answer.</summary>
    public static Grid Placeholder(bool isWide)
    {
        StackPanel texts = new() { Spacing = AppResources.Get<double>("Space12") };
        texts.Children.Add(Skeleton.PageTitle());
        texts.Children.Add(Skeleton.Line(160));
        texts.Children.Add(Skeleton.Line(220));
        texts.Children.Add(Skeleton.Pill());
        Grid layout = new() { IsHitTestVisible = false };
        layout.Children.Add(Skeleton.Cover(CoverSide(isWide), AppResources.Get<double>("RadiusCover")));
        layout.Children.Add(texts);
        Arrange(layout, isWide);
        return layout;
    }

    public void Show(PageHeader header, bool isSaved, bool isFiltered, bool isWide)
    {
        string? secondSubtitle = _model.SecondSubtitle(header);
        _isFiltered = isFiltered;
        bool isSame = _header == header && _secondSubtitle == secondSubtitle;
        _header = header;
        _secondSubtitle = secondSubtitle;
        _isSaved = isSaved;
        if (!isSame)
        {
            _isWide = isWide;
            Build(header);
        }

        SetWide(isWide);
        UpdateSaved();
        UpdatePlayback();
    }

    public void SetWide(bool isWide)
    {
        if (_isWide != isWide && _layout is not null && _header is not null)
        {
            _isWide = isWide;
            Arrange(_layout, isWide);
            ShowCover(_header);
        }
    }

    private static double CoverSide(bool isWide) => AppResources.Get<double>(isWide ? "EntityCoverSize" : "EntityCoverCompactSize");

    /// <summary>Side by side, or the text under the cover.</summary>
    private static void Arrange(Grid layout, bool isWide)
    {
        FrameworkElement cover = (FrameworkElement)layout.Children[0];
        FrameworkElement texts = (FrameworkElement)layout.Children[1];
        layout.ColumnDefinitions.Clear();
        layout.RowDefinitions.Clear();
        if (isWide)
        {
            layout.ColumnSpacing = AppResources.Get<double>("Space32");
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            layout.ColumnDefinitions.Add(new ColumnDefinition());
        }
        else
        {
            layout.RowSpacing = AppResources.Get<double>("Space24");
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        cover.HorizontalAlignment = HorizontalAlignment.Left;
        cover.VerticalAlignment = texts.VerticalAlignment = VerticalAlignment.Bottom;
        Grid.SetColumn(texts, isWide ? 1 : 0);
        Grid.SetRow(texts, isWide ? 0 : 1);
    }

    // ---- Following the player ----

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!_isFollowing)
        {
            _isFollowing = true;
            NowPlaying.PropertyChanged += OnNowPlayingChanged;
            UpdatePlayback();
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        // A page put back at once is unloaded after it was loaded again.
        if (_isFollowing && !IsLoaded)
        {
            _isFollowing = false;
            NowPlaying.PropertyChanged -= OnNowPlayingChanged;
        }
    }

    private void OnNowPlayingChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(NowPlayingViewModel.Song) or nameof(NowPlayingViewModel.ShowsPlay) or nameof(NowPlayingViewModel.IsShuffled))
        {
            UpdatePlayback();
        }
    }

    private void UpdatePlayback()
    {
        if (_play is null || _shuffle is null)
        {
            return;
        }

        bool isCurrent = IsCurrentPage;
        bool showsPause = isCurrent && !NowPlaying.ShowsPlay;
        ((FontIcon)_play.Content).Glyph = AppResources.Get<string>(showsPause ? "IconPauseGlyph" : "IconPlayGlyph");
        AutomationProperties.SetName(_play, Strings.GetString(showsPause ? StringKeys.Pause : StringKeys.Play));
        ToolTipService.SetToolTip(_play, Strings.GetString(showsPause ? StringKeys.Pause : StringKeys.PlayOptionClickToShuffle));

        // Mirrors the bar while this page plays.
        bool isShuffled = isCurrent && NowPlaying.IsShuffled;
        _shuffle.Show(Strings.GetString(StringKeys.Shuffle), PageActions.Glyph("IconShuffleGlyph"), isShuffled);
        AutomationProperties.SetItemStatus(_shuffle, isShuffled ? Strings.GetString(StringKeys.Selected) : "");
    }

    private void UpdateSaved()
    {
        if (_save is null)
        {
            return;
        }

        _save.Visibility = PageActions.VisibleIf(_model.CanSave);
        _save.Show(
            Strings.GetString(_isSaved ? StringKeys.RemoveFromLibrary : StringKeys.SaveToLibrary),
            AppResources.PathIcon(_isSaved ? "IconBookmarkFilledPathData" : "IconBookmarkPathData"),
            _isSaved);
    }

    // ---- Content ----

    private void Build(PageHeader header)
    {
        _actions?.Children.Remove(_filter);
        StackPanel texts = new() { Spacing = AppResources.Get<double>("Space12") };
        texts.Children.Add(MakeTitle(header));
        if (header.Artists.Count > 0)
        {
            ItemLinks owners = new() { TextStyleKey = "TitleTextStyle", TextBrushKey = "TextPrimaryBrush" };
            owners.Show(header.Artists, TrackRowText.ArtistSeparator, _context.Items.Open);
            texts.Children.Add(owners);
        }

        foreach (string? line in new[] { header.Subtitle, _secondSubtitle })
        {
            if (!string.IsNullOrEmpty(line))
            {
                texts.Children.Add(new TextBlock
                {
                    Text = line,
                    Style = AppResources.Style("BodyTextStyle"),
                    Foreground = AppResources.Get<Brush>("TextSecondaryBrush"),
                    TextWrapping = TextWrapping.Wrap,
                });
            }
        }

        if (!string.IsNullOrEmpty(header.Description))
        {
            texts.Children.Add(new ExpandableText(header.Description, Strings));
        }

        _actions = MakeActions();
        texts.Children.Add(_actions);

        _cover = new ArtworkImage();
        ShowCover(header);
        _layout = new Grid();
        _layout.Children.Add(_cover);
        _layout.Children.Add(texts);
        Arrange(_layout, _isWide);
        Content = _layout;
    }

    private void ShowCover(PageHeader header)
    {
        double side = CoverSide(_isWide);
        _cover!.Show(
            header.ThumbnailUrl, side, side, AppResources.Get<double>("RadiusCover"),
            placeholderKey: _model.IsLikedMusic ? "IconHeartFillPathData" : "IconMusicNotePathData");
    }

    private static InlinePanel MakeTitle(PageHeader header)
    {
        TextBlock title = new()
        {
            Text = header.Title,
            Style = AppResources.Style("DisplayTextStyle"),
            MaxLines = 2,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.Wrap,
        };
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        ToolTipService.SetToolTip(title, header.Title);
        InlinePanel line = new() { Spacing = AppResources.Get<double>("Space8"), KeepsLast = header.IsExplicit };
        line.Children.Add(title);
        if (header.IsExplicit)
        {
            line.Children.Add(new ExplicitBadge());
        }

        return line;
    }

    private ActionRow MakeActions()
    {
        double playSize = AppResources.Get<double>("PlayButtonSize");
        _play = new Button
        {
            Content = new FontIcon { FontSize = AppResources.Get<double>("IconBarSize") },
            Style = AppResources.Style("CircleIconButtonStyle"),
            Width = playSize,
            Height = playSize,
            Background = AppResources.Get<Brush>("SurfaceInverseBrush"),
            Foreground = AppResources.Get<Brush>("TextOnInverseBrush"),
            AllowFocusOnInteraction = false,
        };
        _play.Click += (_, _) => Play();
        _shuffle = new ActionPill(Shuffle);
        _save = new ActionPill(Save);
        List<FrameworkElement> buttons = [_play, _shuffle, _save];
        if (_model.ShareUrl is { } url)
        {
            buttons.Add(PageActions.CopyLinkButton(url, _context));
        }

        Button? more = null;
        more = PageActions.MoreButton(_context, menu => FillMenu(menu, more!));
        buttons.Add(more);
        return new ActionRow(buttons, _filter, wraps: true) { Margin = new Thickness(0, AppResources.Get<double>("Space8"), 0, 0) };
    }

    private void Play()
    {
        bool shuffles = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Menu).HasFlag(CoreVirtualKeyStates.Down);
        if (IsCurrentPage && !shuffles)
        {
            NowPlaying.TogglePlay();
        }
        else
        {
            NowPlaying.Play(shuffles ? _model.ShuffleTarget : _model.PlayTarget);
        }
    }

    private void Shuffle()
    {
        if (IsCurrentPage)
        {
            NowPlaying.ToggleShuffle();
        }
        else
        {
            NowPlaying.Play(_model.ShuffleTarget);
        }
    }

    private void Save()
    {
        if (_context.Items.AllowsAccountAction(_save!, StringKeys.SignInToSaveToYourLibrary))
        {
            _model.ToggleSaved();
        }
    }

    // ---- The ⋯ menu ----

    private void FillMenu(MenuFlyout menu, Button anchor)
    {
        if (PageItem is not { } item)
        {
            return;
        }

        bool canQueue = NowPlaying.CanEditQueue;
        menu.AddItem(Strings.GetString(StringKeys.PlayNext), () => NowPlaying.Enqueue(item, playNext: true), canQueue);
        menu.AddItem(Strings.GetString(StringKeys.AddToQueue), () => NowPlaying.Enqueue(item, playNext: false), canQueue);
        if (!_isFiltered)
        {
            menu.AddItem(Strings.GetString(StringKeys.LikeAll), () =>
            {
                if (_context.Items.AllowsAccountAction(anchor, StringKeys.SignInToLikeSongs))
                {
                    RateAll(Rating.Like);
                }
            });
            menu.AddItem(Strings.GetString(StringKeys.DislikeAll), () =>
            {
                if (_context.Items.AllowsAccountAction(anchor, StringKeys.SignInToDislikeSongs))
                {
                    _ = ConfirmDislikeAsync();
                }
            });
        }

        if (_model.CanEdit)
        {
            menu.AddItem(Strings.GetString(StringKeys.EditPlaylistEllipsis), () => _ = EditAsync());
        }

        if (_model.ShareUrl is { } url)
        {
            menu.AddItem(Strings.GetString(StringKeys.Share), () => _context.Share(_header!.Title, url));
        }
    }

    private async Task EditAsync()
    {
        if (_model.EditDraft is { } draft)
        {
            PlaylistEditorViewModel editor = PlaylistEditorViewModel.ForEdit(draft, _model.CanEditPrivacy, _model.EditDetailsAsync, Strings);
            _ = await _context.ShowDialog(() => PlaylistDialog.Make(editor, Strings));
        }
    }

    private async Task ConfirmDislikeAsync()
    {
        ContentDialogResult result = await _context.ShowDialog(() => new ContentDialog
        {
            Title = Strings.GetString(StringKeys.DislikeAllSongs),
            Content = new TextBlock
            {
                Text = Strings.GetString(StringKeys.YourCurrentLikesOnTheseSongsAreReplacedThisCantBeUndone),
                TextWrapping = TextWrapping.Wrap,
            },
            PrimaryButtonText = Strings.GetString(StringKeys.DislikeAll),
            CloseButtonText = Strings.GetString(StringKeys.Cancel),
            DefaultButton = ContentDialogButton.Close,
        });
        if (result == ContentDialogResult.Primary)
        {
            RateAll(Rating.Dislike);
        }
    }

    private void RateAll(Rating rating) => NowPlaying.RateAll(rating, _model.AllTrackIdsAsync);
}
