using RutaWave.Music.Catalog;

namespace RutaWave.Presentation.NowPlaying;

/// <summary>The Related tab (macOS <c>RelatedView</c>).</summary>
public sealed class RelatedViewModel : TrackTabViewModel<BrowsePage>
{
    private readonly TrackTabsModel _tabs;

    public RelatedViewModel(NowPlayingViewModel nowPlaying, TrackTabsModel tabs)
        : base(nowPlaying, tabs, details => details.RelatedBrowseId, tabs.RelatedPhase, tabs.LoadRelatedAsync)
    {
        _tabs = tabs;
        Follow();
    }

    public override void Retry()
    {
        _tabs.DiscardRelated();
        base.Retry();
    }
}
