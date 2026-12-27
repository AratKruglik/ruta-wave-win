using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Playback;

public enum LikeStatus
{
    Like,
    Dislike,
    Indifferent,
}

public enum RepeatMode
{
    Off,
    All,
    One,
}

public abstract record PlayerError
{
    private PlayerError() { }

    public sealed record PageLoadFailed : PlayerError;
    public sealed record PlayerTimeout : PlayerError;
    public sealed record Unavailable(VideoId VideoId) : PlayerError;
    public sealed record ContentProcessCrashed : PlayerError;
    public sealed record SignInRequired : PlayerError;
}
