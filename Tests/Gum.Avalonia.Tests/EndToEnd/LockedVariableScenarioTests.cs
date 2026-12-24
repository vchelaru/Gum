using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// A variable that is read-only in the Variables tab stays the same through the keyboard, the canvas, the Alignment
/// tab and a file drop, while the other selected objects and axes still change (#9534).
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class LockedVariableScenarioTests
{
    [Fact]
    public void ArrowKeys_LeaveALockedAxis_AndMoveTheOtherAxis()
    {
        OnCanvas((canvas, card, front, _) =>
        {
            SetLines(TypeOf(front), null, "X = Y");
            Select(canvas, front);
            int steps = Steps(canvas);

            canvas.Press(Key.Right, PhysicalKey.ArrowRight);
            ShouldBeAt(canvas, card, "Front", 40, 40);
            Steps(canvas).ShouldBe(steps);

            canvas.Press(Key.Down, PhysicalKey.ArrowDown);
            ShouldBeAt(canvas, card, "Front", 40, 41);
            Steps(canvas).ShouldBe(steps + 1);
        });
    }

    [Fact]
    public void ArrowKeys_MoveOnlyTheUnlockedInstances()
    {
        OnCanvas((canvas, card, front, back) =>
        {
            SetLines(TypeOf(front), null, "X = Y");
            Select(canvas, front, back);

            canvas.Press(Key.Right, PhysicalKey.ArrowRight);

            ShouldBeAt(canvas, card, "Front", 40, 40);
            ShouldBeAt(canvas, card, "Back", 201, 40);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DraggingSeveral_MovesOnlyWhatIsUnlocked_WhicheverIsSelectedFirst(bool isLockedFirst)
    {
        OnCanvas((canvas, card, front, back) =>
        {
            SetLines(TypeOf(front), null, "X = Y");
            Select(canvas, isLockedFirst ? new[] { front, back } : new[] { back, front });

            canvas.Drag(canvas.WindowPointOf(230, 60), canvas.WindowPointOf(250, 70), steps: 5);

            ShouldBeAt(canvas, card, "Front", 40, 50);
            ShouldBeAt(canvas, card, "Back", 220, 50);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ResizingSeveral_ResizesOnlyWhatIsUnlocked_WhicheverIsSelectedFirst(bool isLockedFirst)
    {
        OnCanvas((canvas, card, front, back) =>
        {
            SetLines(TypeOf(front), null, "Width = Height");
            Select(canvas, isLockedFirst ? new[] { front, back } : new[] { back, front });

            // The bottom-right handle sits just outside the corner of what is selected, (260, 80).
            canvas.Drag(canvas.WindowPointOf(266, 86), canvas.WindowPointOf(286, 96), steps: 5);

            canvas.SavedValue(card, "Front.Width").ShouldBe(60f, canvas.Describe());
            ((float)canvas.SavedValue(card, "Back.Width")!).ShouldBeGreaterThan(60f, canvas.Describe());
        });
    }

    // Front is (40, 40) to (100, 80). Its handles are 12 across, and its rotation handle is 24 right of it.
    [Theory]
    [InlineData("Height = Width", 70, 34, RawInputModifiers.None)]
    [InlineData("Height = Width", 34, 34, RawInputModifiers.None)]
    [InlineData("Width = Height", 106, 60, RawInputModifiers.None)]
    [InlineData("Rotation = X", 124, 40, RawInputModifiers.None)]
    [InlineData("Height = Width", 70, 34, RawInputModifiers.Shift)]
    [InlineData("Width = Height", 106, 60, RawInputModifiers.Shift)]
    [InlineData("Rotation = X", 124, 40, RawInputModifiers.Shift)]
    public void DraggingALockedHandle_DoesNothing_AndKeepsTheSelection(string line, float x, float y, RawInputModifiers modifiers)
    {
        OnCanvas((canvas, card, front, _) =>
        {
            SetLines(TypeOf(front), null, line);
            Select(canvas, front);
            ProjectFileSnapshot start = canvas.Tree.SnapshotFiles();
            int steps = Steps(canvas);

            canvas.Drag(canvas.WindowPointOf(x, y), canvas.WindowPointOf(x - 60, y + 12), modifiers, steps: 5);

            canvas.Tree.SelectedState.SelectedInstance.ShouldBe(front, canvas.Describe());
            canvas.Tree.SnapshotFiles().ShouldMatch(start, "the handle is locked");
            Steps(canvas).ShouldBe(steps);
        });
    }

    [Fact]
    public void Dragging_LeavesAnAxisItsComponentLocks_WhenTheInstanceHasLinesOfItsOwn()
    {
        OnCanvas((canvas, card, front, _) =>
        {
            SetLines(TypeOf(front), null, "X = Y");
            SetLines(card.GetDefaultStateOrThrow(), "Front", "Rotation = Source.Rotation");
            Select(canvas, front);

            canvas.Drag(canvas.WindowPointOf(70, 60), canvas.WindowPointOf(90, 70), steps: 5);

            ShouldBeAt(canvas, card, "Front", 40, 50);
        });
    }

    [Fact]
    public void AnAlignmentButton_LeavesALockedAxis_AndAlignsTheOthers()
    {
        OnCanvas((canvas, card, front, back) =>
        {
            SetLines(card.GetDefaultStateOrThrow(), "Front", "X = Source.X", "Width = Source.Width");
            Select(canvas, front, back);
            AvaloniaTabManager tabs = (AvaloniaTabManager)TestAppBuilder.Services.GetRequiredService<ITabManager>();
            using HeadlessWindowDriver alignment = new HeadlessWindowDriver(
                (Control)tabs.AllTabs.Single(tab => tab.Title == "Alignment").Content, 500, 700, framesFolderName: "GumAlignment");

            alignment.Click(alignment.Window.GetVisualDescendants().OfType<Button>().Single(button => ToolTip.GetTip(button) as string == "Fill"));

            StateSave state = card.GetDefaultStateOrThrow();
            state.GetValue("Front.X").ShouldBe(40f);
            state.GetValue("Front.Width").ShouldBe(60f);
            state.Variables.ShouldNotContain(variable => variable.Name == "Front.XUnits" || variable.Name == "Front.WidthUnits");
            state.GetValue("Front.HeightUnits").ShouldBe(DimensionUnitType.RelativeToParent);
            state.GetValue("Back.X").ShouldBe(0f);
            state.GetValue("Back.WidthUnits").ShouldBe(DimensionUnitType.RelativeToParent);
        });
    }

    [Fact]
    public void ChangingUnits_LeavesALockedValue()
    {
        OnCanvas((canvas, card, front, _) =>
        {
            canvas.Project.Project.ConvertVariablesOnUnitTypeChange = true;
            SetLines(TypeOf(front), null, "Width = Height");
            Select(canvas, front);

            canvas.Tree.Grid.PressToggle("WidthUnits", DimensionUnitType.PercentageOfParent);

            card.GetDefaultStateOrThrow().GetValue("Front.WidthUnits").ShouldBe(DimensionUnitType.PercentageOfParent);
            card.GetDefaultStateOrThrow().GetValue("Front.Width").ShouldBe(60f);
        });
    }

    // Dropping on a sprite whose SourceFile is free asks whether to set it. On a locked one it adds a sprite instead.
    [Fact]
    public void AnImageDroppedOnASprite_LeavesALockedSourceFile()
    {
        OnCanvas((canvas, card, _, _) =>
        {
            string folder = Path.GetDirectoryName(canvas.Project.Project.FullFileName)!;
            string image = Path.Combine(folder, "New.png");
            File.WriteAllBytes(image, Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg=="));
            canvas.AddInstance(card, "Model", "Sprite", x: 300, y: 200, width: 20, height: 20);
            InstanceSave icon = canvas.AddInstance(card, "Icon", "Sprite", x: 40, y: 200, width: 60, height: 40);
            StateSave state = card.GetDefaultStateOrThrow();
            state.SetValue("Model.SourceFile", "Old.png", "string");
            state.SetValue("Icon.SourceFile", "Old.png", "string");
            SetLines(state, "Icon", "SourceFile = Model.SourceFile");
            Select(canvas, icon);
            int instances = card.Instances.Count;

            canvas.DropOnCanvas(canvas.WindowPointOf(70, 220), DragDropScenarioTests.FileDrop(image));

            state.GetValue("Icon.SourceFile").ShouldBe("Old.png");
            card.Instances.Count.ShouldBe(instances + 1);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DraggingSeveral_WithOneInstanceLocked_MovesTheOthers_WhicheverIsSelectedFirst(bool isLockedFirst)
    {
        OnCanvas((canvas, card, front, back) =>
        {
            front.Locked = true;
            Select(canvas, isLockedFirst ? new[] { front, back } : new[] { back, front });

            canvas.Drag(canvas.WindowPointOf(230, 60), canvas.WindowPointOf(250, 70), steps: 5);

            ShouldBeAt(canvas, card, "Front", 40, 40);
            ShouldBeAt(canvas, card, "Back", 220, 50);
        });
    }

    [Fact]
    public void ResizingSeveral_WithTheFirstInstanceLocked_ResizesTheOthers()
    {
        OnCanvas((canvas, card, front, back) =>
        {
            front.Locked = true;
            Select(canvas, front, back);

            canvas.Drag(canvas.WindowPointOf(266, 86), canvas.WindowPointOf(286, 96), steps: 5);

            canvas.SavedValue(card, "Front.Width").ShouldBe(60f, canvas.Describe());
            ((float)canvas.SavedValue(card, "Back.Width")!).ShouldBeGreaterThan(60f, canvas.Describe());
        });
    }

    [Fact]
    public void UndoAndRedo_OfADragThatALockPartlyStopped_RestoreTheFiles()
    {
        OnCanvas((canvas, card, front, back) =>
        {
            SetLines(TypeOf(front), null, "X = Y");
            SetLines(card.GetDefaultStateOrThrow(), "Front", "Rotation = Source.Rotation");
            Select(canvas, front, back);
            ProjectFileSnapshot start = canvas.Tree.SnapshotFiles();
            int steps = Steps(canvas);

            canvas.Drag(canvas.WindowPointOf(230, 60), canvas.WindowPointOf(250, 70), steps: 5);

            ShouldBeAt(canvas, card, "Front", 40, 50);
            Steps(canvas).ShouldBe(steps + 1);
            ProjectFileSnapshot after = canvas.Tree.SnapshotFiles();
            canvas.Undo();
            canvas.Tree.SnapshotFiles().ShouldMatch(start, "undo");
            canvas.Redo();
            canvas.Tree.SnapshotFiles().ShouldMatch(after, "redo");
        });
    }

    [Fact]
    public void ALock_StillHoldsAfterTheProjectIsReloaded()
    {
        OnCanvas((canvas, _, front, _) =>
        {
            SetLines(TypeOf(front), null, "X = Y");
            canvas.Tree.SaveAll();
            canvas.Project.SaveAndReload();
            ComponentSave card = canvas.Project.Project.Components.Single(item => item.Name == "Card");
            Select(canvas, card.GetInstance("Front")!);

            canvas.Press(Key.Right, PhysicalKey.ArrowRight);
            canvas.Press(Key.Down, PhysicalKey.ArrowDown);

            ShouldBeAt(canvas, card, "Front", 40, 41);
        });
    }

    // The square polygon is 32 wide, its box (100, 100) to (132, 132). Its left handle moves X, its right one doesn't.
    [Fact]
    public void ScalingAPolygon_LeavesAnAxisThatWouldMoveALockedX()
    {
        OnCanvas((canvas, card, _, _) =>
        {
            ComponentSave shapeType = canvas.Project.AddComponent("Shape", "Polygon");
            SetLines(shapeType.GetDefaultStateOrThrow(), null, "X = Y");
            InstanceSave shape = canvas.AddInstance(card, "Star", "Shape", x: 100, y: 100);
            Select(canvas, shape);

            canvas.Drag(canvas.WindowPointOf(90, 116), canvas.WindowPointOf(74, 116));

            ShouldBeAt(canvas, card, "Star", 100, 100);
            card.GetDefaultStateOrThrow().GetVariableListSave("Star.Points").ShouldBeNull();

            canvas.Drag(canvas.WindowPointOf(142, 116), canvas.WindowPointOf(174, 116));

            ShouldBeAt(canvas, card, "Star", 100, 100);
            card.GetDefaultStateOrThrow().GetVariableListSave("Star.Points").ShouldNotBeNull(canvas.Describe());
        });
    }

    private static int Steps(CanvasHarness canvas) => canvas.Tree.UndoManager.History.Actions.Count;

    private static void ShouldBeAt(CanvasHarness canvas, ElementSave element, string name, float x, float y)
    {
        canvas.SavedValue(element, name + ".X").ShouldBe(x, name + ".X " + canvas.Describe());
        canvas.SavedValue(element, name + ".Y").ShouldBe(y, name + ".Y " + canvas.Describe());
    }

    private static void SetLines(StateSave state, string? instanceName, params string[] lines) =>
        state.VariableLists.Add(new VariableListSave<string>
        {
            Name = instanceName == null ? "VariableReferences" : instanceName + ".VariableReferences",
            Type = "string",
            Value = lines.ToList()
        });

    private static void Select(CanvasHarness canvas, params InstanceSave[] instances)
    {
        canvas.Tree.SaveAll();
        canvas.Tree.Click(canvas.Tree.NodeFor(instances[0]));
        foreach (InstanceSave instance in instances.Skip(1))
        {
            canvas.Tree.Click(canvas.Tree.NodeFor(instance), RawInputModifiers.Control);
        }
        canvas.Frame();
    }

    // A line here locks the instance and is not applied again after an edit, so a changed value would stay changed.
    private static StateSave TypeOf(InstanceSave instance) => ObjectFinder.Self.GetElementSave(instance)!.GetDefaultStateOrThrow();

    // Front, an Icon, at (40, 40) and Back at (200, 40), both 60x40. Source, out of the way, holds what Front's lines read.
    private static void OnCanvas(Action<CanvasHarness, ComponentSave, InstanceSave, InstanceSave> scenario)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ComponentSave card = canvas.Project.AddComponent("Card");
            card.GetDefaultStateOrThrow().SetValue("Width", 400f, "float");
            card.GetDefaultStateOrThrow().SetValue("Height", 300f, "float");
            canvas.Project.AddComponent("Icon");
            canvas.AddInstance(card, "Source", "Container", x: 40, y: 140, width: 60, height: 40);
            InstanceSave front = canvas.AddInstance(card, "Front", "Icon", x: 40, y: 40, width: 60, height: 40);
            InstanceSave back = canvas.AddInstance(card, "Back", "Container", x: 200, y: 40, width: 60, height: 40);
            scenario(canvas, card, front, back);
            canvas.AssertOracles();
        });
    }
}
