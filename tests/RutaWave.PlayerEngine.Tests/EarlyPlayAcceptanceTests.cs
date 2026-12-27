using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.PlayerEngine.Tests;

/// <summary>#305 AC-4, "no audible start from 0:00": the pause hold has to outlast a Play given before the seek.</summary>
public class EarlyPlayAcceptanceTests
{
    [Fact]
    public void Ac4_PlayDuringAResumeIsRememberedAndNothingSoundsBeforeTheSeek()
    {
        PlayerCommand[] commands = [new PlayerCommand.Play(), new PlayerCommand.TogglePlay()];
        foreach (PlayerCommand command in commands)
        {
            PlayerEngine engine = new(new FakePlayerWebViewFactory(), _ => Task.FromResult(true));
            engine.Target = (VideoId.Create("abc"), null);
            engine.ResumeAt = 42;
            engine.HoldsPause = true;
            engine.Send(command);
            Assert.True(engine.StartsPlayback);
            Assert.True(engine.HoldsPause);
        }
    }
}
