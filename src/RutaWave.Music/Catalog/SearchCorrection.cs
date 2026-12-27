namespace RutaWave.Music.Catalog;

/// <summary>
/// "Showing results for X, search instead for Y". <paramref name="OriginalParams"/> forces the original query.
/// </summary>
public sealed record SearchCorrection(
    string CorrectedQuery,
    string OriginalQuery,
    string? OriginalParams);
