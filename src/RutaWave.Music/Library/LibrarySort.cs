namespace RutaWave.Music.Library;

/// <summary>
/// A server order of a library section. Choosing it reloads the section with <paramref name="Continuation"/>.
/// </summary>
public sealed record LibrarySort(
    string Title,
    string Continuation,
    bool IsSelected = false);
