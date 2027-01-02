using RutaWave.Music.Catalog;

namespace RutaWave.Presentation.Browse;

/// <param name="Id">Grows with every change, so that two equal changes in a row still differ.</param>
public sealed record PlaylistChange(Playlist Playlist, bool IsSaved, int Id);
