using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Gum.Avalonia.Canvas;
using Gum.Commands;
using Gum.Dialogs;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ToolStates;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>Hovering or focusing a Variables tab row reports its variable for the canvas to show (#9050).</summary>
public class VariableRowHighlightScenarioTests
{
    private static IVariableHighlightState Highlight => TestAppBuilder.Services.GetRequiredService<IVariableHighlightState>();

    private static void Hover(VariableGridHarness grid, string memberName) =>
        grid.Input.Hover(grid.Input.CenterOf(grid.TextField(memberName)));

    private static void HoverAway(VariableGridHarness grid) => grid.Input.Hover(new Point(1, 1599));

    [AvaloniaFact]
    public void HoveredAndFocusedRows_AreBothReported_ForTheInstanceOrTheElement()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave box = grid.Project.AddInstance(button, "Box", "Rectangle");
        grid.Select(box);

        Hover(grid, "Width");
        Highlight.IsHighlighted(box, "Width").ShouldBeTrue();

        grid.TextField("Width").Focus();
        Hover(grid, "Height");
        Highlight.IsHighlighted(box, "Width").ShouldBeTrue("the focused row");
        Highlight.IsHighlighted(box, "Height").ShouldBeTrue("the hovered row");

        HoverAway(grid);
        grid.TextField("X").Focus();
        grid.Settle();
        Highlight.IsHighlighted(box, "Width").ShouldBeFalse();
        Highlight.IsHighlighted(box, "Height").ShouldBeFalse();

        grid.Select(button);
        Hover(grid, "Width");
        Highlight.IsHighlighted(button, "Width").ShouldBeTrue("the element's own row");
        HoverAway(grid);
    }

    [AvaloniaFact]
    public void LabelScrub_KeepsTheRowHighlighted_UntilReleasedAway()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave box = grid.Project.AddInstance(button, "Box", "Rectangle");
        grid.Select(box);
        grid.Settle();
        Point start = grid.Input.CenterOf(grid.Editor<AvaloniaDataUi.Controls.TextBoxDisplay>("Width").LabelHost);
        grid.Input.Hover(start);
        Highlight.IsHighlighted(box, "Width").ShouldBeTrue("hovered");

        // Pressing the label captures the pointer, which Avalonia reports as leaving the row.
        grid.Input.PressLeftAt(start);
        Highlight.IsHighlighted(box, "Width").ShouldBeTrue("pressed");
        grid.Input.MoveWithLeftHeld(start + new Point(10, 0));
        Highlight.IsHighlighted(box, "Width").ShouldBeTrue("first scrub step");
        grid.Settle();
        Highlight.IsHighlighted(box, "Width").ShouldBeTrue("after the grid settles");
        grid.Input.MoveWithLeftHeld(start + new Point(400, 300));
        grid.Settle();
        Highlight.IsHighlighted(box, "Width").ShouldBeTrue("dragged off the row");

        grid.Input.Window.MouseUp(start + new Point(400, 300), global::Avalonia.Input.MouseButton.Left, global::Avalonia.Input.RawInputModifiers.None);
        grid.Settle();
        Highlight.IsHighlighted(box, "Width").ShouldBeFalse("released away from the row");

        grid.Input.Hover(start);
        grid.Input.PressLeftAt(start);
        grid.Input.MoveWithLeftHeld(start + new Point(5, 0));
        grid.Input.Window.MouseUp(start + new Point(5, 0), global::Avalonia.Input.MouseButton.Left, global::Avalonia.Input.RawInputModifiers.None);
        grid.Settle();
        Highlight.IsHighlighted(box, "Width").ShouldBeTrue("released over the row");
        HoverAway(grid);
    }

    [AvaloniaFact]
    public void ClickingFromOneFieldToAnother_LeavesOnlyTheSecondHighlighted()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave box = grid.Project.AddInstance(button, "Box", "Rectangle");
        grid.Select(box);
        grid.Settle();

        foreach ((string first, string second) in new[] { ("Width", "Height"), ("Height", "Width") })
        {
            Point firstField = grid.Input.CenterOf(grid.TextField(first));
            grid.Input.Hover(firstField);
            grid.Input.ClickAt(firstField);
            grid.Settle();
            Point secondField = grid.Input.CenterOf(grid.TextField(second));
            grid.Input.Hover(secondField);
            grid.Input.ClickAt(secondField);
            grid.Settle();

            Highlight.IsHighlighted(box, second).ShouldBeTrue(second);
            Highlight.IsHighlighted(box, first).ShouldBeFalse(first + " after clicking " + second);
        }
        HoverAway(grid);
    }

    [AvaloniaFact]
    public void FocusMovedInCode_RequestsACanvasRedraw()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        grid.Select(button);
        ICanvasRedrawScheduler scheduler = TestAppBuilder.Services.GetRequiredService<ICanvasRedrawScheduler>();
        long before = scheduler.RequestCount;

        grid.TextField("Width").Focus();

        Highlight.IsHighlighted(button, "Width").ShouldBeTrue();
        scheduler.RequestCount.ShouldBeGreaterThan(before);
        grid.TextField("X").Focus();
    }

    [AvaloniaFact]
    public void MultiSelectRow_ReportsEverySelectedInstance()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave a = grid.Project.AddInstance(button, "A", "Rectangle");
        InstanceSave b = grid.Project.AddInstance(button, "B", "Rectangle");
        grid.Select(a, b);

        Hover(grid, "Width");

        Highlight.IsHighlighted(a, "Width").ShouldBeTrue();
        Highlight.IsHighlighted(b, "Width").ShouldBeTrue();
        HoverAway(grid);
    }

    [AvaloniaFact]
    public void ExposedVariableRow_ReportsTheInnerInstance()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave caption = grid.Project.AddInstance(button, "Caption", "Rectangle");
        using (grid.UndoManager.RequestLock(button))
        {
            button.DefaultState.Variables.Add(new VariableSave
            {
                Name = "Caption.Width", Type = "float", Value = 30f, SetsValue = true, ExposedAsName = "CaptionWidth",
            });
        }
        ComponentSave menu = grid.Project.AddComponent("Menu");
        InstanceSave ok = grid.Project.AddInstance(menu, "Ok", "Button");

        grid.Select(button);
        Hover(grid, "CaptionWidth");
        Highlight.IsHighlighted(caption, "Width").ShouldBeTrue("the element's exposed row");
        Highlight.IsHighlighted(button, "CaptionWidth").ShouldBeFalse();

        grid.Select(ok);
        Hover(grid, "CaptionWidth");
        Highlight.IsHighlighted(caption, "Width").ShouldBeTrue("an instance's row for what its component exposes");
        HoverAway(grid);
    }

    [AvaloniaFact]
    public void RowRebuiltOrRetargeted_UnderThePointer_DropsItsHighlight()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave first = grid.Project.AddInstance(button, "First", "Rectangle");
        InstanceSave second = grid.Project.AddInstance(button, "Second", "Rectangle");
        grid.Select(first);

        // Selecting another instance of the same type re-points the hovered row in place; the
        // highlight follows it.
        Hover(grid, "Width");
        Highlight.IsHighlighted(first, "Width").ShouldBeTrue();
        var widthRow = grid.Member("Width");
        grid.Select(second);
        grid.Member("Width").ShouldBeSameAs(widthRow, "the row should have been retargeted, not rebuilt");
        Highlight.IsHighlighted(first, "Width").ShouldBeFalse();
        Highlight.IsHighlighted(second, "Width").ShouldBeTrue();

        // Filtering the row away takes it off the screen without a pointer exit.
        grid.ViewModel.VariableFilterText = "Height";
        grid.Settle();
        Highlight.HasHighlight.ShouldBeFalse();
        grid.ViewModel.VariableFilterText = "";
        HoverAway(grid);
    }

    [AvaloniaFact]
    public void SelectingTheElement_WhileAnInstanceRowIsHoveredAndFocused_StopsReportingIt()
    {
        // The instance's rows are hidden rather than removed, so no exit or lost-focus event comes.
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave box = grid.Project.AddInstance(button, "Box", "Rectangle");
        grid.Select(box);
        grid.TextField("Width").Focus();
        Hover(grid, "Width");

        grid.Select(button);

        Highlight.IsHighlighted(box, "Width").ShouldBeFalse();
        HoverAway(grid);
    }

    private static void HoverAndFocusWidthAndHeight(VariableGridHarness grid)
    {
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave box = grid.Project.AddInstance(button, "Box", "Rectangle");
        grid.Select(box);
        grid.TextField("Width").Focus();
        Hover(grid, "Height");
        Highlight.IsHighlighted(box, "Width").ShouldBeTrue();
        Highlight.IsHighlighted(box, "Height").ShouldBeTrue();
    }

    [AvaloniaFact]
    public void ProjectReloaded_WhileRowsHoveredAndFocused_LeavesNoHighlight()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        HoverAndFocusWidthAndHeight(grid);

        grid.Project.SaveAndReload();
        grid.Settle();

        Highlight.HasHighlight.ShouldBeFalse();
        HoverAway(grid);
    }

    [AvaloniaFact]
    public void ProjectClosed_WhileRowsHoveredAndFocused_LeavesNoHighlight()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        HoverAndFocusWidthAndHeight(grid);
        bool answered = false;
        grid.Dialogs.AnswerNext<NewProjectDialogViewModel>(_ =>
        {
            answered = true;
            return false;
        });

        Task close = TestAppBuilder.Services.GetRequiredService<IFileCommands>().CloseProjectAsync();
        for (int i = 0; i < 3000 && !close.IsCompleted; i++)
        {
            Thread.Sleep(10);
            Dispatcher.UIThread.RunJobs();
        }
        close.GetAwaiter().GetResult();
        grid.Settle();

        answered.ShouldBeTrue();
        Highlight.HasHighlight.ShouldBeFalse();
        HoverAway(grid);
    }
}
