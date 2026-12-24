using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Diagnostics;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.Input;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.AlignmentButtons.ViewModels;
using Gum.Wireframe;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// An edit of many selected instances that have variable references refreshes the Variables tab, the errors and the
/// generated code once, whatever the number of values it changes (#9630), and leaves the same files and undo step as an
/// edit of each one.
/// </summary>
[Trait("Category", "EndToEnd")]
public class ManySelectedEditScenarioTests
{
    private static IHotkeyManager Keys => TestAppBuilder.Services.GetRequiredService<IHotkeyManager>();

    private static void Press(GumKey key) => Keys.ProcessCmdKeyWireframe(key, false, false, false).ShouldBeTrue();

    [AvaloniaTheory]
    [InlineData("nudge press")]
    [InlineData("nudge release")]
    [InlineData("move")]
    [InlineData("resize")]
    [InlineData("align")]
    public void EditingInstancesWithReferences_RefreshesAsOftenForEightAsForThree(string edit)
    {
        (int gridChanges, int errorChecks, int codeRefreshes) forThree = CountRefreshes(edit, instanceCount: 3);
        (int gridChanges, int errorChecks, int codeRefreshes) forEight = CountRefreshes(edit, instanceCount: 8);

        forThree.gridChanges.ShouldBeGreaterThan(0);
        forThree.errorChecks.ShouldBeGreaterThan(0);
        forThree.codeRefreshes.ShouldBeGreaterThan(0);
        forEight.ShouldBe(forThree);
    }

    private static (int GridChanges, int ErrorChecks, int CodeRefreshes) CountRefreshes(string edit, int instanceCount)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        List<InstanceSave> boxes = new List<InstanceSave>();
        for (int i = 0; i < instanceCount; i++)
        {
            string name = "Box" + i;
            boxes.Add(tree.Project.AddInstance(card, name, "Rectangle"));
            card.DefaultState!.SetValue($"{name}.X", 10f * i, "float");
            card.DefaultState.SetValue($"{name}.Width", 50f, "float");
            card.DefaultState.SetValue($"{name}.Height", 10f * i, "float");
            card.DefaultState.SetValue($"{name}.Y", 50f, "float");
            // Both follow a value the edits change.
            AddReferences(card, name, $"Height = {name}.X", $"Y = {name}.Width");
        }
        tree.SaveAll();
        tree.Grid.Select(boxes.ToArray());

