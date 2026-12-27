using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Library;

/// <summary>A row an <see cref="PlaylistEdit.Add"/> created, with the id the playlist gave it.</summary>
public sealed record AddedPlaylistRow(VideoId VideoId, string SetVideoId);
