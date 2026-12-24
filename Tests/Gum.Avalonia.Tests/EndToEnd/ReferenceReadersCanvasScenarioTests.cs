using Avalonia;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Presentation.Tests;
using GumRuntime;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Canvas edits of Card's Front, whose values two other elements read (#9569): Reader names them
/// (<c>Width = Components/Card.Front.X</c>) and Hud reads them through its Card instance (<c>Height = @FrontX</c>).
/// Each edit writes every file once and is one undo step.
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class ReferenceReadersCanvasScenarioTests
{
    [Fact]
    public void Drag_SavesTheElementsThatReadThePosition()
    {
        OnCanvas("X", (canvas, readers) =>
            ShouldSaveReaders(canvas, readers, 60f, () => canvas.Drag(canvas.WindowPointOf(70, 60), canvas.WindowPointOf(90, 70), steps: 5)));
    }

    [Fact]
    public void ArrowKeys_SaveTheElementsThatReadThePosition()
    {
        OnCanvas("X", (canvas, readers) =>
            ShouldSaveReaders(canvas, readers, 41f, () => canvas.Press(Key.Right, PhysicalKey.ArrowRight)));
    }

    [Fact]
    public void Resize_SavesTheElementsThatReadTheSize()
    {
        OnCanvas("Width", (canvas, readers) =>
        {
            // The handle sits just outside the bottom right corner, at 100, 80.
            Point corner = canvas.WindowPointOf(103, 83);
            ShouldSaveReaders(canvas, readers, 80f, () => canvas.Drag(corner, canvas.WindowPointOf(123, 93), steps: 5));
        });
    }

    private static void ShouldSaveReaders(CanvasHarness canvas, (ComponentSave Reader, ComponentSave Hud) readers, float expected, Action edit)
    {
        ProjectFileSnapshot start = canvas.Tree.SnapshotFiles();
        int steps = canvas.Tree.UndoManager.History.Actions.Count;
        int output = canvas.Tree.OutputWritten.Length;

        edit();

        canvas.SavedValue(readers.Reader, "Width").ShouldBe(expected);
        canvas.SavedValue(readers.Hud, "C.Height").ShouldBe(expected);
        string written = canvas.Tree.OutputWritten.Substring(output);
        foreach (string name in new[] { "Card", "Reader", "Hud" })
        {
            written.Split('\n').Count(line => line.Contains("Saved " + name + " ")).ShouldBe(1, name);
        }
        canvas.Tree.UndoManager.History.Actions.Count.ShouldBe(steps + 1);
        ProjectFileSnapshot after = canvas.Tree.SnapshotFiles();
        canvas.Undo();
        canvas.Tree.SnapshotFiles().ShouldMatch(start, "undo restores every file");
        canvas.Redo();
        canvas.Tree.SnapshotFiles().ShouldMatch(after, "redo writes every file again");
        canvas.AssertOracles();
    }

    // Front's variable is exposed on Card as FrontValue.
    private static void OnCanvas(string variable, Action<CanvasHarness, (ComponentSave Reader, ComponentSave Hud)> scenario)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ComponentSave card = canvas.Project.AddComponent("Card");
            card.GetDefaultStateOrThrow().SetValue("Width", 400f, "float");
            InstanceSave front = canvas.AddInstance(card, "Front", "Container", x: 40, y: 40, width: 60, height: 40);
            card.GetDefaultStateOrThrow().GetVariableSave("Front." + variable)!.ExposedAsName = "FrontValue";
            ComponentSave reader = canvas.Project.AddComponent("Reader");
            AddLine(reader, "VariableReferences", "Width = Components/Card.Front." + variable);
            ComponentSave hud = canvas.Project.AddComponent("Hud");
            canvas.Project.AddInstance(hud, "C", "Card");
            AddLine(hud, "C.VariableReferences", "Height = @FrontValue");
            canvas.Tree.SaveAll();
            canvas.Tree.TreeManager.RefreshUi();
            canvas.Tree.Click(canvas.Tree.NodeFor(front));
            canvas.Frame();
            scenario(canvas, (reader, hud));
        });
    }

    private static void AddLine(ElementSave element, string listName, string line)
    {
        StateSave state = element.GetDefaultStateOrThrow();
        state.VariableLists.Add(new VariableListSave<string> { Name = listName, Type = "string", Value = new List<string> { line } });
        element.ApplyVariableReferences(state);
    }
}
