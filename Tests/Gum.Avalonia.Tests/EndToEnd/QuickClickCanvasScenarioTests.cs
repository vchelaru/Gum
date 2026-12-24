using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Avalonia.Tests.TextureCoordinates;
using Gum.Services.Dialogs;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Presses, releases and keys that all arrive before the canvas draws its next frame act as they do with a frame
/// after each (#9819). First and Second are 60 by 60 in Card, at 40, 40 and 200, 40; First is selected.
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class QuickClickCanvasScenarioTests
{
    // Two pixels are inside the distance a press may move before it drags.
    [Theory]
    [InlineData(2, 40f, 0)]
    [InlineData(30, 70f, 1)]
    public void PressMoveRelease_IsAClickOrADrag(double distance, float expectedX, int expectedSteps) => OnCard(world =>
    {
        Point from = world.Canvas.WindowPointOf(70, 70);
        Point to = from + new Vector(distance, 0);
        int steps = world.Steps;

        world.Window.MouseMove(from);
        world.Window.MouseDown(from, MouseButton.Left);
        world.Window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        world.Window.MouseUp(to, MouseButton.Left);
        world.Canvas.Frame();

        world.Canvas.SavedValue(world.Card, "First.X").ShouldBe(expectedX);
        world.Steps.ShouldBe(steps + expectedSteps);
        world.Canvas.Tree.SelectedState.SelectedInstances.ShouldBe(new[] { world.First });
        world.Canvas.AssertOracles();
    });

    [Fact]
    public void RightClick_SelectsBeforeItsMenuOpens() => OnCard(world =>
    {
        Point point = world.Canvas.WindowPointOf(230, 70);
        world.Window.MouseMove(point);
        world.Window.MouseDown(point, MouseButton.Right);
        world.Window.MouseUp(point, MouseButton.Right);
        world.Canvas.Frame();

        world.Canvas.Tree.SelectedState.SelectedInstances.ShouldBe(new[] { world.Second });
    });

    [Fact]
    public void SpaceClick_PansAndSelectsNothing() => OnCard(world =>
    {
        world.Canvas.HoldKey(Key.Space, PhysicalKey.Space, RawInputModifiers.None);
        world.QuickClick(230);
        world.Canvas.Frame();
        world.Canvas.ReleaseKey(Key.Space, PhysicalKey.Space);

        world.Canvas.Tree.SelectedState.SelectedInstances.ShouldBe(new[] { world.First });
    });

    [Fact]
    public void ClickThenMiddlePress_StillSelects() => OnCard(world =>
    {
        world.QuickClick(230);
        Point point = world.Canvas.WindowPointOf(230, 70);
        world.Window.MouseDown(point, MouseButton.Middle);
        world.Canvas.Frame();
        world.Window.MouseUp(point, MouseButton.Middle);
        world.Canvas.Frame();

        world.Canvas.Tree.SelectedState.SelectedInstances.ShouldBe(new[] { world.Second });
    });

    [Fact]
    public void ClickThenDelete_DeletesWhatWasClicked() => OnCard(world =>
    {
        world.Canvas.Tree.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(_ => true);

        world.QuickClick(230);
        world.Canvas.Press(Key.Delete, PhysicalKey.Delete);

        world.Card.Instances.ShouldBe(new[] { world.First });
    });

    /// <summary>
    /// Two slow clicks on an object over another one are no double-click, which would select the one below, even
    /// when what comes right after the second handles it before the next frame.
    /// </summary>
    [Theory]
    [InlineData("Delete")]
    [InlineData("middle press")]
    public void TwoSlowClicks_ThenAnotherInputBeforeTheFrame_KeepTheTopObject(string next) => OnCard(world =>
    {
        InstanceSave top = world.Canvas.AddInstance(world.Card, "Top", "Container", x: 210, y: 50, width: 40, height: 40);
        world.Canvas.Tree.Click(world.Canvas.Tree.NodeFor(world.First));
        world.Canvas.Frame();
        ManualTimeProvider clickClock = new ManualTimeProvider();
        world.Canvas.Canvas.InputClockOverride = clickClock;
        world.QuickClick(230);
        world.Canvas.Frame();
        clickClock.Advance(TimeSpan.FromMilliseconds(400));
        world.QuickClick(230);

        if (next == "Delete")
        {
            world.Canvas.Tree.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(_ => true);
            world.Canvas.Press(Key.Delete, PhysicalKey.Delete);
            world.Card.Instances.ShouldBe(new[] { world.First, world.Second });
        }
        else
        {
            Point point = world.Canvas.WindowPointOf(230, 70);
            world.Window.MouseDown(point, MouseButton.Middle);
            world.Window.MouseUp(point, MouseButton.Middle);
            world.Canvas.Frame();
            world.Canvas.Tree.SelectedState.SelectedInstances.ShouldBe(new[] { top });
        }
    });

    [Theory]
    [InlineData(RawInputModifiers.None)]
    [InlineData(RawInputModifiers.Control)]
    public void ClickThenWheel_SelectsWhatWasClicked(RawInputModifiers modifiers) => OnCard(world =>
    {
        world.QuickClick(205);
        // The harness's own wheel draws a frame first.
        world.Window.MouseWheel(world.Canvas.WindowPointOf(500, 300), new Vector(0, -8), modifiers);
        world.Canvas.Canvas.Core.FinishZoomAnimation();
        world.Canvas.Frame();

        world.Canvas.Tree.SelectedState.SelectedInstances.ShouldBe(new[] { world.Second });
    });

    [Fact]
    public void DragThenUndo_UndoesTheDrag() => OnCard(world =>
    {
        Point from = world.Canvas.WindowPointOf(70, 70);
        world.Window.MouseMove(from);
        world.Window.MouseDown(from, MouseButton.Left);
        world.Window.MouseMove(from + new Vector(30, 0), RawInputModifiers.LeftMouseButton);
        world.Window.MouseUp(from + new Vector(30, 0), MouseButton.Left);
        world.Canvas.Undo();

        world.Canvas.SavedValue(world.Card, "First.X").ShouldBe(40f);
        world.Canvas.Redo();
        world.Canvas.SavedValue(world.Card, "First.X").ShouldBe(70f);
    });

    [Fact]
    public void PressAndMoveThenEsc_CancelsTheDrag() => OnCard(world =>
    {
        Point from = world.Canvas.WindowPointOf(70, 70);
        int steps = world.Steps;
        world.Window.MouseMove(from);
        world.Window.MouseDown(from, MouseButton.Left);
        world.Window.MouseMove(from + new Vector(30, 0), RawInputModifiers.LeftMouseButton);
        world.Canvas.Press(Key.Escape, PhysicalKey.Escape);
        world.Window.MouseMove(from + new Vector(50, 0), RawInputModifiers.LeftMouseButton);
        world.Canvas.Frame();
        world.Window.MouseUp(from + new Vector(50, 0), MouseButton.Left);
        world.Canvas.Frame();

        world.First.ParentContainer.ShouldBe(world.Card);
        world.Card.GetDefaultStateOrThrow().GetValue("First.X").ShouldBe(40f);
        world.Steps.ShouldBe(steps);
    });

    [Fact]
    public void TextureTab_AClickAndADoubleClick()
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using TextureCoordinateTabHarness tab = new TextureCoordinateTabHarness();
            ComponentSave button = tab.Project.AddComponent("Button");
            string atlas = tab.AddTextureFile("Atlas.png");
            tab.Select(tab.AddSprite(button, "Icon", atlas, left: 32, top: 32, width: 64, height: 64));
            int clicks = 0;
            int doubleClicks = 0;
            tab.Canvas.Click += (_, _) => clicks++;
            tab.Canvas.DoubleClick += (_, _) => doubleClicks++;
            ManualTimeProvider clickClock = new ManualTimeProvider();
            tab.CanvasControl.InputClockOverride = clickClock;
            Point point = tab.WindowPointOf(64, 64);
            tab.MoveTo(point);

            for (int i = 0; i < 2; i++)
            {
                tab.Input.Window.MouseDown(point, MouseButton.Left);
                tab.Input.Window.MouseUp(point, MouseButton.Left);
                tab.Frame();
            }

            clicks.ShouldBe(2);
            doubleClicks.ShouldBe(1);

            // Two slow clicks, the second handled before its frame by the start of a pan.
            for (int i = 0; i < 2; i++)
            {
                clickClock.Advance(TimeSpan.FromMilliseconds(400));
                tab.Input.Window.MouseDown(point, MouseButton.Left);
                tab.Input.Window.MouseUp(point, MouseButton.Left);
                if (i == 0)
                {
                    tab.Frame();
                }
            }
            tab.Input.Window.MouseDown(point, MouseButton.Middle);
            tab.Input.Window.MouseUp(point, MouseButton.Middle);
            tab.Frame();
            clicks.ShouldBe(4);
            doubleClicks.ShouldBe(1);
        });
    }

    private sealed record World(CanvasHarness Canvas, ComponentSave Card, InstanceSave First, InstanceSave Second)
    {
        public global::Avalonia.Controls.Window Window => Canvas.Input.Window;

        public int Steps => Canvas.Tree.UndoManager.History.Actions.Count;

        /// <summary>A left click at world position (<paramref name="worldX"/>, 70) with no frame drawn.</summary>
        public void QuickClick(float worldX)
        {
            Point point = Canvas.WindowPointOf(worldX, 70);
            Window.MouseMove(point);
            Window.MouseDown(point, MouseButton.Left);
            Window.MouseUp(point, MouseButton.Left);
        }
    }

    private static void OnCard(Action<World> scenario)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ComponentSave card = canvas.Project.AddComponent("Card");
            card.GetDefaultStateOrThrow().SetValue("Width", 400f, "float");
            card.GetDefaultStateOrThrow().SetValue("Height", 300f, "float");
            InstanceSave first = canvas.AddInstance(card, "First", "Container", x: 40, y: 40, width: 60, height: 60);
            InstanceSave second = canvas.AddInstance(card, "Second", "Container", x: 200, y: 40, width: 60, height: 60);
            canvas.Tree.Click(canvas.Tree.NodeFor(first));
            canvas.Frame();
            // Only the frames a scenario asks for, not the canvas's own timer.
            float framesPerSecond = canvas.Canvas.DesiredFramesPerSecond;
            canvas.Canvas.DesiredFramesPerSecond = .01f;
            try
            {
                scenario(new World(canvas, card, first, second));
            }
            finally
            {
                canvas.Canvas.DesiredFramesPerSecond = framesPerSecond;
            }
        });
    }
}
