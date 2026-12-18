using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Picking a base screen in the Variables tab for a screen that has none is one undo step: undo takes the screen
/// back to having no base type, redo sets it again.
/// </summary>
[Trait("Category", "EndToEnd")]
public class ScreenBaseTypeUndoScenarioTests
{
    [AvaloniaFact]
    public void PickingABaseScreen_ForAScreenWithNone_UndoClearsIt_AndRedoSetsItAgain()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ScreenSave main = tree.Project.AddScreen("Main");
        tree.Project.AddScreen("BaseScreen");
        string? before = main.BaseType;
        string.IsNullOrEmpty(before).ShouldBeTrue("a new screen has no base type");
        tree.Click(tree.NodeFor(main));

        tree.Grid.PickComboItem("BaseType", "BaseScreen");
        main.BaseType.ShouldBe("BaseScreen");

        tree.Undo();
        main.BaseType.ShouldBe(before, "after the undo");

        tree.Redo();
        main.BaseType.ShouldBe("BaseScreen", "after the redo");
    }
}
