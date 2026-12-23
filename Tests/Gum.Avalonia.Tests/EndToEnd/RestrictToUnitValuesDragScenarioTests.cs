using Avalonia.Headless.XUnit;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>Restrict to unit values rounds a dragged instance's position when the drag ends (#9470).</summary>
public class RestrictToUnitValuesDragScenarioTests
{
    [AvaloniaTheory]
    [InlineData(true, 20f, 19f)]
    [InlineData(false, 20.4f, 18.6f)]
    public void DraggingAnInstanceAtAFraction_LandsOnWholeUnits_OnlyWhenRestricted(bool isRestricted, float expectedX, float expectedY)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ScreenSave screen = grid.Project.AddScreen("Main");
        InstanceSave box = grid.Project.AddInstance(screen, "Box", "Container");
        screen.DefaultState!.SetValue("Box.X", 10.4f, "float");
        screen.DefaultState.SetValue("Box.Y", 30.6f, "float");
        grid.Select(box);

        using (HandlerDrag drag = new HandlerDrag(restrictToUnitValues: isRestricted))
        {
            drag.Move((10, -12));
        }

        ScreenSave saved = grid.ReadSaved(screen);
        ((float)VariableGridHarness.StoredValue(saved, "Box.X")!).ShouldBe(expectedX, 0.001f);
        ((float)VariableGridHarness.StoredValue(saved, "Box.Y")!).ShouldBe(expectedY, 0.001f);
    }
}
