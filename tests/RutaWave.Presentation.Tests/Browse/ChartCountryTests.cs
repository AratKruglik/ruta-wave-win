using RutaWave.AppSettings;
using RutaWave.Music.Catalog;
using RutaWave.Music.Tests.Library;
using RutaWave.Presentation.Browse;
using Xunit;

namespace RutaWave.Presentation.Tests.Browse;

public sealed class ChartCountryTests : IDisposable
{
    private readonly SingleThreadedContext _context = SingleThreadedContext.Install();
    private readonly Preferences _preferences = new(new InMemorySettingsStore());
    private readonly BrowseTestPages _calls = new();

    private string?[] Countries => [.. _calls.Sources.Cast<BrowseSource.Charts>().Select(source => source.Country)];

    public void Dispose() => _context.Dispose();

    private static Task<ChartsPage> Charts(string? selected) => Task.FromResult(BrowseTestPages.Page(["Top"]) with
    {
        Countries = [new ChartCountry("US", "United States"), new ChartCountry("ZZ", "Global")],
        SelectedCountry = selected,
    });

    private void Load(BrowseViewModel model)
    {
        _ = model.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
        _context.Drain();
    }

    private static string? Selected(BrowseViewModel model) => Assert.IsType<BrowseState.Loaded>(model.State).Content.SelectedCountry;

    [Fact]
    public void RegionIsUsedUntilAnExplicitPick()
    {
        Assert.Equal(new BrowseSource.Charts("DE"), BrowseViewModel.ChartsSource(_preferences, "DE"));
        Assert.Equal(new BrowseSource.Charts(null), BrowseViewModel.ChartsSource(_preferences, null));
        _preferences.ChartCountry = "US";
        Assert.Equal(new BrowseSource.Charts("US"), BrowseViewModel.ChartsSource(_preferences, "DE"));
    }

    [Fact]
    public void ExplicitPickIsPersistedAndRequested()
    {
        BrowseViewModel model = new(
            BrowseViewModel.ChartsSource(_preferences, "DE"), _calls.Loader(_ => Charts("US")), _preferences);
        Load(model);
        model.SelectCountry("ZZ");
        Load(model);
        Assert.Equal(["DE", "ZZ"], Countries);
        Assert.Equal("ZZ", _preferences.ChartCountry);
    }

    [Fact]
    public void RejectedCountryRetriesOnceWithoutItAndKeepsTheStoredPick()
    {
        _preferences.ChartCountry = "US";
        BrowseViewModel model = new(
            new BrowseSource.Charts("US"),
            _calls.Loader(source => source is BrowseSource.Charts { Country: null } ? Charts("ZZ") : throw new HttpRequestException()),
            _preferences);
        Load(model);
        Assert.Equal(["US", null], Countries);
        Assert.Equal("ZZ", Selected(model));
        Assert.Equal("US", _preferences.ChartCountry);
    }

    [Fact]
    public void CountryMissingFromTheListShowsTheResponsesSelection()
    {
        BrowseViewModel model = new(new BrowseSource.Charts("DE"), _calls.Loader(_ => Charts("ZZ")), _preferences);
        Load(model);
        Assert.Equal("ZZ", Selected(model));
        Assert.Null(_preferences.ChartCountry);
    }
}
