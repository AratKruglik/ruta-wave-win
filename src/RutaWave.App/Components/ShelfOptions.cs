namespace RutaWave.App.Components;

/// <param name="PageMargin">A carousel runs this far into the margins of its page.</param>
/// <param name="IsPanel">Inside the player page: rows are a plain list.</param>
/// <param name="IsPlaceholder">Draws grey blocks in place of the items.</param>
internal sealed record ShelfOptions(
    double PageMargin = 0,
    bool IsPanel = false,
    string? HiddenArtistId = null,
    bool IsPlaceholder = false);
