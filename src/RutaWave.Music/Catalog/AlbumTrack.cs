namespace RutaWave.Music.Catalog;

/// <summary>
/// <c>Track.Artists</c> is usually empty on album rows: show <see cref="PageHeader.Artists"/>.
/// </summary>
public sealed record AlbumTrack(int? Number, Track Track);
