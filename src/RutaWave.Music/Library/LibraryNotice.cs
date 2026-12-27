using RutaWave.Music.Catalog;

namespace RutaWave.Music.Library;

public abstract record LibraryNotice
{
    private LibraryNotice()
    {
    }

    public sealed record RatingFailed : LibraryNotice;

    /// <summary><paramref name="Total"/> counts the loaded songs, so it is not the list's size when a shortfall says the list is incomplete.</summary>
    public sealed record RatedAll(Rating Rating, int Done, int Total, RateAllShortfall? Shortfall) : LibraryNotice;
}
