using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Playback;

/// <summary>
/// The track and position to bring back at the next launch.
/// </summary>
public sealed record LastPlayback(VideoId VideoId, PlaylistId? PlaylistId, double Elapsed);

/// <summary>
/// What playback keeps between launches. The player itself forgets everything when it reloads.
/// </summary>
public interface IPlaybackSettings
{
    double Volume { get; set; }
    bool IsMuted { get; set; }
    RepeatMode PlaybackRepeat { get; set; }
    bool Shuffle { get; set; }
    bool ResumeOnStart { get; }
    bool PauseDuringCalls { get; }
    bool ResumeAfterCall { get; }
    LastPlayback? LastPlayback { get; set; }
}
