using Gum.Automation;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Input;
using Gum.GueDeriving;
using Gum.Wireframe;
using Shouldly;
using Xunit;
using GumKeys = Gum.Forms.Input.Keys;

namespace MonoGameGum.Tests.Automation;

/// <summary>
/// Each <see cref="GumDriver"/> capability against real Forms controls, driven through the scripted
/// cursor and keyboard only.
/// </summary>
public class GumDriverTests : BaseTestClass
{
    private readonly ICursor? _originalCursor = FormsUtilities.Cursor;
    private readonly IInputReceiverKeyboard? _originalKeyboard = FormsUtilities.Keyboard;
    private readonly GumDriver _driver;

    public GumDriverTests()
    {
        _driver = GumDriver.ForGumService(Gum.GumService.Default);
        _driver.Install();
    }

    public override void Dispose()
    {
        if (_originalCursor != null)
        {
            FormsUtilities.SetCursor(_originalCursor);
        }
        if (_originalKeyboard != null)
        {
            FormsUtilities.SetKeyboard(_originalKeyboard);
        }
        base.Dispose();
    }

    [Fact]
    public void Install_ReplacesFormsCursorAndKeyboard()
    {
        FormsUtilities.Cursor.ShouldBeSameAs(_driver.Cursor);
        FormsUtilities.Keyboard.ShouldBeSameAs(_driver.Keyboard);
    }

    [Fact]
    public void Read_UnknownPropertyOnDottedPath_NamesThePathItWasGiven()
    {
        new Button { Name = "Ok" }.AddToRoot();

        Should.Throw<GumAutomationException>(() => _driver.Read("Ok.TextInstance", "NoSuchProperty"))
            .Message.ShouldStartWith("'Ok.TextInstance' (");
    }

    [Fact]
    public void Click_ByName_RaisesClickOnce()
    {
        Button button = new Button { Name = "Ok" };
        button.AddToRoot();
        int clicks = 0;
        button.Click += (_, _) => clicks++;

        _driver.Click("Ok");

        clicks.ShouldBe(1);
    }

    [Fact]
    public void Click_SecondaryButton_DoesNotRaiseClick()
    {
        Button button = new Button { Name = "Ok" };
        button.AddToRoot();
        int clicks = 0;
        button.Click += (_, _) => clicks++;

        _driver.Click("Ok", MouseButton.Secondary);

        clicks.ShouldBe(0);
    }

    [Fact]
    public void TypeAndPressKey_GoToTheFocusedTextBox()
    {
        TextBox textBox = new TextBox { Name = "Box" };
        textBox.AddToRoot();

        _driver.Click("Box");
        _driver.Type("abc");
        _driver.PressKey(GumKeys.Back);

        textBox.Text.ShouldBe("ab");
    }

    [Fact]
    public void Drag_SliderThumbPastTheTrackEnd_MovesValueToMaximum()
    {
        Slider slider = new Slider { Width = 200, Minimum = 0, Maximum = 100, Value = 0 };
        slider.AddToRoot();
        Gum.GumService.Default.Root.UpdateLayout();
        GraphicalUiElement thumb = _driver.Find("ThumbInstance");
        int thumbY = (int)(thumb.AbsoluteTop + thumb.AbsoluteHeight / 2);

        _driver.Drag("ThumbInstance", toX: 400, toY: thumbY, moveFrames: 4);

        slider.Value.ShouldBe(100);
        _driver.Cursor.VisualPushed.ShouldBeNull();
    }

