namespace RutaWave.Presentation.Navigation;

public abstract record ExploreRoute
{
    private ExploreRoute() { }

    public sealed record NewReleases : ExploreRoute;
    public sealed record Charts : ExploreRoute;
    public sealed record Moods : ExploreRoute;
    public sealed record Mood(string Params) : ExploreRoute;
}
