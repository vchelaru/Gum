using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;
using WpfDataUi.DataTypes;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>Where the Variables tab is scrolled to when the selection changes and comes back.</summary>
public class ScrollPositionScenarioTests
{
    private const double ShortWindow = 400;

    private static ScrollViewer Scroller(VariableGridHarness grid) =>
        grid.Grid.GetVisualDescendants().OfType<ScrollViewer>().First();

    private static double Offset(VariableGridHarness grid)
    {
        grid.Settle();
        return Scroller(grid).Offset.Y;
    }

    private static void ScrollTo(VariableGridHarness grid, double offsetY)
    {
        Scroller(grid).Offset = new Vector(0, offsetY);
        grid.Settle();
    }

    /// <summary>Scrolls so the viewport's top is <paramref name="below"/> pixels below the top of <paramref name="memberName"/>'s row.</summary>
    private static void ScrollToRow(VariableGridHarness grid, string memberName, double below)
    {
        ScrollTo(grid, RowTop(grid, memberName) + below);
    }

    private static double RowTop(VariableGridHarness grid, string memberName)
    {
        ScrollViewer scroller = Scroller(grid);
        return grid.Row(memberName).TranslatePoint(new Point(0, 0), (Visual)scroller.Content!)!.Value.Y;
    }

    /// <summary>The name of the topmost row in view and how far the viewport's top is below it.</summary>
    private static (string Name, double Below) TopRow(VariableGridHarness grid)
    {
        grid.Settle();
        ScrollViewer scroller = Scroller(grid);
        double offset = scroller.Offset.Y;
        return grid.Grid.LiveContainers
            .Where(row => row.IsEffectivelyVisible)
            .Select(row => (Row: row, Top: row.TranslatePoint(new Point(0, 0), (Visual)scroller.Content!)!.Value.Y))
            .Where(item => item.Top + item.Row.Bounds.Height > offset)
            .OrderBy(item => item.Top)
            .Select(item => (item.Row.Member!.Name, offset - item.Top))
            .First();
    }

    private static void SelectCategory(VariableGridHarness grid, StateSaveCategory category)
    {
        grid.SelectedState.SelectedStateCategorySave = category;
        grid.Settle();
    }

    private static MemberCategory GridCategory(VariableGridHarness grid, string name) =>
        grid.Grid.Categories.Single(item => item.Name == name);

    [AvaloniaFact]
    public void ReselectingAnInstance_AfterACategory_RestoresWhereTheGridWas()
    {
        using VariableGridHarness grid = new VariableGridHarness(height: ShortWindow);
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        StateSaveCategory category = grid.Project.AddCategory(button, "ButtonCategory");
        grid.Select(label);
        ScrollTo(grid, 600);
        Offset(grid).ShouldBe(600);

        SelectCategory(grid, category);
        Offset(grid).ShouldBe(0);
        grid.Select(label);

        Offset(grid).ShouldBe(600, tolerance: 1);
    }

    [AvaloniaFact]
    public void ReturningToAnInstance_AfterACategoryAboveCollapsed_ShowsTheSameTopRow()
    {
        using VariableGridHarness grid = new VariableGridHarness(height: ShortWindow);
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(label);
        ScrollToRow(grid, "Label.Font", below: 5);
        (string Name, double Below) before = TopRow(grid);
        before.Name.ShouldBe("Label.Font");

        grid.Select(button);
        grid.Input.Click(grid.CategoryHeader("Position"));
        try
        {
            grid.Select(label);

            GridCategory(grid, "Position").IsExpanded.ShouldBeFalse();
            (string Name, double Below) after = TopRow(grid);
            after.Name.ShouldBe("Label.Font");
            after.Below.ShouldBe(before.Below, tolerance: 1);
        }
        finally
        {
            // The expansion memory is shared by every grid and test.
            GridCategory(grid, "Position").IsExpanded = true;
        }
    }

    [AvaloniaFact]
    public void ReturningToAnInstance_WhoseTopRowIsGone_ShowsTheTop()
    {
        using VariableGridHarness grid = new VariableGridHarness(height: ShortWindow);
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(label);
        ScrollToRow(grid, "Label.Font", below: 5);

        grid.Select(button);
        label.BaseType = "Sprite";
        grid.Select(label);

        grid.ShownMemberNames().ShouldNotContain("Label.Font");
        Offset(grid).ShouldBe(0);
    }

