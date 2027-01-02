using RutaWave.Music.Catalog;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;

namespace RutaWave.Presentation.Browse;

/// <summary>What each page says when it has nothing to show. All <see cref="StringKeys"/> keys.</summary>
public static class BrowsePageTexts
{
    public static string ErrorTitleKey(this BrowseSource source) => source switch
    {
        BrowseSource.Home => StringKeys.CouldntLoadHome,
        BrowseSource.Charts => StringKeys.CouldntLoadCharts,
        BrowseSource.Target { Value.BrowseId: var id } => id switch
        {
            _ when id == BrowseTarget.Explore.BrowseId => StringKeys.CouldntLoadExplore,
            _ when id == BrowseTarget.NewReleases.BrowseId => StringKeys.CouldntLoadNewReleases,
            _ when id == BrowseTarget.MoodsAndGenres.BrowseId => StringKeys.CouldntLoadMoodsGenres,
            BrowseRouting.MoodCategoryId => StringKeys.CouldntLoadThisCategory,
            _ => StringKeys.CouldntLoadThisPage,
        },
        _ => throw new ArgumentOutOfRangeException(nameof(source)),
    };

    public static (string TitleKey, string MessageKey) EmptyKeys(this BrowseSource source) => source switch
    {
        BrowseSource.Home => (StringKeys.YourHomePageIsEmpty, StringKeys.PlayAFewSongsAndRecommendationsWillShowUpHere),
        BrowseSource.Charts => (StringKeys.NoChartsForThisCountry, StringKeys.PickAnotherCountryAbove),
        BrowseSource.Target { Value.BrowseId: var id } => id switch
        {
            _ when id == BrowseTarget.Explore.BrowseId =>
                (StringKeys.NothingToExploreRightNow, StringKeys.NewReleasesChartsAndMoodsWillShowUpHereTryAgainLater),
            _ when id == BrowseTarget.NewReleases.BrowseId =>
                (StringKeys.NoNewReleasesRightNow, StringKeys.NewAlbumsAndSinglesWillShowUpHereAsTheyComeOut),
            _ when id == BrowseTarget.MoodsAndGenres.BrowseId || id == BrowseRouting.MoodCategoryId =>
                (StringKeys.NothingInThisCategoryYet, StringKeys.PlaylistsForThisMoodWillShowUpHere),
            _ => (StringKeys.NothingMoreHere, StringKeys.ThisListHasNoItemsYet),
        },
        _ => throw new ArgumentOutOfRangeException(nameof(source)),
    };
}
