using System.ComponentModel;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Wireframe;
using Shouldly;
using WpfDataUi.DataTypes;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// A step of a canvas drag updates only the Variables rows whose variables it changed, whatever the number of selected
/// objects, and the rows show the right values during the drag, after it, and after Esc and undo (#9707).
/// </summary>
[Trait("Category", "EndToEnd")]
public class DragValueRefreshScenarioTests
{
    [AvaloniaTheory]
    [InlineData("move", new[] { "X", "Y" })]
    [InlineData("resize", new[] { "Height", "Width" })]
    [InlineData("rotate", new[] { "Rotation" })]
    public void DragStep_UpdatesOnlyTheChangedRows_ForOneAsForEight(string drag, string[] rows)
    {
        foreach (int instanceCount in new[] { 1, 3, 8 })
        {
            using ProjectTreeHarness tree = new ProjectTreeHarness();
            ComponentSave card = tree.Project.AddComponent("Card");
            InstanceSave[] boxes = Enumerable.Range(0, instanceCount).Select(i => AddBox(tree, card, "Box" + i, x: 10 * i)).ToArray();
            tree.SaveAll();
            tree.Grid.Select(boxes);
            tree.Grid.GridManager.RefreshVariablesDataGridValues();
            List<InstanceMember> members = tree.Grid.Grid.Categories.SelectMany(category => category.Members).ToList();
            List<string> updated = new List<string>();
            PropertyChangedEventHandler count = (sender, e) =>
            {
                if (e.PropertyName == nameof(InstanceMember.IsDefault))
                {
                    updated.Add(((InstanceMember)sender!).DisplayName);
                }
            };
            int gridChanges = 0;
            tree.Grid.Grid.Categories.CollectionChanged += (_, _) => gridChanges++;
            members.ForEach(member => member.PropertyChanged += count);
            List<string[]> perStep = new List<string[]>();
            int changesInSteps = 0;

            Drag(drag, () =>
            {
                perStep.Add(updated.Order().ToArray());
                updated.Clear();
                changesInSteps = gridChanges;
            }, (20, 10), (30, 25));

            members.ForEach(member => member.PropertyChanged -= count);
            perStep.Count.ShouldBe(2);
            perStep.ShouldAllBe(step => step.SequenceEqual(rows), $"{instanceCount} objects: {string.Join(" | ", perStep.Select(step => string.Join(",", step)))}");
            changesInSteps.ShouldBe(0, $"{instanceCount} objects");
        }
    }

    [AvaloniaFact]
    public void Move_OfSeveral_ShowsEqualAndMixedValuesAtEachStepAndAfterReleaseAndUndo()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        InstanceSave first = AddBox(tree, card, "First", x: 10);
        InstanceSave second = AddBox(tree, card, "Second", x: 20);
        tree.SaveAll();
        tree.Grid.Select(first, second);
        List<(string X, string Y)> shown = new List<(string X, string Y)>();

        Drag("move", () => shown.Add((Shown(tree, "X"), Shown(tree, "Y"))), (20, 5), (30, 15));