    [AvaloniaFact]
    public void ReturningToAnInstance_AfterItsElementIsRenamed_ShowsTheTop()
    {
        using VariableGridHarness grid = new VariableGridHarness(height: ShortWindow);
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(label);
        ScrollTo(grid, 600);

        grid.Select(button);
        button.Name = "RenamedButton";
        grid.Select(label);

        Offset(grid).ShouldBe(0);
    }

    [AvaloniaFact]
    public void DeletingTheShownInstance_ShowsItsElementAtTheTop()
    {
        using VariableGridHarness grid = new VariableGridHarness(height: ShortWindow);
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(label);
        ScrollTo(grid, 600);

        button.Instances.Remove(label);
        grid.Select(button);

        Offset(grid).ShouldBe(0);
    }

    [AvaloniaFact]
    public void SwitchingAmongInstances_RestoresEachOnesOwnPosition()
    {
        using VariableGridHarness grid = new VariableGridHarness(height: ShortWindow);
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave first = grid.Project.AddInstance(button, "First", "Text");
        InstanceSave second = grid.Project.AddInstance(button, "Second", "Text");
        InstanceSave third = grid.Project.AddInstance(button, "Third", "Text");
        grid.Select(first);
        ScrollTo(grid, 300);
        grid.Select(second);
        ScrollTo(grid, 700);
        grid.Select(third);
        Offset(grid).ShouldBe(0);

        grid.Select(first);
        Offset(grid).ShouldBe(300, tolerance: 1);
        grid.Select(second);
        Offset(grid).ShouldBe(700, tolerance: 1);
        grid.Select(third);
        Offset(grid).ShouldBe(0);
    }

    [AvaloniaFact]
    public void SelectingNothing_ThenTheInstanceAgain_RestoresItsPosition()
    {
        using VariableGridHarness grid = new VariableGridHarness(height: ShortWindow);
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(label);
        ScrollTo(grid, 600);

        grid.SelectedState.SelectedElement = null;
        grid.Settle();
        grid.Select(label);

        Offset(grid).ShouldBe(600, tolerance: 1);
    }

    [AvaloniaFact]
    public void MultiSelect_ShowsTheTop_AndLeavesEachInstancesPosition()
    {
        using VariableGridHarness grid = new VariableGridHarness(height: ShortWindow);
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave first = grid.Project.AddInstance(button, "First", "Text");
        InstanceSave second = grid.Project.AddInstance(button, "Second", "Text");
        grid.Select(first);
        ScrollTo(grid, 600);

        grid.Select(first, second);
        Offset(grid).ShouldBe(0);
        grid.Select(first);

        Offset(grid).ShouldBe(600, tolerance: 1);
    }

    [AvaloniaFact]
    public void UndoThatReselectsAState_RestoresThatStatesPosition()
    {
        using VariableGridHarness grid = new VariableGridHarness(height: ShortWindow);
        ComponentSave button = grid.Project.AddComponent("Button");
        StateSaveCategory category = grid.Project.AddCategory(button, "ButtonCategory");
        StateSave hover = grid.Project.AddState(button, category, "Hover");
        grid.Select(button);
        grid.Select(hover);
        grid.TypeAndEnter("Width", "321");
        ScrollTo(grid, 200);
        double hoverOffset = Offset(grid);
        hoverOffset.ShouldBeGreaterThan(0);

        grid.Select(grid.SelectedState.SelectedElement!.DefaultState);
        Offset(grid).ShouldBe(0);
        grid.Undo();

        grid.SelectedState.SelectedStateSave!.Name.ShouldBe("Hover");
        Offset(grid).ShouldBe(hoverOffset, tolerance: 1);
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
            GridCategory(grid, "Position").IsExpanded.ShouldBeFalse();

            grid.Select(button);
            grid.Select(label);

            GridCategory(grid, "Position").IsExpanded.ShouldBeFalse();
        }
        finally
        {
            // The expansion memory is shared by every grid and test.
            GridCategory(grid, "Position").IsExpanded = true;
        }
    }
}
