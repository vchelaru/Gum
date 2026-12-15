using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;
using WpfDataUi.DataTypes;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// Where the Variables tab is scrolled to when the selection changes. Each kind of selection (any
/// instance, an element's state, a category) returns to the row the user last scrolled to; otherwise
/// the grid keeps the offset it has.
/// </summary>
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

    private static double MaxOffset(VariableGridHarness grid)
    {
        ScrollViewer scroller = Scroller(grid);
        return Math.Max(0, scroller.Extent.Height - scroller.Viewport.Height);
    }

    /// <summary>Sets the offset from code, as a restore or a row brought into view does.</summary>
    private static void ScrollFromCode(VariableGridHarness grid, double offsetY)
    {
        Scroller(grid).Offset = new Vector(0, offsetY);
        grid.Settle();
    }

    /// <summary>Turns the mouse wheel over the grid's labels (negative scrolls down) and returns the new offset.</summary>
    private static double Wheel(VariableGridHarness grid, double notches)
    {
        Point overLabels = grid.Grid.TranslatePoint(new Point(30, 150), grid.Input.Window)!.Value;
        grid.Input.Wheel(overLabels, notches);
        return Offset(grid);
    }

    /// <summary>
    /// The topmost row in view, without its instance prefix ("X" for "Label.X"), and how far the
    /// viewport's top is below it.
    /// </summary>
    private static (string Name, double Below) TopRow(VariableGridHarness grid)
    {
        grid.Settle();
        ScrollViewer scroller = Scroller(grid);
        double offset = scroller.Offset.Y;
        string prefix = grid.SelectedState.SelectedInstance is InstanceSave instance ? instance.Name + "." : "";
        (string name, double below) = grid.Grid.LiveContainers
            .Where(row => row.IsEffectivelyVisible)
            .Select(row => (Row: row, Top: row.TranslatePoint(new Point(0, 0), (Visual)scroller.Content!)!.Value.Y))
            .Where(item => item.Top + item.Row.Bounds.Height > offset)
            // Paired rows (Width and Height) share a top; the name settles which one is reported.
            .OrderBy(item => Math.Round(item.Top)).ThenBy(item => item.Row.Member!.Name, StringComparer.Ordinal)
            .Select(item => (item.Row.Member!.Name, offset - item.Top))
            .First();
        return (prefix.Length > 0 && name.StartsWith(prefix) ? name.Substring(prefix.Length) : name, below);
    }

    private static void SelectCategory(VariableGridHarness grid, StateSaveCategory category)
    {
        grid.SelectedState.SelectedStateCategorySave = category;
        grid.Settle();
    }

    private static MemberCategory GridCategory(VariableGridHarness grid, string name) =>
        grid.Grid.Categories.Single(item => item.Name == name);

    [AvaloniaFact]
    public void ReselectingAnInstance_AfterACategory_RestoresWhereTheUserScrolled()
    {
        using VariableGridHarness grid = new VariableGridHarness(height: ShortWindow);
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        StateSaveCategory category = grid.Project.AddCategory(button, "ButtonCategory");
        grid.Select(label);
        double scrolled = Wheel(grid, -6);
        scrolled.ShouldBeGreaterThan(0);

        SelectCategory(grid, category);
        Offset(grid).ShouldBe(0);
        grid.Select(label);

        Offset(grid).ShouldBe(scrolled, tolerance: 1);
    }

    [AvaloniaFact]
    public void RefreshingTheSameSelection_LeavesTheScrollAlone()
    {
        using VariableGridHarness grid = new VariableGridHarness(height: ShortWindow);
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(label);
        Wheel(grid, -6);
        // A row brought into view, as a Set by link does.
        ScrollFromCode(grid, 100);

        grid.GridManager.RefreshEntireGrid(force: true);

        Offset(grid).ShouldBe(100, tolerance: 1);
    }

    [AvaloniaFact]
    public void DraggingTheScrollBar_IsRemembered()
    {
        using VariableGridHarness grid = new VariableGridHarness(height: ShortWindow);
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        StateSaveCategory category = grid.Project.AddCategory(button, "ButtonCategory");
        grid.Select(label);
        Thumb thumb = Scroller(grid).GetVisualDescendants().OfType<Thumb>()
            .First(item => item.FindAncestorOfType<ScrollBar>() != null && item.IsEffectivelyVisible);
        Point start = grid.Input.CenterOf(thumb);
        grid.Input.PressLeftAt(start);
        grid.Input.MoveWithLeftHeld(new Point(start.X, start.Y + 60));
        grid.Input.Window.MouseUp(new Point(start.X, start.Y + 60), MouseButton.Left, RawInputModifiers.None);
        double dragged = Offset(grid);
        dragged.ShouldBeGreaterThan(0);
        int userScrolls = 0;
        grid.Grid.UserScrolled += (_, _) => userScrolls++;
        // Released, so scrolling from code is no longer the user's.
        ScrollFromCode(grid, dragged + 50);
        ScrollFromCode(grid, dragged);
        userScrolls.ShouldBe(0);

        SelectCategory(grid, category);
        grid.Select(label);

        Offset(grid).ShouldBe(dragged, tolerance: 1);
    }

    [AvaloniaFact]
    public void AWheelTurnThatScrollsNothing_DoesNotClaimTheNextScrollFromCode()
    {
        using VariableGridHarness grid = new VariableGridHarness(height: ShortWindow);
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(label);
        int userScrolls = 0;
        grid.Grid.UserScrolled += (_, _) => userScrolls++;

        // Already at the top, so turning up scrolls nothing.
        Wheel(grid, 3).ShouldBe(0);
        ScrollFromCode(grid, 300);

        userScrolls.ShouldBe(0);
    }

    [AvaloniaFact]
    public void ScrollingFromCode_IsNotRemembered()
    {
        using VariableGridHarness grid = new VariableGridHarness(height: ShortWindow);
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        StateSaveCategory category = grid.Project.AddCategory(button, "ButtonCategory");
        grid.Select(label);
        ScrollFromCode(grid, 600);

        SelectCategory(grid, category);
        grid.Select(label);

        // Nothing was remembered, so the offset the category left stays.
        Offset(grid).ShouldBe(0);
    }

    [AvaloniaFact]
    public void ARestore_DoesNotCountAsTheUserScrolling()
    {
        using VariableGridHarness grid = new VariableGridHarness(height: ShortWindow);
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        StateSaveCategory category = grid.Project.AddCategory(button, "ButtonCategory");
        grid.Select(label);
        Wheel(grid, -6);
        SelectCategory(grid, category);
        int userScrolls = 0;
        grid.Grid.UserScrolled += (_, _) => userScrolls++;

        grid.Select(label);

        Offset(grid).ShouldBeGreaterThan(0);
        userScrolls.ShouldBe(0);
    }

    [AvaloniaFact]
    public void SwitchingAmongInstances_ShowsTheRowLastScrolledTo()
    {
        using VariableGridHarness grid = new VariableGridHarness(height: ShortWindow);
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave first = grid.Project.AddInstance(button, "First", "Text");
        InstanceSave second = grid.Project.AddInstance(button, "Second", "Text");
        InstanceSave third = grid.Project.AddInstance(button, "Third", "Text");
        grid.Select(first);
        Wheel(grid, -4);
        grid.Select(second);
        // A little further on one instance becomes the row every instance shows.
        Wheel(grid, -1);
        (string Name, double Below) scrolled = TopRow(grid);

        foreach (InstanceSave instance in new[] { third, first, second, third })
        {
            grid.Select(instance);
            (string Name, double Below) shown = TopRow(grid);
            shown.Name.ShouldBe(scrolled.Name);
            shown.Below.ShouldBe(scrolled.Below, tolerance: 1);
        }
    }

    [AvaloniaFact]
    public void FromARectangleToACircle_TheSameVariableStaysOnTop()
    {
        using VariableGridHarness grid = new VariableGridHarness(height: ShortWindow);
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave rectangle = grid.Project.AddInstance(button, "Box", "Rectangle");
        InstanceSave circle = grid.Project.AddInstance(button, "Dot", "Circle");
        grid.Select(rectangle);
        Wheel(grid, -3);
        (string Name, double Below) scrolled = TopRow(grid);

        grid.Select(circle);

        (string Name, double Below) shown = TopRow(grid);
        shown.Name.ShouldBe(scrolled.Name);
        shown.Below.ShouldBe(scrolled.Below, tolerance: 1);
    }

    [AvaloniaFact]
    public void ARowTheNewSelectionLacks_LeavesTheScrollAlone()
    {
        using VariableGridHarness grid = new VariableGridHarness(height: ShortWindow);
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        InstanceSave box = grid.Project.AddInstance(button, "Box", "Rectangle");
        grid.Select(label);
        double fontTop = grid.Row("Label.Font").TranslatePoint(new Point(0, 0), (Visual)Scroller(grid).Content!)!.Value.Y;
        ScrollFromCode(grid, fontTop - 20);
        double before = Wheel(grid, -1);
        string topRow = TopRow(grid).Name;

        grid.Select(box);

        grid.ShownMemberNames().ShouldNotContain("Box." + topRow);
        Offset(grid).ShouldBe(Math.Min(before, MaxOffset(grid)), tolerance: 1);
    }

    [AvaloniaFact]
    public void ScrollingBackToTheTop_ForgetsThePosition()
    {
        using VariableGridHarness grid = new VariableGridHarness(height: ShortWindow);
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        StateSaveCategory category = grid.Project.AddCategory(button, "ButtonCategory");
        grid.Select(label);
        Wheel(grid, -6);
        Wheel(grid, 20).ShouldBe(0);

        SelectCategory(grid, category);
        grid.Select(label);

        Offset(grid).ShouldBe(0);
    }

    [AvaloniaFact]
    public void ReturningToAnInstance_AfterACategoryAboveCollapsed_ShowsTheSameTopRow()
    {
        using VariableGridHarness grid = new VariableGridHarness(height: ShortWindow);
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(label);
        Wheel(grid, -8);
        (string Name, double Below) before = TopRow(grid);

        grid.Select(button);
        grid.Input.Click(grid.CategoryHeader("Position"));
        try
        {
            grid.Select(label);

            GridCategory(grid, "Position").IsExpanded.ShouldBeFalse();
            (string Name, double Below) after = TopRow(grid);
            after.Name.ShouldBe(before.Name);
            after.Below.ShouldBe(before.Below, tolerance: 1);
        }
        finally
        {
            // The expansion memory is shared by every grid and test.
            GridCategory(grid, "Position").IsExpanded = true;
        }
    }

    [AvaloniaFact]
    public void ReturningToAnInstance_AfterItsElementIsRenamed_StillRestores()
    {
        using VariableGridHarness grid = new VariableGridHarness(height: ShortWindow);
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        StateSaveCategory category = grid.Project.AddCategory(button, "ButtonCategory");
        grid.Select(label);
        double scrolled = Wheel(grid, -6);

        SelectCategory(grid, category);
        button.Name = "RenamedButton";
        grid.Select(label);

        Offset(grid).ShouldBe(scrolled, tolerance: 1);
    }

    [AvaloniaFact]
    public void DeletingTheShownInstance_ShowsItsElementWithoutError()
    {
        using VariableGridHarness grid = new VariableGridHarness(height: ShortWindow);
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(label);
        Wheel(grid, -6);

        button.Instances.Remove(label);
        grid.Select(button);

        grid.SelectedState.SelectedInstance.ShouldBeNull();
        grid.ShownMemberNames().ShouldNotBeEmpty();
    }

    [AvaloniaFact]
    public void SelectingNothing_ThenTheInstanceAgain_RestoresItsPosition()
    {
        using VariableGridHarness grid = new VariableGridHarness(height: ShortWindow);
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(label);
        double scrolled = Wheel(grid, -6);

        grid.SelectedState.SelectedElement = null;
        grid.Settle();
        Offset(grid).ShouldBe(0);
        grid.Select(label);

        Offset(grid).ShouldBe(scrolled, tolerance: 1);
    }

    [AvaloniaFact]
    public void ScrollingAMultiSelection_IsNotRemembered()
    {
        using VariableGridHarness grid = new VariableGridHarness(height: ShortWindow);
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave first = grid.Project.AddInstance(button, "First", "Text");
        InstanceSave second = grid.Project.AddInstance(button, "Second", "Text");
        grid.Select(first);
        double firstOffset = Wheel(grid, -4);

        grid.Select(first, second);
        Wheel(grid, -4).ShouldBeGreaterThan(firstOffset);
        grid.Select(first);

        Offset(grid).ShouldBe(firstOffset, tolerance: 1);
    }

    [AvaloniaFact]
    public void UndoThatReselectsAState_ShowsWhereTheStatesWereLastScrolled()
    {
        using VariableGridHarness grid = new VariableGridHarness(height: ShortWindow);
        ComponentSave button = grid.Project.AddComponent("Button");
        StateSaveCategory category = grid.Project.AddCategory(button, "ButtonCategory");
        StateSave hover = grid.Project.AddState(button, category, "Hover");
        grid.Select(button);
        grid.Select(hover);
        grid.TypeAndEnter("Width", "321");
        double hoverOffset = Wheel(grid, -3);
        grid.Select(grid.SelectedState.SelectedElement!.DefaultState);
        Offset(grid).ShouldBe(hoverOffset, tolerance: 1);
        double lastOffset = Wheel(grid, -3);
        lastOffset.ShouldBeGreaterThan(hoverOffset);

        grid.Undo();

        grid.SelectedState.SelectedStateSave!.Name.ShouldBe("Hover");
        Offset(grid).ShouldBe(lastOffset, tolerance: 1);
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
