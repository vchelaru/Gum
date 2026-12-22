using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// Is Slot decides which instances inside a component instance the Parent drop-down lists (#2108); any
/// other one is left out on purpose and can still be typed (#9452).
/// </summary>
public class ParentInsideComponentInstanceScenarioTests
{
    private static (ScreenSave Screen, InstanceSave Label) Build(VariableGridHarness grid)
    {
        ComponentSave window = grid.Project.AddComponent("Window");
        grid.Project.AddInstance(window, "Body", "Container");
        grid.Project.AddInstance(window, "Footer", "Container").IsSlot = true;
        ScreenSave screen = grid.Project.AddScreen("MainScreen");
        grid.Project.AddInstance(screen, "MyWindow", "Window");
        InstanceSave label = grid.Project.AddInstance(screen, "Label", "Text");
        grid.Select(label);
        return (screen, label);
    }

    [AvaloniaFact]
    public void ParentList_NonSlotInnerInstance_IsNotListed()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        Build(grid);

        grid.Combo("Parent").Items.Select(item => item!.ToString())
            .ShouldBe(["<NONE>", "MyWindow", "MyWindow.Footer"]);
    }

    [AvaloniaFact]
    public void TypeParent_NonSlotInnerInstance_IsStoredAndSaved()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ScreenSave screen, InstanceSave label) = Build(grid);

        grid.PickComboItem("Parent", "MyWindow.Footer");
        grid.TypeAndEnter("Parent", "MyWindow.Body");

        VariableGridHarness.StoredValue(screen, "Label.Parent").ShouldBe("MyWindow.Body");
        grid.ComboText("Parent").ShouldBe("MyWindow.Body");
        grid.Select(screen);
        grid.Select(label);
        grid.ComboText("Parent").ShouldBe("MyWindow.Body");
        grid.PickComboItem("Parent", "MyWindow");
        grid.TypeAndLeave("Parent", "MyWindow.Body");
        VariableGridHarness.StoredValue(screen, "Label.Parent").ShouldBe("MyWindow.Body");
        grid.ReadSaved(screen).DefaultState!.GetValue("Label.Parent").ShouldBe("MyWindow.Body");
        grid.Undo();
        VariableGridHarness.StoredValue(grid.SelectedState.SelectedElement!, "Label.Parent").ShouldBe("MyWindow");
    }
}
