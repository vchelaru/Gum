using Avalonia.Input;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.Services.Dialogs;
using Gum.Managers;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// An arrow key still down or a mouse button still down when something else happens: the nudge or drag is first saved as
/// its own undo step, then the other action runs (#9613). Front sits at 100, 100 in Card, 80 by 40, and Back at 300, 100.
/// </summary>
[Trait("Category", "EndToEnd")]
public class InterruptedGestureScenarioTests
{
    [Fact]
    public void Nudge_Undo() => OnCard(world =>
    {
        world.HoldArrow();
        world.Canvas.Undo();

        world.ShouldHaveSteps(1);
        world.SavedX.ShouldBe(100f);
        world.Canvas.Tree.SnapshotFiles().ShouldMatch(world.Before, "the undo");
        world.ReleaseArrow();
        world.ShouldHaveSteps(1);
        world.SavedX.ShouldBe(100f);
        world.Canvas.Redo();
        world.SavedX.ShouldBe(101f);
    });

    [Fact]
    public void Nudge_Redo_HasNothingToRedo() => OnCard(world =>
    {
        world.Canvas.Press(Key.Down, PhysicalKey.ArrowDown);
        world.Canvas.Undo();
        world.HoldArrow();
        world.Canvas.Redo();

        world.ShouldHaveSteps(1);
        world.SavedX.ShouldBe(101f);
        world.Canvas.SavedValue(world.Card, "Front.Y").ShouldBe(100f);
    });

    [Fact]
    public void Nudge_SelectingAnotherInstance() => ShouldKeepTheNudge(world =>
        world.Canvas.Tree.SelectedState.SelectedInstance = world.Back);

    [Fact]
    public void Nudge_SelectingAnotherElement() => ShouldKeepTheNudge(world =>
        world.Canvas.Tree.SelectedState.SelectedElement = world.Other);

    [Fact]
    public void Nudge_SelectingABehavior() => ShouldKeepTheNudge(world =>
        world.Canvas.Tree.SelectedState.SelectedBehavior = world.Behavior);

    [Fact]
    public void Nudge_SelectingAState() => ShouldKeepTheNudge(world =>
        world.Canvas.Tree.SelectedState.SelectedStateSave = world.Card.Categories[0].States[0]);

    [Fact]
    public void Nudge_Copy() => ShouldKeepTheNudge(world =>
    {
        world.Canvas.HoldKey(Key.C, PhysicalKey.C, RawInputModifiers.Control);
        // Before any key is released, which would end the nudge by itself.
        world.ShouldHaveSteps(1);
        world.Canvas.ReleaseKey(Key.C, PhysicalKey.C);
    });

    [Fact]
    public void Nudge_Save() => ShouldKeepTheNudge(world =>
    {
        world.Canvas.HoldKey(Key.S, PhysicalKey.S, RawInputModifiers.Control);
        // Before any key is released, which would end the nudge by itself.
        world.ShouldHaveSteps(1);
        world.Canvas.ReleaseKey(Key.S, PhysicalKey.S);
    });

    [Fact]
    public void Nudge_Delete() => ShouldKeepTheNudge(world =>
    {
        world.Canvas.Tree.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(_ => true);
        world.Canvas.Press(Key.Delete, PhysicalKey.Delete);
        world.Card.GetInstance("Front").ShouldBeNull();
        world.ShouldHaveSteps(2);
        world.Canvas.Undo();
    }, stepsLeft: 2);

    [Fact]
    public void Nudge_LosingFocus() => ShouldKeepTheNudge(world => world.Canvas.SnapToGridCheckBox.Focus());

    [Fact]
    public void Nudge_MouseDrag() => ShouldKeepTheNudge(world =>
    {
        world.Canvas.PressButton(world.Canvas.WindowPointOf(140, 120));
        world.ShouldHaveSteps(1);
        world.Canvas.DragTo(world.Canvas.WindowPointOf(160, 120), steps: 5);
        world.Canvas.ReleaseButton();
        world.SavedX.ShouldBe(121f);
        world.ShouldHaveSteps(2);
        world.Canvas.Undo();
    }, stepsLeft: 2);

    [Fact]
    public void Nudge_ClosingTheProject() => OnCard(world =>
    {
        world.HoldArrow();
        ElementSave card = world.Card;
        TestAppBuilder.Services.GetRequiredService<IFileCommands>().ConfirmDiscardUnsavedChanges().ShouldBeTrue();
        world.Canvas.SavedValue(card, "Front.X").ShouldBe(101f);
        world.ReleaseArrow();
        world.ShouldHaveSteps(1);
    });

    [Fact]
    public void Drag_Undo() => OnCard(world =>
    {
        world.HoldDrag();
        world.Canvas.Undo();

        world.ShouldHaveSteps(1);
        world.Canvas.Tree.SnapshotFiles().ShouldMatch(world.Before, "the undo");
        world.FinishMouse();
        world.ShouldHaveSteps(1);
        world.Canvas.Tree.SnapshotFiles().ShouldMatch(world.Before, "the release");
        world.Canvas.Redo();
        world.SavedX.ShouldBe(120f);
    });

