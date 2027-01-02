using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using RutaWave.App.Components;
using RutaWave.App.Entity;
using RutaWave.App.Theme;
using RutaWave.Music.Catalog;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.NowPlaying;

namespace RutaWave.App.PlayerPage;

/// <summary>The Related tab: shelves in one column and a text about the artist (macOS <c>RelatedView</c>).</summary>
internal sealed partial class RelatedView : UserControl
{
    private readonly RelatedViewModel _model;
    private readonly IItemHost _items;

    public RelatedView(RelatedViewModel model, IItemHost items)
    {
        _model = model;
        _items = items;
        IsTabStop = false;
        model.PropertyChanged += OnModelChanged;
        Show();
    }

    private IStrings Strings => _items.Strings;

    public void Close() => _model.PropertyChanged -= OnModelChanged;

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RelatedViewModel.State))
        {
            Show();
        }
    }

    private void Show() => Content = _model.State switch
    {
        TabPhase<BrowsePage>.Loaded { Value: var page } => MakePage(page),
        TabPhase<BrowsePage>.Loading => MakeShelf(Placeholders.Shelf(ShelfLayout.Rows), isPlaceholder: true),
        TabPhase<BrowsePage>.Failed =>
            new LoadErrorView(Strings.GetString(StringKeys.CouldntLoadRelated), Strings, isOnline: true, _model.Retry),
        _ when _model.HasPage => MakeEmpty(),
        _ => new PanelMessage(Strings.GetString(StringKeys.NothingRelatedForThisTrack)),
    };

    private ShelfView MakeShelf(Shelf shelf, bool isPlaceholder = false)
    {
        ShelfView view = new() { VerticalAlignment = VerticalAlignment.Top };
        view.Show(shelf, _items, new ShelfOptions(IsPanel: true, IsPlaceholder: isPlaceholder));
        return view;
    }

    private ScrollViewer MakePage(BrowsePage page)
    {
        StackPanel shelves = new() { Spacing = AppResources.Get<double>("Space32") };
        foreach (Shelf shelf in page.Shelves.Items)
        {
            shelves.Children.Add(MakeShelf(shelf));
        }

        if (page.About is { } about)
        {
            shelves.Children.Add(MakeAbout(about));
        }

        return new ScrollViewer
        {
            Content = shelves,
            HorizontalScrollMode = ScrollMode.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
        };
    }

    private StackPanel MakeAbout(DescriptionShelf about)
    {
        StackPanel block = new() { Spacing = AppResources.Get<double>("Space12") };
        if (about.Title is { } title)
        {
            TextBlock heading = new() { Text = title, Style = AppResources.Style("ShelfTitleTextStyle"), TextWrapping = TextWrapping.Wrap };
            AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
            block.Children.Add(heading);
        }

        block.Children.Add(new ExpandableText(about.Text, Strings));
        return block;
    }

    private StackPanel MakeEmpty()
    {
        Button retry = new()
        {
            Content = Strings.GetString(StringKeys.Retry),
            Style = AppResources.Style("ProminentPillButtonStyle"),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        retry.Click += (_, _) => _model.Retry();
        StackPanel stack = PageMessages.Stack("Space12");
        stack.Children.Add(PageMessages.Text(
            Strings.GetString(StringKeys.NothingRelatedForThisTrack), "TitleTextStyle", "TextPrimaryBrush", AutomationHeadingLevel.Level1));
        stack.Children.Add(retry);
        return stack;
    }
}
