namespace RutaWave.Music.Playback;

public static class PlaybackRules
{
    public const double VolumeStep = 0.05;
    public const int MaxEnqueueBatch = 200;
    public static readonly TimeSpan UnavailableSkipDelay = TimeSpan.FromSeconds(3);

    /// <summary>Seconds of playback between two saves of the position for <c>resumeOnStart</c>; pausing and quitting save at once.</summary>
    public const double PositionSaveInterval = 5;

    /// <summary>How close to the saved position a resumed track must report before positions are saved again.</summary>
    public const double ResumeTolerance = 3;

    public static RepeatMode NextRepeat(RepeatMode mode) => mode switch
    {
        RepeatMode.Off => RepeatMode.All,
        RepeatMode.All => RepeatMode.One,
        RepeatMode.One => RepeatMode.Off,
        _ => RepeatMode.Off,
    };

    /// <summary>How many <see cref="PlayerCommand.CycleRepeat"/> commands turn <paramref name="from"/> into <paramref name="to"/>.</summary>
    public static int RepeatSteps(RepeatMode from, RepeatMode to)
    {
        int steps = 0;
        RepeatMode mode = from;
        while (mode != to)
        {
            mode = NextRepeat(mode);
            steps++;
        }

        return steps;
    }

    /// <summary>A fully blocked queue stops at its end instead of looping through error toasts.</summary>
    public static bool ShouldSkipUnavailable(IReadOnlyList<QueueEntry> queue, RepeatMode repeatMode)
    {
        int index = -1;
        for (int i = 0; i < queue.Count; i++)
        {
            if (queue[i].IsCurrent)
            {
                index = i;
                break;
            }
        }

        return index >= 0 && (index < queue.Count - 1 || repeatMode == RepeatMode.All);
    }

    public static double Volume(double level, int steppedBy)
    {
        double stepped = Math.Round((level + steppedBy * VolumeStep) * 100.0, MidpointRounding.AwayFromZero) / 100.0;
        return Math.Clamp(stepped, 0.0, 1.0);
    }
}
