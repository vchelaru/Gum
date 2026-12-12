using Gum.Automation;
using Microsoft.Xna.Framework;
using Shouldly;
using Xunit;

namespace MonoGameGum.IntegrationTests.MonoGameGum;

/// <summary>
/// <see cref="MonoGameFrameStepper"/> on a real <see cref="Game"/>: each step runs one Update at the
/// game's fixed step, however much real time passed since the last one.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class MonoGameFrameStepperTests : BaseTestClass
{
    [Fact]
    public void Step_EachCall_RunsExactlyOneUpdateAtTheTargetElapsedTime()
    {
        SharedGame.HostGame game = SharedGame.CurrentHost;
        bool wasFixedTimeStep = game.IsFixedTimeStep;
        List<TimeSpan> elapsed = new List<TimeSpan>();
        Action<GameTime> record = time => elapsed.Add(time.ElapsedGameTime);
        game.Updated += record;
        try
        {
            MonoGameFrameStepper stepper = new MonoGameFrameStepper(game);

            for (int step = 1; step <= 5; step++)
            {
                if (step == 3)
                {
                    // Real time passing between steps must not add catch-up updates.
                    Thread.Sleep(100);
                }
                stepper.Step();
                elapsed.Count.ShouldBe(step, $"updates after step {step}");
            }

            game.TargetElapsedTime.TotalSeconds.ShouldBe(1.0 / 60, tolerance: 0.000001);
            elapsed.ShouldAllBe(time => time == game.TargetElapsedTime);
        }
        finally
        {
            game.Updated -= record;
            game.IsFixedTimeStep = wasFixedTimeStep;
        }
    }
}
