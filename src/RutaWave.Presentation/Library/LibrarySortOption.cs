namespace RutaWave.Presentation.Library;

/// <param name="Id">A local order's id, or the label of an order the server offers.</param>
public sealed record LibrarySortOption(string Id, string Title, bool IsSelected);
