using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using RenderingLibrary;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// #8797: ClipMode is a drop-down right after Clips Children, Scissor by default, so a ListBox component made in
/// the tool can set Bounds on its clip container.
/// </summary>
public class ClipModeRowScenarioTests
{
    [AvaloniaFact]
    public void ContainerInstance_ClipModeRow_FollowsClipsChildrenAndStoresThePickedMode()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave list = grid.Project.AddComponent("List");
        InstanceSave clipContainer = grid.Project.AddInstance(list, "ClipContainerInstance", "Container");
        grid.Select(clipContainer);

        List<string> shown = grid.ShownMemberNames();
        shown.IndexOf("ClipContainerInstance.ClipMode").ShouldBe(shown.IndexOf("ClipContainerInstance.ClipsChildren") + 1);
        grid.ComboText("ClipMode").ShouldBe("Scissor");

        grid.PickComboItem("ClipMode", "Bounds");

        VariableGridHarness.StoredValue(list, "ClipContainerInstance.ClipMode").ShouldBe(ClipMode.Bounds);
    }
}
