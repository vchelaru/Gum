using Gum.Automation;
using Microsoft.Xna.Framework;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Automation;

/// <summary>
/// <see cref="MonoGameFrameStepper"/> writes private <see cref="Game"/> fields, so a MonoGame update
/// that renames or retypes them must fail here rather than in a user's automation run.
/// </summary>
public class MonoGameFrameStepperTests
{
    [Fact]
    public void FieldOf_MissingField_NamesTheFieldAndTheMonoGameVersion()
    {
        GumAutomationException exception = Should.Throw<GumAutomationException>(
            () => MonoGameFrameStepper.FieldOf("_noSuchField", typeof(long)));

        exception.Message.ShouldContain("_noSuchField");
        exception.Message.ShouldContain(typeof(Game).Assembly.GetName().Version!.ToString());
    }

    [Fact]
    public void RequiredFields_ExistOnTheReferencedMonoGame()
    {
        // Throws a GumAutomationException naming the field and the MonoGame version when one is gone.
        MonoGameFrameStepper.RequiredFieldNames.ShouldBe(
            new[] { "_accumulatedElapsedTime", "_previousTicks", "_gameTimer" });
        MonoGameFrameStepper.ValidateFields();
    }
}
