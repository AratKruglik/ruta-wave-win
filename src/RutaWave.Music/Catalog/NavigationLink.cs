namespace RutaWave.Music.Catalog;

/// <summary>
/// Explore tiles and mood / genre buttons.
/// </summary>
public sealed record NavigationLink(
    string Title,
    BrowseTarget Target,
    uint? StripeColor = null);
