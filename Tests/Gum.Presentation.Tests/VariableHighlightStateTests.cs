using Gum.DataTypes;
using Gum.ToolStates;
using Shouldly;

namespace Gum.Presentation.Tests;

public class VariableHighlightStateTests
{
    [Fact]
    public void HoveredAndFocusedRows_AreBothHighlighted()
    {
        VariableHighlightState state = new VariableHighlightState();
        InstanceSave box = new InstanceSave { Name = "Box" };
        object widthRow = new object();
        object heightRow = new object();

        state.SetFocused(widthRow, new[] { new HighlightedVariable(box, "Width") });
        state.SetHovered(heightRow, new[] { new HighlightedVariable(box, "Height") });

        state.IsHighlighted(box, "Width").ShouldBeTrue();
        state.IsHighlighted(box, "Height").ShouldBeTrue();
        state.IsHighlighted(box, "X").ShouldBeFalse();
        state.IsHighlighted(new InstanceSave { Name = "Box" }, "Width").ShouldBeFalse("owners match by reference");
    }

    [Fact]
    public void Clear_FromAnotherRow_LeavesTheSlot()
    {
        VariableHighlightState state = new VariableHighlightState();
        InstanceSave box = new InstanceSave { Name = "Box" };
        object widthRow = new object();
        object heightRow = new object();
        int changes = 0;
        state.Changed += () => changes++;

        state.SetHovered(heightRow, new[] { new HighlightedVariable(box, "Height") });
        // A row the pointer left after the next one was entered must not clear the new one.
        state.ClearHovered(widthRow);
        state.ClearFocused(heightRow);

        state.IsHighlighted(box, "Height").ShouldBeTrue();
        changes.ShouldBe(1);

        state.ClearHovered(heightRow);

        state.IsHighlighted(box, "Height").ShouldBeFalse();
        state.HasHighlight.ShouldBeFalse();
        changes.ShouldBe(2);
    }
}