    [Fact]
    public void Drag_Delete() => OnCard(world =>
    {
        world.HoldDrag();
        world.Canvas.Tree.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(_ => true);
        world.Canvas.Press(Key.Delete, PhysicalKey.Delete);
        world.FinishMouse();

        world.Card.GetInstance("Front").ShouldBeNull();
        world.ShouldHaveSteps(2);
        world.Canvas.Undo();
        world.SavedX.ShouldBe(120f);
        world.Canvas.Undo();
        world.SavedX.ShouldBe(100f);
    });

    [Fact]
    public void Drag_ArrowKey() => OnCard(world =>
    {
        world.HoldDrag();
        world.Canvas.Press(Key.Right, PhysicalKey.ArrowRight);
        world.FinishMouse();

        world.SavedX.ShouldBe(121f);
        world.ShouldHaveSteps(2);
        world.Canvas.Undo();
        world.SavedX.ShouldBe(120f);
    });

    [Fact]
    public void Drag_ShiftKeepsItGoing() => OnCard(world =>
    {
        world.HoldDrag();
        world.Canvas.HoldKey(Key.LeftShift, PhysicalKey.ShiftLeft, RawInputModifiers.Shift);
        world.Canvas.ReleaseKey(Key.LeftShift, PhysicalKey.ShiftLeft);
        world.ShouldHaveSteps(0);
        world.FinishMouse();

        world.SavedX.ShouldBe(180f);
        world.ShouldHaveSteps(1);
    });

    // The nudge is a saved step before other's own; undoing it gives back the files from before it.
    private static void ShouldKeepTheNudge(Action<World> other, int stepsLeft = 1) => OnCard(world =>
    {
        world.HoldArrow();
        other(world);

        world.ShouldHaveSteps(stepsLeft);
        world.SavedX.ShouldBe(101f);
        world.ReleaseArrow();
        world.ShouldHaveSteps(stepsLeft);
        world.SavedX.ShouldBe(101f);
        world.Canvas.Undo();
        world.SavedX.ShouldBe(100f);
        world.Canvas.Redo();
        world.SavedX.ShouldBe(101f);
        world.Canvas.AssertOracles();
    });

    private static void OnCard(Action<World> test)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            test(new World(canvas));
        });
    }

    private sealed class World
    {
        private readonly int _stepsBefore;

        public World(CanvasHarness canvas)
        {
            Canvas = canvas;
            Card = canvas.Project.AddComponent("Card");
            Card.GetDefaultStateOrThrow().SetValue("Width", 500f, "float");
            canvas.Project.AddState(Card, canvas.Project.AddCategory(Card, "Mode"), "On");
            InstanceSave front = canvas.AddInstance(Card, "Front", "Container", x: 100, y: 100, width: 80, height: 40);
            Back = canvas.AddInstance(Card, "Back", "Container", x: 300, y: 100, width: 80, height: 40);
            Other = canvas.Project.AddComponent("Other");
            GumProjectSave project = ObjectFinder.Self.GumProjectSave!;
            project.Behaviors.Add(Behavior);
            project.BehaviorReferences.Add(new BehaviorReference { Name = Behavior.Name });
            canvas.Tree.SaveAll();
            canvas.Tree.TreeManager.RefreshUi();
            canvas.Tree.Click(canvas.Tree.NodeFor(front));
            canvas.Frame();
            Before = canvas.Tree.SnapshotFiles();
            _stepsBefore = canvas.Tree.UndoManager.History.Actions.Count;
        }

        public CanvasHarness Canvas { get; }
        public ComponentSave Card { get; }
        public InstanceSave Back { get; }
        public ComponentSave Other { get; }
        public BehaviorSave Behavior { get; } = new BehaviorSave { Name = "Pushable" };
        public ProjectFileSnapshot Before { get; }

        public object? SavedX => Canvas.SavedValue(Card, "Front.X");

        public void HoldArrow() => Canvas.HoldKey(Key.Right, PhysicalKey.ArrowRight, RawInputModifiers.None);

        public void ReleaseArrow() => Canvas.ReleaseKey(Key.Right, PhysicalKey.ArrowRight);

        public void HoldDrag()
        {
            Canvas.PressButton(Canvas.WindowPointOf(140, 120));
            Canvas.DragTo(Canvas.WindowPointOf(160, 120), steps: 5);
        }

        public void FinishMouse()
        {
            Canvas.DragTo(Canvas.WindowPointOf(220, 120), steps: 5);
            Canvas.ReleaseButton();
            Canvas.Frame();
        }

        public void ShouldHaveSteps(int count) =>
            (Canvas.Tree.UndoManager.History.Actions.Count - _stepsBefore).ShouldBe(count);
    }
}
