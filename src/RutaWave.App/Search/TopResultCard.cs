using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RutaWave.App.Components;
using RutaWave.App.Theme;
using RutaWave.Music.Catalog;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.NowPlaying;

namespace RutaWave.App.Search;

/// <summary>The best match of a search: a large cover, the names and the buttons that fit its type.</summary>
internal sealed partial class TopResultCard : UserControl
{
    private readonly MusicItem _item;
    private readonly IItemHost _host;
    private readonly Button? _subscribe;

    public TopResultCard(MusicItem item, bool? isSubscribed, IItemHost host, Action onToggleSubscribed)
    {
        _item = item;
        _host = host;
        IsTabStop = false;

        StackPanel texts = new() { Spacing = AppResources.Get<double>("Space8"), VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(MakeTitle());
        if (MakeSubtitle() is { } subtitle)
        {
            texts.Children.Add(subtitle);
        }

        StackPanel actions = new()
        {
            Orientation = Orientation.Horizontal,
            Spacing = AppResources.Get<double>("Space8"),
            Margin = new Thickness(0, AppResources.Get<double>("Space8"), 0, 0),
        };
        AddActions(actions);
        if (item is MusicItem.ArtistItem && isSubscribed is not null)
        {
            _subscribe = MakePill("", () =>
            {
                if (_host.AllowsAccountAction(_subscribe!, StringKeys.SignInToSubscribe))
                {
                    onToggleSubscribed();
                }
            });
            actions.Children.Add(_subscribe);
            ShowSubscribed(isSubscribed.Value);
        }

        if (actions.Children.Count > 0)
        {
            texts.Children.Add(actions);
        }

        Grid columns = new() { ColumnSpacing = AppResources.Get<double>("Space24") };
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        columns.Children.Add(MakeCover());
        Grid.SetColumn(texts, 1);
        columns.Children.Add(texts);
        Content = MakePanel(columns);
        AutomationProperties.SetName(this, item.CardTitle());
        ItemMenuFlyout.OnContextRequested(this, position => host.ShowMenu(this, item, new MenuRequest(Position: position)));
    }

    /// <summary>The card before the answer.</summary>
    public static FrameworkElement Placeholder()
    {
        double cover = AppResources.Get<double>("EntityCoverSize");
        StackPanel texts = new() { Spacing = AppResources.Get<double>("Space12"), VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(Skeleton.ShelfTitle());
        texts.Children.Add(Skeleton.Line(160));
        texts.Children.Add(Skeleton.Pill());
        StackPanel columns = new() { Orientation = Orientation.Horizontal, Spacing = AppResources.Get<double>("Space24") };
        columns.Children.Add(Skeleton.Cover(cover, AppResources.Get<double>("RadiusCard")));
        columns.Children.Add(texts);
        return MakePanel(columns);
    }

    public void ShowSubscribed(bool isSubscribed)
    {
        if (_subscribe is not null)
        {
            _subscribe.Content = _host.Strings.GetString(isSubscribed ? StringKeys.Subscribed : StringKeys.Subscribe);
        }
    }

    private static Border MakePanel(FrameworkElement content) => new()
    {
        Background = AppResources.Get<Brush>("SurfaceFillBrush"),
        CornerRadius = AppResources.Get<CornerRadius>("CornerRadiusTile"),
        Padding = new Thickness(AppResources.Get<double>("Space16")),
        Child = content,
    };

    private Button MakeCover()
    {
        double size = AppResources.Get<double>("EntityCoverSize");
        ArtworkImage artwork = new();
        artwork.Show(_item.ThumbnailUrl(), size, size, AppResources.Get<double>("RadiusCard"), isCircle: _item is MusicItem.ArtistItem);
        Button cover = new()
        {
            Content = artwork,
            Style = AppResources.Style("IconButtonLiftStyle"),
            AllowFocusOnInteraction = false,
        };
        ThemeBehavior.SetUseHandCursor(cover, true);
        AutomationProperties.SetName(cover, _item.CardSubtitle() is { } subtitle ? $"{_item.CardTitle()}, {subtitle}" : _item.CardTitle());
        cover.Click += (_, _) => _host.Activate(_item);
        return cover;
    }

    /// <summary>For the pointer only: the cover is the same link for the keyboard and Narrator.</summary>
    private Button MakeTitle()
    {
        Button title = new()
        {
            Content = new TextBlock
            {
                Text = _item.CardTitle(),
                Style = AppResources.Style("ShelfTitleTextStyle"),
                MaxLines = 2,
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextWrapping = TextWrapping.Wrap,
            },
            Style = AppResources.Style("LinkButtonStyle"),
            Foreground = AppResources.Get<Brush>("TextPrimaryBrush"),
            IsTabStop = false,
            AllowFocusOnInteraction = false,
        };
        AutomationProperties.SetAccessibilityView(title, AccessibilityView.Raw);
        title.Click += (_, _) => _host.Activate(_item);
        return title;
    }

    private FrameworkElement? MakeSubtitle()
    {
        if (_item.SubtitleRefs() is { } refs)
        {
            ItemLinks links = new() { TextStyleKey = "BodyTextStyle" };
            links.Show(refs, MusicItemText.SubtitleSeparator, _host.Open);
            return links;
        }

        return _item.CardSubtitle() is { } subtitle
            ? new TextBlock
            {
                Text = subtitle,
                Style = AppResources.Style("BodyTextStyle"),
                Foreground = AppResources.Get<Brush>("TextSecondaryBrush"),
                MaxLines = 2,
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextWrapping = TextWrapping.Wrap,
            }
            : null;
    }

    private void AddActions(StackPanel actions)
    {
        void Play(bool isProminent = true) => Add(StringKeys.Play, () => _host.Play(_item), isProminent);
        void Shuffle(bool isProminent = false) => Add(StringKeys.Shuffle, () => _host.Shuffle(_item), isProminent);
        void Radio() => Add(StringKeys.Radio, () => _host.StartRadio(_item), isProminent: false);
        void Add(string key, Action onClick, bool isProminent) =>
            actions.Children.Add(MakePill(_host.Strings.GetString(key), onClick, isProminent));

        switch (_item)
        {
            case MusicItem.TrackItem:
                Play();
                Radio();
                break;
            case MusicItem.AlbumItem or MusicItem.PlaylistItem:
                Play();
                Shuffle();
                break;
            case MusicItem.ArtistItem:
                Shuffle(isProminent: true);
                Radio();
                break;
            case MusicItem.PodcastItem:
                Play();
                Add(StringKeys.Open, () => _host.Activate(_item), isProminent: false);
                break;
            case MusicItem.EpisodeItem:
                Play();
                break;
        }
    }

    private static Button MakePill(string title, Action onClick, bool isProminent = false)
    {
        Button pill = new()
        {
            Content = title,
            Style = AppResources.Style(isProminent ? "ProminentPillButtonStyle" : "PillButtonStyle"),
            AllowFocusOnInteraction = false,
        };
        pill.Click += (_, _) => onClick();
        return pill;
    }
}