        int refreshesBefore = 0;
        List<string> log = new List<string>();
        using GridRefreshCounter grid = tree.Grid.CountRefreshes();
        try
        {
            Edit(edit, () =>
            {
                refreshesBefore = grid.Count;
                ToolLog.Capture(log.Add);
            });
            return (grid.Count - refreshesBefore, log.Count(line => line.StartsWith("UpdateErrorsForElement")),
                log.Count(line => line.StartsWith("CodeOutput HandleRefreshAndExport")));
        }
        finally
        {
            ToolLog.Capture(null);
            Keys.HandleKeyUpWireframe();
        }
    }

    // beforeLastStep runs before the edit, or before the key goes up for "nudge release".
    private static void Edit(string edit, Action beforeLastStep)
    {
        if (edit == "nudge release")
        {
            Press(GumKey.Right);
        }
        beforeLastStep();
        switch (edit)
        {
            case "nudge press":
                Press(GumKey.Right);
                break;
            case "nudge release":
                Keys.HandleKeyUpWireframe();
                break;
            case "align":
                TestAppBuilder.Services.GetRequiredService<AlignmentViewModel>().TopLeftButton_Click();
                break;
            case "move":
                using (HandlerDrag drag = new HandlerDrag())
                {
                    drag.Move((20, 0));
                }
                break;
            case "resize":
                using (HandlerDrag drag = new HandlerDrag())
                {
                    drag.Resize(ResizeSide.Right, (20, 0));
                }
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(edit), edit, null);
        }
    }

    public static TheoryData<string, string> EditsAndValues()
    {
        TheoryData<string, string> data = new TheoryData<string, string>();
        foreach (string edit in new[] { "nudge press", "nudge release", "move", "resize", "align" })
        {
            foreach (string values in new[] { "shared", "mixed", "only the first has references" })
            {
                data.Add(edit, values);
            }
        }
        return data;
    }

    /// <summary>The rows stay in place through the edit, so what they show is compared with rows built from nothing.</summary>
    [AvaloniaTheory]
    [MemberData(nameof(EditsAndValues))]
    public void EditingInstancesWithReferences_ShowsWhatANewlySelectedGridShows(string edit, string values)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        List<InstanceSave> boxes = new List<InstanceSave>();
        for (int i = 0; i < 3; i++)
        {
            string name = "Box" + i;
            float x = values == "mixed" ? 10f + 10f * i : 10f;
            boxes.Add(AddBox(tree, card, name, x));
            card.DefaultState!.SetValue($"{name}.Width", 50f, "float");
            card.DefaultState.SetValue($"{name}.Height", x, "float");
            card.DefaultState.SetValue($"{name}.Y", 50f, "float");
            if (i == 0 || values != "only the first has references")
            {
                AddReferences(card, name, $"Height = {name}.X", $"Y = {name}.Width");
            }
        }
        tree.SaveAll();
        tree.Grid.Select(boxes.ToArray());
        List<string> before = tree.Grid.ShownRows();

        try
        {
            Edit(edit, () => { });
            tree.Grid.Settle();
            List<string> after = tree.Grid.ShownRows();

            tree.Grid.Select(card);
            tree.Grid.Select(boxes.ToArray());
            after.ShouldBe(tree.Grid.ShownRows());
            if (values != "mixed")
            {
                after.ShouldNotBe(before);
            }
        }
        finally
        {
            Keys.HandleKeyUpWireframe();
        }
    }

    /// <summary>The reference lines write values the rows show, whichever instance has the lines.</summary>
    [AvaloniaFact]
    public void Nudge_RefreshesTheGrid_WhenOnlyTheFirstInstanceHasReferences()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        InstanceSave first = AddBox(tree, card, "First", x: 10);
        InstanceSave last = AddBox(tree, card, "Last", x: 20);
        AddReferences(card, "First", "Width = 100");
        card.DefaultState!.SetValue("First.Width", 100f, "float");
        tree.SaveAll();
        tree.Grid.Select(first, last);
        using GridRefreshCounter grid = tree.Grid.CountRefreshes();

        Press(GumKey.Right);

        int refreshes = grid.Count;
        Keys.HandleKeyUpWireframe();
        refreshes.ShouldBeGreaterThan(0);
    }

    [AvaloniaFact]
    public void Nudge_WritesEveryFollower_AndUndoAndRedoRestoreTheFiles()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        InstanceSave first = AddBox(tree, card, "First", x: 10);
        InstanceSave second = AddBox(tree, card, "Second", x: 20);
        AddBox(tree, card, "Follower", x: 20);
        AddReferences(card, "First", "Width = First.X");
        card.DefaultState!.SetValue("First.Width", 10f, "float");
        AddReferences(card, "Follower", "X = Second.X");
        // Two levels of derived components, the last reading what it inherits, and a component reading by name.
        ComponentSave derived = tree.Project.AddComponent("Derived");
        derived.BaseType = "Card";
        InheritInstances(card, derived);
        ComponentSave twiceDerived = tree.Project.AddComponent("TwiceDerived");
        twiceDerived.BaseType = "Derived";
        InheritInstances(card, twiceDerived);
        AddReferences(twiceDerived, null, "Width = First.X");
        twiceDerived.DefaultState!.SetValue("Width", 10f, "float");
        ComponentSave reader = tree.Project.AddComponent("Reader");
        AddReferences(reader, null, "Width = Components/Card.Second.X");
        reader.DefaultState!.SetValue("Width", 20f, "float");
        tree.SaveAll();
        tree.Grid.Select(first, second);
        tree.UndoManager.RecordState();
        ProjectFileSnapshot before = tree.SnapshotFiles();
        int stepsBefore = tree.UndoManager.History.Actions.Count;

        Press(GumKey.Right);
        Press(GumKey.Right);
        Keys.HandleKeyUpWireframe();

        card.DefaultState.GetValue("First.X").ShouldBe(12f);
        card.DefaultState.GetValue("First.Width").ShouldBe(12f);
        card.DefaultState.GetValue("Second.X").ShouldBe(22f);
        card.DefaultState.GetValue("Follower.X").ShouldBe(22f);
        twiceDerived.DefaultState.GetValue("Width").ShouldBe(12f);
        reader.DefaultState.GetValue("Width").ShouldBe(22f);
        (tree.UndoManager.History.Actions.Count - stepsBefore).ShouldBe(1);
        ProjectFileSnapshot after = tree.SnapshotFiles();

        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(before, "undo restores every file the nudge wrote");
        tree.Redo();
        tree.SnapshotFiles().ShouldMatch(after, "redo writes the same files again");
        tree.AssertOracles();
    }

    [AvaloniaTheory]
    [InlineData("stored")]
    [InlineData("inherited")]
    [InlineData("exposed")]
    [InlineData("state")]
    [InlineData("unsorted")]
    public void NudgeOutAndBack_AddsNoVariableAndNoUndoStep(string kind) => ShouldChangeNothing(kind, "Rectangle", _ =>
    {
        Press(GumKey.Right);
        Press(GumKey.Left);
        Keys.HandleKeyUpWireframe();
    });

    [AvaloniaTheory]
    [InlineData("stored")]
    [InlineData("inherited")]
    [InlineData("exposed")]
    [InlineData("state")]
    [InlineData("unsorted")]
    public void HandleDraggedOutAndBack_AddsNoVariableAndNoUndoStep(string kind)
    {
        (float, float)[] outAndBack = { (7, 5), (20, 13), (9, 4), (0, 0) };
        ShouldChangeNothing(kind, "Rectangle", drag => drag.Move(outAndBack));
        ShouldChangeNothing(kind, "Rectangle", drag => drag.Resize(ResizeSide.TopLeft, outAndBack));
        ShouldChangeNothing(kind, "Rectangle", drag => drag.Resize(ResizeSide.BottomRight, outAndBack));
        ShouldChangeNothing(kind, "Rectangle", drag => drag.Rotate(outAndBack));
        ShouldChangeNothing(kind, "Polygon", drag => drag.ScalePolygon(ResizeSide.TopLeft, outAndBack));
        ShouldChangeNothing(kind, "Polygon", drag => drag.ScalePolygon(ResizeSide.Right, outAndBack));
    }

    /// <summary>The left handle has to move X, which the component's own line locks, so the drag writes nothing.</summary>
    [AvaloniaFact]
    public void PolygonHandleThatALockedPositionStops_AddsNoUndoStep() =>
        ShouldChangeNothing("unsorted", "Shape", drag => drag.ScalePolygon(ResizeSide.Left, (7, 0), (20, 0)));

    private static void ShouldChangeNothing(string kind, string type, Action<HandlerDrag> gesture)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        if (type == "Shape")
        {
            ComponentSave shape = tree.Project.AddComponent("Shape");
            shape.BaseType = "Polygon";
            AddReferences(shape, null, "X = Y");
        }
        InstanceSave box = tree.Project.AddInstance(card, "Box", type);
        StateSave state = card.DefaultState!;
        if (kind != "inherited")
        {
            state.SetValue("Box.X", 10f, "float");
            state.SetValue("Box.Y", 10f, "float");
        }
        if (kind == "exposed")
        {
            state.Variables.RemoveAll(variable => variable.Name == "Box.X");
            state.Variables.Add(new VariableSave { Name = "Box.X", Type = "float", ExposedAsName = "BoxX", SetsValue = false });
        }
        if (kind == "state")
        {
            StateSaveCategory category = tree.Project.AddCategory(card, "Mode");
            state = tree.Project.AddState(card, category, "On");
            tree.Project.AddState(card, category, "Off");
        }
        tree.SaveAll();
        if (kind == "unsorted")
        {
            // As in a file saved by an older Gum, or edited by hand. The save at the end of a gesture sorts it.
            state.Variables.Reverse();
        }
        tree.Grid.Select(box);
        tree.SelectedState.SelectedStateSave = state;
        tree.Grid.Select(box);
        tree.SelectedState.SelectedStateSave.ShouldBe(state);
        tree.UndoManager.RecordState();
        int stepsBefore = tree.UndoManager.History.Actions.Count;
        ProjectFileSnapshot before = tree.SnapshotFiles();

        using (HandlerDrag drag = new HandlerDrag())
        {
            gesture(drag);
        }

        tree.UndoManager.History.Actions.Skip(stepsBefore).Select(step => step.Description).ShouldBeEmpty();
        tree.SnapshotFiles().ShouldMatch(before, "nothing changed");
        tree.AssertOracles();
    }

    private static void InheritInstances(ComponentSave from, ComponentSave to) => to.Instances.AddRange(from.Instances.Select(
        instance => new InstanceSave { Name = instance.Name, BaseType = instance.BaseType, DefinedByBase = true, ParentContainer = to }));

    private static InstanceSave AddBox(ProjectTreeHarness tree, ComponentSave component, string name, float x)
    {
        InstanceSave box = tree.Project.AddInstance(component, name, "Rectangle");
        component.DefaultState!.SetValue($"{name}.X", x, "float");
        return box;
    }

    private static void AddReferences(ComponentSave component, string? instanceName, params string[] lines) =>
        component.DefaultState!.VariableLists.Add(new VariableListSave<string>
        {
            Name = instanceName == null ? "VariableReferences" : $"{instanceName}.VariableReferences",
            Type = "string",
            Value = lines.ToList()
        });
}
