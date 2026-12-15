using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>Where the Variables tab is scrolled to when the selection changes and comes back.</summary>
public class ScrollPositionScenarioTests
{
    private const double ShortWindow = 400;

    private static ScrollViewer Scroller(VariableGridHarness grid) =>
        grid.Grid.GetVisualDescendants().OfType<ScrollViewer>().First();

    private static void ScrollTo(VariableGridHarness grid, double offsetY)
    {
        ScrollViewer scroller = Scroller(grid);
        scroller.Offset = new Vector(0, offsetY);
        grid.Settle();
    }

    private static void SelectCategory(VariableGridHarness grid, StateSaveCategory category)
    {
        grid.SelectedState.SelectedStateCategorySave = category;
        grid.Settle();
    }

    [AvaloniaFact]
    public void ReselectingAnInstance_AfterACategory_ShowsTheGridAtTheTop()
    {
        using VariableGridHarness grid = new VariableGridHarness(height: ShortWindow);
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        StateSaveCategory category = grid.Project.AddCategory(button, "ButtonCategory");
        grid.Select(label);
        ScrollTo(grid, 600);
        Scroller(grid).Offset.Y.ShouldBe(600);

        SelectCategory(grid, category);
        grid.Select(label);

        Scroller(grid).Offset.Y.ShouldBe(0);
    }

    [AvaloniaFact]
    public void CollapsedCategory_StaysCollapsed_AfterSelectingSomethingElseAndBack()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(label);
        grid.Input.Click(grid.CategoryHeader("Position"));
        try
        {
            grid.Grid.Categories.Single(item => item.Name == "Position").IsExpanded.ShouldBeFalse();

            grid.Select(button);
            grid.Select(label);

            grid.Grid.Categories.Single(item => item.Name == "Position").IsExpanded.ShouldBeFalse();
        }
        finally
        {
            // The expansion memory is shared by every grid and test.
            grid.Grid.Categories.Single(item => item.Name == "Position").IsExpanded = true;
        }
    }
}