        shown.ShouldBe(new[] { ("mixed", "55"), ("mixed", "65") });
        (Shown(tree, "X"), Shown(tree, "Y")).ShouldBe(("mixed", "65"));
        tree.Grid.Undo();
        (Shown(tree, "X"), Shown(tree, "Y")).ShouldBe(("mixed", "50"));
    }

    /// <summary>The Width row follows X through a line, so it changes though the drag does not write it.</summary>
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Move_ShowsTheValueAReferenceSets(bool isMany)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        InstanceSave first = AddBox(tree, card, "First", x: 10);
        InstanceSave second = AddBox(tree, card, "Second", x: 10);
        foreach (string name in new[] { "First", "Second" })
        {
            card.DefaultState!.SetValue($"{name}.Width", 10f, "float");
            card.DefaultState.VariableLists.Add(new VariableListSave<string>
            {
                Name = $"{name}.VariableReferences",
                Type = "string",
                Value = new List<string> { $"Width = {name}.X" },
            });
        }
        tree.SaveAll();
        tree.Grid.Select(isMany ? new[] { first, second } : new[] { first });
        List<(string X, string Width)> shown = new List<(string X, string Width)>();

        Drag("move", () => shown.Add((Shown(tree, "X"), Shown(tree, "Width"))), (20, 0), (35, 0));

        shown.ShouldBe(new[] { ("30", "30"), ("45", "45") });
        (Shown(tree, "X"), Shown(tree, "Width")).ShouldBe(("45", "45"));
        tree.Grid.Undo();
        (Shown(tree, "X"), Shown(tree, "Width")).ShouldBe(("10", "10"));
    }

    [AvaloniaFact]
    public void Resize_OfOne_ShowsTheSizeAtEachStepAndAfterUndo()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        tree.Grid.Select(AddBox(tree, card, "Box", x: 10));
        List<string> shown = new List<string>();

        Drag("resize", () => shown.Add(Shown(tree, "Width")), (20, 0), (30, 0));

        shown.ShouldBe(new[] { "70", "80" });
        Shown(tree, "Width").ShouldBe("80");
        tree.Grid.Undo();
        Shown(tree, "Width").ShouldBe("50");
    }

    /// <summary>A variable the selected state does not store yet gets its set-value marker on the first step.</summary>
    [AvaloniaFact]
    public void Rotate_MarksTheRowAsSetOnTheFirstStep()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        tree.Grid.Select(AddBox(tree, card, "Box", x: 10));
        tree.Grid.Member("Rotation").IsDefault.ShouldBeTrue();
        List<bool> isDefault = new List<bool>();
        int notified = 0;
        tree.Grid.Member("Rotation").PropertyChanged += (_, e) => notified += e.PropertyName == nameof(InstanceMember.IsDefault) ? 1 : 0;

        Drag("rotate", () => isDefault.Add(notified > 0 && tree.Grid.Member("Rotation").IsDefault), (0, 40));

        isDefault.ShouldBe(new[] { false });
        notified.ShouldBeGreaterThan(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Esc_PutsTheShownValuesBack(bool isMany)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ComponentSave card = canvas.Project.AddComponent("Card");
            InstanceSave first = canvas.AddInstance(card, "First", "Rectangle", x: 100, y: 100, width: 40, height: 40);
            InstanceSave second = canvas.AddInstance(card, "Second", "Rectangle", x: 200, y: 100, width: 40, height: 40);
            canvas.Tree.SaveAll();
            canvas.Wireframe.RefreshAll(forceLayout: true);
            canvas.Tree.Grid.Select(isMany ? new[] { first, second } : new[] { first });
            canvas.Frame();
            Point from = canvas.WindowPointOf(120, 120);

            canvas.PressButton(from);
            canvas.DragTo(from + new Vector(30, 20));
            string during = canvas.Tree.Grid.FieldText("Y");
            float stored = (float)card.DefaultState!.GetValue("First.Y")!;
            canvas.Press(Key.Escape, PhysicalKey.Escape);

            stored.ShouldBeGreaterThan(100);
            during.ShouldBe(stored.ToString(System.Globalization.CultureInfo.CurrentCulture));
            canvas.Tree.Grid.FieldText("Y").ShouldBe("100");
            Shown(canvas.Tree, "X").ShouldBe(isMany ? "mixed" : "100");
            canvas.ReleaseButton();
            canvas.Tree.Grid.FieldText("Y").ShouldBe("100");
        });
    }

    /// <summary>What the row's field shows, or "mixed" for an empty one because the objects differ.</summary>
    private static string Shown(ProjectTreeHarness tree, string row)
    {
        tree.Grid.Settle();
        string text = tree.Grid.FieldText(row);
        return text == "" && tree.Grid.Member(row).IsIndeterminate ? "mixed" : text;
    }

    private static void Drag(string kind, Action afterStep, params (float X, float Y)[] offsets)
    {
        using HandlerDrag drag = new HandlerDrag { AfterStep = afterStep };
        switch (kind)
        {
            case "move":
                drag.Move(offsets);
                break;
            case "resize":
                drag.Resize(ResizeSide.BottomRight, offsets);
                break;
            case "rotate":
                drag.Rotate(offsets);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "No such drag.");
        }
    }

    private static InstanceSave AddBox(ProjectTreeHarness tree, ComponentSave component, string name, float x)
    {
        InstanceSave box = tree.Project.AddInstance(component, name, "Rectangle");
        component.DefaultState!.SetValue($"{name}.X", x, "float");
        component.DefaultState.SetValue($"{name}.Y", 50f, "float");
        component.DefaultState.SetValue($"{name}.Width", 50f, "float");
        component.DefaultState.SetValue($"{name}.Height", 50f, "float");
        return box;
    }
}
