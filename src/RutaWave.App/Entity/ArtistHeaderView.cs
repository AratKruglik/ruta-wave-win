using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RutaWave.App.Components;
using RutaWave.App.Theme;
using RutaWave.Music.Catalog;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Entity;
using RutaWave.Presentation.Localization;

namespace RutaWave.App.Entity;

/// <summary>The photo of an artist, as wide as the page and up to the window's top, and the actions under it (macOS <c>ArtistHeader</c>).</summary>
internal sealed partial class ArtistHeaderView : UserControl
{
    /// <summary>As many times wider than high as YouTube's artist photos are at least; a narrower one is scaled up.</summary>
    private const double PhotoShape = 2;

    private readonly EntityViewModel _model;
    private readonly PageContext _context;
    private readonly ActionRow _actions;
    private ActionPill? _subscribe;

    public ArtistHeaderView(EntityViewModel model, ArtistPage artist, PageContext context)
    {
        _model = model;
        _context = context;
        IsTabStop = false;
        _actions = MakeActions(artist);
        StackPanel stack = new() { Spacing = AppResources.Get<double>("Space16") };
        stack.Children.Add(MakeHero(artist));
        stack.Children.Add(_actions);
        Content = stack;
    }

    private IStrings Strings => _context.Items.Strings;

    /// <summary>The header before the answer.</summary>
    public static Border Placeholder() => new()
    {
        Height = AppResources.Get<double>("ArtistHeroHeight"),
        Background = AppResources.Get<Brush>("SurfaceFillBrush"),
        IsHitTestVisible = false,
    };

    public void SetPageMargin(double margin) => _actions.Margin = new Thickness(margin, 0, margin, 0);

    public void ShowSubscribed(bool? isSubscribed)
    {
        if (_subscribe is not null && isSubscribed is { } value)
        {
            _subscribe.Show(
                Strings.GetString(value ? StringKeys.Subscribed : StringKeys.Subscribe),
                PageActions.Glyph(value ? "IconCheckMarkGlyph" : "IconAddFriendGlyph"),
                isProminent: false);
        }
    }

    private static Grid MakeHero(ArtistPage artist)
    {
        double height = AppResources.Get<double>("ArtistHeroHeight");
        ArtworkImage photo = new() { HorizontalAlignment = HorizontalAlignment.Left };
        Grid hero = new() { Height = height };
        hero.SizeChanged += (_, e) => photo.Show(
            artist.ThumbnailUrl, e.NewSize.Width, height, cornerRadius: 0,
            decodeHeight: AppResources.Get<double>("ContentMaxWidth") / PhotoShape);
        TextBlock name = new()
        {
            Text = artist.Name,
            Style = AppResources.Style("DisplayTextStyle"),
            MaxLines = 2,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.Wrap,
        };
        AutomationProperties.SetHeadingLevel(name, AutomationHeadingLevel.Level1);
        hero.Children.Add(photo);
        hero.Children.Add(new Border
        {
            Background = AppResources.Get<Brush>("HeroFadeBrush"),
            Padding = new Thickness(AppResources.Get<double>("Space24")),
            VerticalAlignment = VerticalAlignment.Bottom,
            Child = name,
        });
        return hero;
    }

    private MusicItem.ArtistItem? ItemOf(ArtistPage artist) =>
        _model.Kind is EntityKind.Artist { BrowseId: var browseId } ? new MusicItem.ArtistItem(new Artist(browseId, artist.Name)) : null;

    private ActionRow MakeActions(ArtistPage artist)
    {
        List<FrameworkElement> buttons = [];
        if (artist.Shuffle is { } shuffle)
        {
            ActionPill pill = new(() => _context.NowPlaying.Play(shuffle));
            pill.Show(Strings.GetString(StringKeys.Shuffle), PageActions.Glyph("IconShuffleGlyph"), isProminent: true);
            buttons.Add(pill);
        }

        if (artist.Radio is { } radio)
        {
            ActionPill pill = new(() => _context.NowPlaying.Play(radio));
            pill.Show(Strings.GetString(StringKeys.Radio), AppResources.PathIcon("IconRadioPathData"), isProminent: false);
            buttons.Add(pill);
        }

        if (artist.IsSubscribed is { } isSubscribed)
        {
            _subscribe = new ActionPill(() =>
            {
                if (_context.Items.AllowsAccountAction(_subscribe!, StringKeys.SignInToSubscribe))
                {
                    _model.ToggleSubscribed();
                }
            });
            ShowSubscribed(isSubscribed);
            buttons.Add(_subscribe);
        }

        if (artist.SubscriberCountText is { } count)
        {
            buttons.Add(new TextBlock
            {
                Text = count,
                Style = AppResources.Style("CaptionTextStyle"),
                Foreground = AppResources.Get<Brush>("TextSecondaryBrush"),
                VerticalAlignment = VerticalAlignment.Center,
            });
        }

        StackPanel? share = null;
        if (_model.ShareUrl is { } url)
        {
            share = new StackPanel { Orientation = Orientation.Horizontal, Spacing = AppResources.Get<double>("Space12") };
            share.Children.Add(PageActions.CopyLinkButton(url, _context));
            share.Children.Add(PageActions.MoreButton(
                _context, () => ItemOf(artist), () => new MenuRequest(new ItemPlace.EntityHeader(IsOwned: false))));
        }

        return new ActionRow(buttons, share, wraps: false);
    }
}