    [Fact]
    public void Scroll_OverScrollViewer_MovesItsVerticalOffset()
    {
        ScrollViewer scrollViewer = new ScrollViewer { Name = "Scroller", Width = 200, Height = 100 };
        scrollViewer.AddToRoot();
        for (int i = 0; i < 20; i++)
        {
            scrollViewer.AddChild(new Button { Text = i.ToString() });
        }
        Gum.GumService.Default.Root.UpdateLayout();

        _driver.Scroll("Scroller", detents: -2);

        scrollViewer.VerticalScrollBarValue.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void Read_PrefersTheFormsControlPropertyThenTheVisual()
    {
        CheckBox checkBox = new CheckBox { Name = "Agree", IsChecked = true };
        checkBox.AddToRoot();

        _driver.Read("Agree", "IsChecked").ShouldBe(true);
        _driver.Read("Agree", "Name").ShouldBe("Agree");
        Should.Throw<GumAutomationException>(() => _driver.Read("Agree", "NoSuchProperty"))
            .Message.ShouldContain("NoSuchProperty");
    }

    [Fact]
    public void Step_CountsFrames()
    {
        _driver.Step(4);

        _driver.FrameCount.ShouldBe(4);
    }

    [Fact]
    public void Screenshot_WithoutAWriter_ThrowsNamingTheProblem()
    {
        Should.Throw<GumAutomationException>(() => _driver.Screenshot("out.png"))
            .Message.ShouldContain("screenshot");
    }

    [Fact]
    public void Install_WithCustomInput_LeavesFormsCursorAndKeyboardAlone()
    {
        ICursor? cursorBefore = FormsUtilities.Cursor;
        IInputReceiverKeyboard? keyboardBefore = FormsUtilities.Keyboard;
        GumDriver driver = GumDriver.ForGumService(Gum.GumService.Default);
        driver.Input = new RecordingInput();

        driver.Install();

        FormsUtilities.Cursor.ShouldBeSameAs(cursorBefore);
        FormsUtilities.Keyboard.ShouldBeSameAs(keyboardBefore);
    }

    [Fact]
    public void InputCalls_WithCustomInput_GoThroughTheSink()
    {
        Button button = new Button { Name = "Ok" };
        button.AddToRoot();
        Gum.GumService.Default.Root.UpdateLayout();
        RecordingInput input = new RecordingInput();
        GumDriver driver = GumDriver.ForGumService(Gum.GumService.Default);
        driver.Input = input;
        driver.Install();
        (int x, int y) = driver.CenterOf("Ok");

        driver.Click(10, 20, MouseButton.Secondary);
        driver.Scroll("Ok", detents: -2);
        driver.Type("ab");
        driver.PressKey(GumKeys.Back);

        input.Calls.ShouldBe(new[]
        {
            "MoveTo 10,20", "SetButton Secondary True", "SetButton Secondary False",
            $"MoveTo {x},{y}", "Scroll -2",
            "QueueText ab",
            "SetKey Back True", "SetKey Back False",
        });
    }

    [Theory]
    [InlineData("move")]
    [InlineData("click")]
    [InlineData("drag")]
    [InlineData("scroll")]
    public void TargetedInput_OnHiddenElement_FailsAndSendsNoInput(string command)
    {
        Button button = new Button { Name = "Ok" };
        button.AddToRoot();
        button.IsVisible = false;
        RecordingInput input = new RecordingInput();
        GumDriver driver = GumDriver.ForGumService(Gum.GumService.Default);
        driver.Input = input;
        driver.Install();

        Action call = command switch
        {
            "move" => () => driver.MoveTo("Ok"),
            "click" => () => driver.Click("Ok"),
            "drag" => () => driver.Drag("Ok", 300, 40),
            _ => () => driver.Scroll("Ok", detents: -1),
        };

        Should.Throw<GumAutomationException>(call).Message.ShouldBe("'Ok' is not visible.");
        input.Calls.ShouldBeEmpty();
        driver.FrameCount.ShouldBe(0);
    }

    [Fact]
    public void Click_ElementVisibleButParentHidden_FailsAndSendsNoInput()
    {
        StackPanel panel = new StackPanel();
        panel.AddToRoot();
        Button button = new Button { Name = "Ok" };
        panel.AddChild(button);
        panel.IsVisible = false;
        RecordingInput input = new RecordingInput();
        GumDriver driver = GumDriver.ForGumService(Gum.GumService.Default);
        driver.Input = input;
        driver.Install();

        Should.Throw<GumAutomationException>(() => driver.Click("Ok")).Message.ShouldBe("'Ok' is not visible.");
        button.IsVisible.ShouldBeTrue();
        input.Calls.ShouldBeEmpty();
    }

    [Fact]
    public void Click_TargetHalfClippedByScissor_ClicksTheVisiblePart()
    {
        ContainerRuntime clip = new ContainerRuntime { Width = 100, Height = 100, ClipsChildren = true };
        clip.AddToRoot();
        Button button = new Button { Name = "Ok" };
        button.Visual.Width = 50;
        button.Visual.Height = 40;
        button.Visual.Y = 90;
        clip.AddChild(button.Visual);
        // Covers the clipped-off half, where the whole element's center falls.
        Button cover = new Button { Name = "Cover" };
        cover.Visual.Width = 100;
        cover.Visual.Height = 100;
        cover.Visual.Y = 100;
        cover.AddToRoot();
        int clicks = 0;
        int coverClicks = 0;
        button.Click += (_, _) => clicks++;
        cover.Click += (_, _) => coverClicks++;

        _driver.Click("Ok");

        clicks.ShouldBe(1);
        coverClicks.ShouldBe(0);
    }

    [Theory]
    [InlineData("move")]
    [InlineData("click")]
    [InlineData("drag")]
    [InlineData("scroll")]
    public void TargetedInput_OnElementScrolledOutOfClip_FailsAndSendsNoInput(string command)
    {
        ContainerRuntime clip = new ContainerRuntime { Width = 100, Height = 100, ClipsChildren = true };
        clip.AddToRoot();
        Button button = new Button { Name = "Ok" };
        button.Visual.Height = 40;
        button.Visual.Y = 150;
        clip.AddChild(button.Visual);
        RecordingInput input = new RecordingInput();
        GumDriver driver = GumDriver.ForGumService(Gum.GumService.Default);
        driver.Input = input;
        driver.Install();

        Action call = command switch
        {
            "move" => () => driver.MoveTo("Ok"),
            "click" => () => driver.Click("Ok"),
            "drag" => () => driver.Drag("Ok", 300, 40),
            _ => () => driver.Scroll("Ok", detents: -1),
        };

        Should.Throw<GumAutomationException>(call).Message.ShouldBe("'Ok' is clipped out of view.");
        input.Calls.ShouldBeEmpty();
        driver.FrameCount.ShouldBe(0);
    }

    [Fact]
    public void ClickByText_OnElementScrolledOutOfClip_FailsNamingTheText()
    {
        ContainerRuntime clip = new ContainerRuntime { Width = 100, Height = 100, ClipsChildren = true };
        clip.AddToRoot();
        Button button = new Button { Text = "New Game" };
        button.Visual.Height = 40;
        button.Visual.Y = 150;
        clip.AddChild(button.Visual);
        int clicks = 0;
        button.Click += (_, _) => clicks++;

        GumScriptResult result = GumScriptRunner.Run(_driver, """{"cmd":"click","text":"New Game"}""");

        result.FirstFailure.ShouldNotBeNull().Error.ShouldBe("text 'New Game' is clipped out of view.");
        clicks.ShouldBe(0);
    }

    [Fact]
    public void Click_ChildCrossingBoundsClipEdge_FailsAndSendsNoInput()
    {
        ContainerRuntime clip = new ContainerRuntime { Width = 100, Height = 100, ClipsChildren = true };
        clip.ClipMode = global::RenderingLibrary.ClipMode.Bounds;
        clip.AddToRoot();
        Button button = new Button { Name = "Ok" };
        button.Visual.Width = 50;
        button.Visual.Height = 40;
        button.Visual.Y = 90;
        clip.AddChild(button.Visual);
        RecordingInput input = new RecordingInput();
        GumDriver driver = GumDriver.ForGumService(Gum.GumService.Default);
        driver.Input = input;
        driver.Install();

        Should.Throw<GumAutomationException>(() => driver.Click("Ok")).Message.ShouldBe("'Ok' is clipped out of view.");
        input.Calls.ShouldBeEmpty();
    }

    [Fact]
    public void Click_TargetHalfClippedUnderZoomedOffsetCamera_ClicksTheVisiblePart()
    {
        global::RenderingLibrary.Camera camera = global::RenderingLibrary.SystemManagers.Default.Renderer.Camera;
        float originalZoom = camera.Zoom;
        float originalX = camera.X;
        float originalY = camera.Y;
        try
        {
            camera.Zoom = 2;
            camera.X = -10;
            camera.Y = -20;
            ContainerRuntime clip = new ContainerRuntime { Width = 100, Height = 100, ClipsChildren = true };
            clip.AddToRoot();
            Button button = new Button { Name = "Ok" };
            button.Visual.Width = 50;
            button.Visual.Height = 40;
            button.Visual.Y = 90;
            clip.AddChild(button.Visual);
            Button cover = new Button { Name = "Cover" };
            cover.Visual.Width = 100;
            cover.Visual.Height = 100;
            cover.Visual.Y = 100;
            cover.AddToRoot();
            int clicks = 0;
            int coverClicks = 0;
            button.Click += (_, _) => clicks++;
            cover.Click += (_, _) => coverClicks++;

            _driver.Click("Ok");

            clicks.ShouldBe(1);
            coverClicks.ShouldBe(0);
        }
        finally
        {
            camera.Zoom = originalZoom;
            camera.X = originalX;
            camera.Y = originalY;
        }
    }

    [Fact]
    public void Click_ChildCrossingInheritedBoundsClip_FailsAndSendsNoInput()
    {
        ContainerRuntime outer = new ContainerRuntime { Width = 100, Height = 100, ClipsChildren = true };
        outer.ClipMode = global::RenderingLibrary.ClipMode.Bounds;
        outer.AddToRoot();
        // Taller than outer, so outer walks into it instead of skipping it; its own clip holds the target.
        ContainerRuntime inner = new ContainerRuntime { Width = 100, Height = 200, ClipsChildren = true };
        inner.ClipMode = global::RenderingLibrary.ClipMode.Bounds;
        outer.AddChild(inner);
        Button button = new Button { Name = "Ok" };
        button.Visual.Width = 50;
        button.Visual.Height = 40;
        button.Visual.Y = 90;
        inner.AddChild(button.Visual);
        RecordingInput input = new RecordingInput();
        GumDriver driver = GumDriver.ForGumService(Gum.GumService.Default);
        driver.Input = input;
        driver.Install();

        Should.Throw<GumAutomationException>(() => driver.Click("Ok")).Message.ShouldBe("'Ok' is clipped out of view.");
        input.Calls.ShouldBeEmpty();
    }

    [Fact]
    public void Click_ScissorClipperInsideBoundsClipper_ClicksTheVisiblePart()
    {
        ContainerRuntime outer = new ContainerRuntime { Width = 100, Height = 100, ClipsChildren = true };
        outer.ClipMode = global::RenderingLibrary.ClipMode.Bounds;
        outer.AddToRoot();
        // A Scissor clipper cuts its own children, so the outer Bounds clip no longer skips them.
        ContainerRuntime inner = new ContainerRuntime { Width = 100, Height = 100, ClipsChildren = true };
        outer.AddChild(inner);
        Button button = new Button { Name = "Ok" };
        button.Visual.Width = 50;
        button.Visual.Height = 40;
        button.Visual.Y = 90;
        inner.AddChild(button.Visual);
        Button cover = new Button { Name = "Cover" };
        cover.Visual.Width = 100;
        cover.Visual.Height = 100;
        cover.Visual.Y = 100;
        cover.AddToRoot();
        int clicks = 0;
        int coverClicks = 0;
        button.Click += (_, _) => clicks++;
        cover.Click += (_, _) => coverClicks++;

        _driver.Click("Ok");

        clicks.ShouldBe(1);
        coverClicks.ShouldBe(0);
    }

    [Fact]
    public void Click_TargetCoveredBySibling_FailsAfterTenFramesWithoutPushing()
    {
        Button button = new Button { Name = "Ok" };
        button.AddToRoot();
        Button cover = new Button { Name = "Cover" };
        cover.AddToRoot();
        int clicks = 0;
        int coverPushes = 0;
        button.Click += (_, _) => clicks++;
        cover.Visual.Push += (_, _) => coverPushes++;

        Should.Throw<GumAutomationException>(() => _driver.Click("Ok"))
            .Message.ShouldBe("'Ok' is covered by 'Cover'.");

        // The move frame, then ten frames waiting for the cover to go.
        _driver.FrameCount.ShouldBe(11);
        _driver.Cursor.PrimaryHeld.ShouldBeFalse();
        clicks.ShouldBe(0);
        coverPushes.ShouldBe(0);
    }

    // A target without events of its own, such as the Text inside a button, is judged by the element
    // the click reaches: the button.
    [Theory]
    [InlineData("""{"cmd":"click","text":"New Game"}""", "text 'New Game'")]
    [InlineData("""{"cmd":"click","target":"Ok.TextInstance"}""", "'Ok.TextInstance'")]
    public void ClickOnChildWithoutEvents_ButtonCoveredBySibling_FailsNamingTheCover(string line, string label)
    {
        Button button = new Button { Name = "Ok", Text = "New Game" };
        button.AddToRoot();
        Button cover = new Button { Name = "Cover" };
        cover.AddToRoot();
        int clicks = 0;
        button.Click += (_, _) => clicks++;

        GumScriptResult result = GumScriptRunner.Run(_driver, line);

        result.FirstFailure.ShouldNotBeNull().Error.ShouldBe($"{label} is covered by 'Cover'.");
        clicks.ShouldBe(0);
    }

    [Theory]
    [InlineData("""{"cmd":"click","text":"New Game"}""", "text 'New Game'")]
    [InlineData("""{"cmd":"click","target":"Ok.TextInstance"}""", "'Ok.TextInstance'")]
    public void ClickOnChildWithoutEvents_ButtonUnderModal_FailsAsBlocked(string line, string label)
    {
        Button button = new Button { Name = "Ok", Text = "New Game" };
        button.AddToRoot();
        int clicks = 0;
        button.Click += (_, _) => clicks++;
        ContainerRuntime modal = new ContainerRuntime { Width = 400, Height = 400, HasEvents = false };
        Gum.GumService.Default.ModalRoot.AddChild(modal);

        GumScriptResult result = GumScriptRunner.Run(_driver, line);

        result.FirstFailure.ShouldNotBeNull().Error
            .ShouldBe($"{label} is not receiving the cursor (blocked, for example by a modal).");
        _driver.Cursor.PrimaryHeld.ShouldBeFalse();
        clicks.ShouldBe(0);
    }

    [Theory]
    [InlineData("""{"cmd":"click","text":"New Game"}""")]
    [InlineData("""{"cmd":"click","target":"Ok.TextInstance"}""")]
    public void ClickOnChildWithoutEvents_ButtonUncovered_ClicksTheButton(string line)
    {
        Button button = new Button { Name = "Ok", Text = "New Game" };
        button.AddToRoot();
        int clicks = 0;
        button.Click += (_, _) => clicks++;

        GumScriptResult result = GumScriptRunner.Run(_driver, line);

        result.FirstFailure.ShouldBeNull();
        clicks.ShouldBe(1);
    }

    [Fact]
    public void Click_LabelWithNoClickableAncestor_ClicksWithoutWaiting()
    {
        TextRuntime label = new TextRuntime { Name = "Label", Text = "Score", HasEvents = false };
        Gum.GumService.Default.Root.AddChild(label);

        _driver.Click("Label");

        _driver.Cursor.VisualOver.ShouldBeNull();
        // Move, push and release: no frames spent waiting for a cover.
        _driver.FrameCount.ShouldBe(3);
    }

    [Fact]
    public void Click_CoverRemovedOnThirdFrame_Clicks()
    {
        Button button = new Button { Name = "Ok" };
        button.AddToRoot();
        Button cover = new Button { Name = "Cover" };
        cover.AddToRoot();
        int clicks = 0;
        button.Click += (_, _) => clicks++;
        GumDriver driver = DriverWithFrameHook(frame =>
        {
            if (frame == 3)
            {
                cover.RemoveFromRoot();
            }
        });
        driver.Install();

        driver.Click("Ok");

        clicks.ShouldBe(1);
        driver.FrameCount.ShouldBe(5);
    }

    [Fact]
    public void Click_TargetUnderModalWithoutEvents_FailsWithoutPushing()
    {
        Button button = new Button { Name = "Ok" };
        button.AddToRoot();
        int clicks = 0;
        button.Click += (_, _) => clicks++;
        // Forms sends input only to the top modal child, so nothing in Root is under the cursor.
        ContainerRuntime modal = new ContainerRuntime { Width = 400, Height = 400, HasEvents = false };
        Gum.GumService.Default.ModalRoot.AddChild(modal);

        Should.Throw<GumAutomationException>(() => _driver.Click("Ok"))
            .Message.ShouldBe("'Ok' is not receiving the cursor (blocked, for example by a modal).");

        _driver.FrameCount.ShouldBe(11);
        _driver.Cursor.PrimaryHeld.ShouldBeFalse();
        clicks.ShouldBe(0);
    }

    [Fact]
    public void Click_InputBlockedTarget_FailsWithoutPushing()
    {
        Button button = new Button { Name = "A" };
        button.AddToRoot();
        int clicks = 0;
        button.Click += (_, _) => clicks++;
        button.Visual.IsInputBlocked = true;

        Should.Throw<GumAutomationException>(() => _driver.Click("A"))
            .Message.ShouldBe("'A' is not receiving the cursor (blocked, for example by a modal).");

        _driver.Cursor.PrimaryHeld.ShouldBeFalse();
        clicks.ShouldBe(0);
    }

    [Fact]
    public void Click_TextInsideButton_ClicksTheButton()
    {
        Button button = new Button { Name = "Ok" };
        button.AddToRoot();
        int clicks = 0;
        button.Click += (_, _) => clicks++;

        _driver.Click("TextInstance");

        clicks.ShouldBe(1);
    }

    [Theory]
    [InlineData("click")]
    [InlineData("drag")]
    [InlineData("scroll")]
    public void TargetedInput_CoveredWithCustomSink_FailsWithoutPushOrWheel(string command)
    {
        Button button = new Button { Name = "Ok" };
        button.AddToRoot();
        Button cover = new Button { Name = "Cover" };
        cover.AddToRoot();
        // The game's own cursor: Forms reads it, and the sink feeds it.
        ScriptedCursor gameCursor = new ScriptedCursor();
        FormsUtilities.SetCursor(gameCursor);
        RecordingInput input = new RecordingInput(gameCursor);
        GumDriver driver = GumDriver.ForGumService(Gum.GumService.Default);
        driver.Input = input;
        driver.Install();

        Action call = command switch
        {
            "click" => () => driver.Click("Ok"),
            "drag" => () => driver.Drag("Ok", 300, 40),
            _ => () => driver.Scroll("Ok", detents: -1),
        };

        Should.Throw<GumAutomationException>(call).Message.ShouldBe("'Ok' is covered by 'Cover'.");
        input.Calls.Count.ShouldBe(1);
        input.Calls[0].ShouldStartWith("MoveTo ");
    }

    private static GumDriver DriverWithFrameHook(Action<int> beforeFrame)
    {
        Gum.GumService service = Gum.GumService.Default;
        TimeSpan step = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / 60);
        TimeSpan total = TimeSpan.Zero;
        int frame = 0;
        return new GumDriver(
            () =>
            {
                frame++;
                beforeFrame(frame);
                total += step;
                service.Update(new Microsoft.Xna.Framework.GameTime(total, step));
            },
            () => GumDriver.RootsOf(service));
    }

    private sealed class RecordingInput : IScriptedInput
    {
        // When set, the game cursor this sink feeds, as a game routing input through its own cursor would.
        private readonly ScriptedCursor? _cursor;

        public RecordingInput(ScriptedCursor? cursor = null)
        {
            _cursor = cursor;
        }

        public List<string> Calls { get; } = new();

        public void MoveTo(int x, int y)
        {
            Calls.Add($"MoveTo {x},{y}");
            _cursor?.MoveTo(x, y);
        }

        public void SetButton(MouseButton button, bool held)
        {
            Calls.Add($"SetButton {button} {held}");
            _cursor?.SetButton(button, held);
        }

        public void Scroll(int detents)
        {
            Calls.Add($"Scroll {detents}");
            _cursor?.Scroll(detents);
        }

        public void SetKey(GumKeys key, bool held) => Calls.Add($"SetKey {key} {held}");

        public void QueueText(string text) => Calls.Add($"QueueText {text}");
    }
}
