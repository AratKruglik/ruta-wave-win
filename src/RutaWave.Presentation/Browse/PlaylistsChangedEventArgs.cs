namespace RutaWave.Presentation.Browse;

/// <param name="change">The playlist saved or removed; <see langword="null"/> when only the details of one changed.</param>
public sealed class PlaylistsChangedEventArgs(PlaylistChange? change) : EventArgs
{
    public PlaylistChange? Change { get; } = change;
}
