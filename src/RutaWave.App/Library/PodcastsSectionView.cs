using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using RutaWave.App.Components;
using RutaWave.App.Entity;
using RutaWave.App.Theme;
using RutaWave.Presentation.Browse;
using RutaWave.Presentation.Library;
using RutaWave.Presentation.Localization;
using Windows.Foundation;

namespace RutaWave.App.Library;

/// <summary>A title and its list, with a skeleton, an error, a hint and a paging footer of its own.</summary>
internal sealed partial class PodcastsSectionView : UserControl
{
    private const int PrefetchItems = 10;

    private readonly IStrings _strings;
    private readonly string _hintKey;
    private readonly FrameworkElement _list;
    private readonly RepeaterItems _items;
    private readonly Func<FrameworkElement> _makeSkeleton;
    private readonly Action _onRetry;
    private readonly Action _onMore;
    private readonly PagingFooter _footer;

    /// <summary>Stands for the list while there is none: the skeleton, the error or the hint.</summary>
    private readonly Border _instead = new();
    private BrowsePaging _paging = BrowsePaging.Done;
    private bool _isLoading;

    /// <param name="onRetry">Loads the page again.</param>
    /// <param name="onMore">Loads the next part of the list.</param>
    public PodcastsSectionView(
        string titleKey,
        string hintKey,
        IStrings strings,
        FrameworkElement list,
        RepeaterItems items,
        Func<FrameworkElement> makeSkeleton,
        Action onRetry,
        Action onMore,
        Action onRetryMore)
    {
        _strings = strings;
        _hintKey = hintKey;
        _list = list;
        _items = items;
        _makeSkeleton = makeSkeleton;
        _onRetry = onRetry;
        _onMore = onMore;
        _footer = new PagingFooter(strings, onRetryMore);
        IsTabStop = false;
        TextBlock title = new() { Text = strings.GetString(titleKey), Style = AppResources.Style("TitleTextStyle") };
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level2);
        StackPanel stack = new() { Spacing = AppResources.Get<double>("Space16") };
        stack.Children.Add(title);
        stack.Children.Add(_instead);
        stack.Children.Add(list);
        stack.Children.Add(_footer);
        Content = stack;
    }

    public void Show<T>(PodcastsSection<T> section, Func<T, object> itemOf)
    {
        PodcastsSection<T>.Loaded? loaded = section as PodcastsSection<T>.Loaded;
        int shown = _items.Count;
        BrowsePaging paging = _paging;
        _paging = loaded?.Paging ?? BrowsePaging.Done;
        _items.Show(loaded is null ? [] : [.. loaded.Items.Select(itemOf)]);
        _footer.Show(_paging);
        bool wasLoading = _isLoading;
        _isLoading = section is PodcastsSection<T>.Loading;
        if (!_isLoading || !wasLoading)
        {
            _instead.Child = section switch
            {
                PodcastsSection<T>.Loading => _makeSkeleton(),
                PodcastsSection<T>.Failed => new InlineErrorRow(_strings, _onRetry),
                _ when _items.Count == 0 && _paging == BrowsePaging.Done => LibraryTitles.Hint(_strings.GetString(_hintKey)),
                _ => null,
            };
        }

        _instead.Visibility = PageActions.VisibleIf(_instead.Child is not null);
        _list.Visibility = PageActions.VisibleIf(_items.Count > 0);

        // A page that adds no item changes no size, so nothing else would ask for the next one.
        if (paging == BrowsePaging.Loading && _paging == BrowsePaging.Idle && shown == _items.Count)
        {
            _onMore();
        }
    }

    /// <summary>Asks for the next part once the end of the list is some items below what is in sight.</summary>
    public void LoadMoreNear(ScrollViewer scroller)
    {
        if (_paging != BrowsePaging.Idle)
        {
            return;
        }

        double end = TransformToVisual(scroller).TransformPoint(new Point(0, ActualHeight)).Y;
        double prefetched = _items.Count > 0 ? _list.ActualHeight * PrefetchItems / _items.Count : 0;
        if (end - scroller.ViewportHeight <= Math.Max(prefetched, 1))
        {
            _onMore();
        }
    }
}
