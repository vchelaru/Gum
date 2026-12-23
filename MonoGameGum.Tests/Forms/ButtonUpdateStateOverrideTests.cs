using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Automation;
using Gum.Forms.Controls;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using Shouldly;
using System.Collections.Generic;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// Every change of a Button's look goes through the virtual UpdateState, and an override can read the applied state
/// once the base call returns.
/// </summary>
public class ButtonUpdateStateOverrideTests : BeginnerDriverTestBase
{
    private class RecordingButton : Button
    {
        public List<string?> Seen { get; } = new();

        public RecordingButton(InteractiveGue visual) : base(visual) { }

        public override void UpdateState()
        {
            base.UpdateState();
            Seen.Add(Visual.GetAppliedState("ButtonCategory"));
        }
    }

    [Fact]
    public void UpdateState_Override_SeesTheStateAppliedByEachInteraction()
    {
        RecordingButton button = new RecordingButton(CreateVisual(
            "Enabled", "Highlighted", "Pushed", "Disabled", "Focused", "HighlightedFocused", "DisabledFocused"));
        // Attaching the visual applies a state.
        button.Seen.ShouldBe(new string?[] { "Enabled" });
        AddToRoot(button, "Recorded");
        (int x, int y) = Driver.CenterOf("Recorded");
        List<string?> perStep = new();
        void Record()
        {
            // An interaction that skips the override leaves nothing here.
            perStep.Add(button.Seen.Count == 0 ? "no call" : button.Seen[^1]);
            button.Seen.ShouldNotContain((string?)null);
            button.Seen.Clear();
        }
        // The cursor starts over the button.
        Driver.MoveTo(x + 300, y + 300);
        button.Seen.Clear();

        Driver.MoveTo(x, y);
        Record();
        Driver.SetButton(MouseButton.Primary, held: true);
        Record();
        Driver.SetButton(MouseButton.Primary, held: false);
        Record();
        Driver.MoveTo(x + 300, y + 300);
        Record();
        button.IsEnabled = false;
        Record();
        button.IsEnabled = true;
        Record();
        button.IsFocused = true;
        Record();

        perStep.ShouldBe(new string?[] { "Highlighted", "Pushed", "Highlighted", "Enabled", "Disabled", "Enabled", "Focused" });
    }

    [Fact]
    public void UpdateState_OverrideOnVisualLackingFocusedStates_SeesTheFallbackState()
    {
        RecordingButton button = new RecordingButton(CreateVisual("Enabled", "Highlighted", "Pushed", "Disabled"));
        AddToRoot(button, "Recorded");
        button.AllowFocusWhenDisabled = true;
        Driver.MoveTo(400, 400);
        button.Seen.Clear();

        button.IsFocused = true;
        button.Seen.ShouldNotBeEmpty();
        button.Seen.ShouldAllBe(state => state == "Enabled");
        button.Seen.Clear();
        button.IsEnabled = false;

        button.Seen.ShouldNotBeEmpty();
        button.Seen.ShouldAllBe(state => state == "Disabled");
        button.Seen.Clear();
        button.IsEnabled = true;

        // Focused again, which falls back to Enabled.
        button.Seen.ShouldNotBeEmpty();
        button.Seen[^1].ShouldBe("Enabled");
    }

    private static InteractiveGue CreateVisual(params string[] stateNames)
    {
        InteractiveGue visual = new InteractiveGue(new InvisibleRenderable())
        {
            HasEvents = true,
            WidthUnits = DimensionUnitType.Absolute,
            HeightUnits = DimensionUnitType.Absolute,
            Width = 100,
            Height = 30,
        };
        StateSaveCategory category = new StateSaveCategory { Name = "ButtonCategory" };
        foreach (string stateName in stateNames)
        {
            category.States.Add(new StateSave { Name = stateName });
        }
        visual.AddCategory(category);
        return visual;
    }
}
