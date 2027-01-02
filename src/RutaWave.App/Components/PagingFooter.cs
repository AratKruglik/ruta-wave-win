using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RutaWave.App.Theme;
using RutaWave.Presentation.Browse;
using RutaWave.Presentation.Localization;

namespace RutaWave.App.Components;

/// <summary>The end of a page that loads in parts: a progress ring, or the error with a button to try again.</summary>
internal sealed partial class PagingFooter : UserControl
{
    private readonly IStrings _strings;
    private readonly Action _onRetry;

    public PagingFooter(IStrings strings, Action onRetry)
    {
        _strings = strings;
        _onRetry = onRetry;
        IsTabStop = false;
        MinHeight = 1;
    }

    public void Show(BrowsePaging paging)
    {
        Visibility = paging == BrowsePaging.Done ? Visibility.Collapsed : Visibility.Visible;
        Content = paging switch
        {
            BrowsePaging.Loading => new ProgressRing
            {
                Width = AppResources.Get<double>("Space16"),
                Height = AppResources.Get<double>("Space16"),
                HorizontalAlignment = HorizontalAlignment.Center,
            },
            BrowsePaging.Failed => new InlineErrorRow(_strings, _onRetry),
            _ => null,
        };
    }
}
