using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Input;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;
using MonoGameGum.Tests.Input;
using MonoGameGum.TestsCommon;
using Shouldly;
using System;
using Xunit;
using Xunit.Abstractions;
using XnaKeys = Microsoft.Xna.Framework.Input.Keys;

namespace MonoGameGum.Tests.Performance;

/// <summary>
/// A frame of <see cref="Gum.GumService.Update(GameTime)"/> in a common idle input state allocates nothing (#8472):
/// a focused control, a hovered control, a held press, an open ComboBox drop-down, keyboard navigation.
/// Real cursor and keyboard subclasses feed fixed input, since a Moq proxy allocates on every read.
/// </summary>
public class InputUpdateAllocationTests : BaseTestClass
{
    private readonly ITestOutputHelper _output;
    private readonly ICursor? _originalCursor = FormsUtilities.Cursor;
    private readonly IInputReceiverKeyboard? _originalKeyboard = FormsUtilities.Keyboard;
    private readonly FixedCursor _cursor = new FixedCursor();
    private readonly FixedKeyboardState _keyboardState = new FixedKeyboardState();
    private readonly FixedKeyboard _keyboard;
    private readonly GameTime _gameTime = new GameTime();

    public InputUpdateAllocationTests(ITestOutputHelper output)
    {
        _output = output;
        _keyboard = new FixedKeyboard { KeyboardStateProcessor = _keyboardState };
        FormsUtilities.SetCursor(_cursor);
        FormsUtilities.SetKeyboard(_keyboard);
        FrameworkElement.MainCursor = _cursor;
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

    private sealed class FixedCursor : Cursor
    {
        public FixedCursor() : base((GameWindow?)null) { }

        public MouseState Next { get; set; }

        protected override MouseState GetMouseState() => Next;

        protected override TouchCollection GetTouchCollection() => default;
    }

    private sealed class FixedKeyboardState : KeyboardStateProcessor
    {
        public KeyboardState Next { get; set; }

        protected override KeyboardState GetKeyboardState() => Next;
    }

    private sealed class FixedKeyboard : Gum.Input.Keyboard
    {
        public string NextTypedText { get; set; } = "";

        protected override string GetTypedText() => NextTypedText;
    }

    private void Frame()
    {
        TimeSpan step = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / 60);
        _gameTime.TotalGameTime += step;
        _gameTime.ElapsedGameTime = step;
        Gum.GumService.Default.Update(_gameTime);
    }

    private void PlaceCursor(GraphicalUiElement over, bool leftDown = false)
    {
        int x = (int)(over.AbsoluteLeft + over.AbsoluteWidth / 2);
        int y = (int)(over.AbsoluteTop + over.AbsoluteHeight / 2);
        _cursor.Next = new MouseState(x, y, 0, leftDown ? ButtonState.Pressed : ButtonState.Released,
            ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
    }

    private void PlaceCursorAway()
    {
        _cursor.Next = new MouseState(790, 590, 0, ButtonState.Released,
            ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
    }

    private long MeasureIdleFrames(string state)
    {
        AllocationResult result = AllocationMeasurer.Measure(Frame, warmupIterations: 60, measuredIterations: 300);
        _output.WriteLine($"{state}: {result.TotalBytes} bytes over {result.Iterations} frames");
        return result.TotalBytes;
    }

    [Fact]
    public void Update_FocusedButton_AllocatesNothing()
    {
        Button button = new Button();
        button.AddToRoot();
        PlaceCursorAway();
        button.IsFocused = true;

        MeasureIdleFrames("focused Button").ShouldBe(0);
        InteractiveGue.CurrentInputReceiver.ShouldBe(button);
    }

    // A keyboard fed by a game window's text and key events, which FixedKeyboard's overrides bypass.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Activity_WindowKeyboardIdleOrHoldingAKey_AllocatesNothing(bool isKeyHeld)
    {
        FakeGameWindowInput window = new FakeGameWindowInput();
        Gum.Input.Keyboard keyboard = window.CreateKeyboard();
        if (isKeyHeld)
        {
            window.Down(XnaKeys.Right);
        }
        KeyboardState held = isKeyHeld ? new KeyboardState(XnaKeys.Right) : default;
        keyboard.KeyboardStateProcessor.ReadKeyboardState = () => held;
        double time = 0;

        AllocationResult result = AllocationMeasurer.Measure(() => keyboard.Activity(time += 1 / 60.0),
            warmupIterations: 60, measuredIterations: 300);

        result.TotalBytes.ShouldBe(0);
        keyboard.KeyDown(XnaKeys.Right).ShouldBe(isKeyHeld);
    }

    [Fact]
    public void Update_FocusedTextBoxWithCaret_AllocatesNothing()
    {
        TextBox textBox = new TextBox();
        textBox.AddToRoot();
        textBox.Text = "hello";
        PlaceCursorAway();
        textBox.IsFocused = true;

        MeasureIdleFrames("focused TextBox").ShouldBe(0);
        InteractiveGue.CurrentInputReceiver.ShouldBe(textBox);
    }

    [Fact]
    public void Update_FocusedListBox_AllocatesNothing()
    {
        ListBox listBox = new ListBox();
        listBox.AddToRoot();
        for (int i = 0; i < 5; i++)
        {
            listBox.Items.Add("Item " + i);
        }
        listBox.SelectedIndex = 0;
        PlaceCursorAway();
        listBox.IsFocused = true;

        MeasureIdleFrames("focused ListBox").ShouldBe(0);
        InteractiveGue.CurrentInputReceiver.ShouldBe(listBox);
    }

    [Fact]
    public void Update_CursorHoveringButton_AllocatesNothing()
    {
        Button button = new Button();
        button.AddToRoot();
        PlaceCursor(button.Visual);

        MeasureIdleFrames("hovered Button").ShouldBe(0);
        _cursor.VisualOver.ShouldBe(button.Visual);
    }

    [Fact]
    public void Update_CursorMovingOverButton_AllocatesNothing()
    {
        Button button = new Button();
        button.AddToRoot();
        int rollOverBubblingCount = 0;
        button.Visual.RollOverBubbling += (_, _) => rollOverBubblingCount++;
        PlaceCursor(button.Visual);
        MouseState center = _cursor.Next;
        bool right = false;

        AllocationResult result = AllocationMeasurer.Measure(() =>
        {
            right = !right;
            _cursor.Next = new MouseState(center.X + (right ? 1 : 0), center.Y, 0, ButtonState.Released,
                ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
            Frame();
        }, warmupIterations: 60, measuredIterations: 300);
        _output.WriteLine($"cursor moving over Button: {result.TotalBytes} bytes over {result.Iterations} frames");

        result.TotalBytes.ShouldBe(0);
        rollOverBubblingCount.ShouldBeGreaterThanOrEqualTo(300);
    }

    [Fact]
    public void Update_CursorMovingOverButtonWithHoverOverAndRollOverHandlers_AllocatesNothing()
    {
        Button button = new Button();
        button.AddToRoot();
        int cursorReadCount = 0;
        button.Visual.HoverOver += (_, args) => { if (((InputEventArgs)args).InputDevice == _cursor) cursorReadCount++; };
        button.Visual.RollOver += (_, args) => { if (((InputEventArgs)args).InputDevice == _cursor) cursorReadCount++; };
        PlaceCursor(button.Visual);
        MouseState center = _cursor.Next;
        bool right = false;

        AllocationResult result = AllocationMeasurer.Measure(() =>
        {
            right = !right;
            _cursor.Next = new MouseState(center.X + (right ? 1 : 0), center.Y, 0, ButtonState.Released,
                ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
            Frame();
        }, warmupIterations: 60, measuredIterations: 300);
        _output.WriteLine($"cursor moving over Button with HoverOver and RollOver handlers: {result.TotalBytes} bytes over {result.Iterations} frames");

        result.TotalBytes.ShouldBe(0);
        cursorReadCount.ShouldBeGreaterThanOrEqualTo(600);
    }

    [Fact]
    public void Update_FocusedTextBoxAndHoveredButtonWithToolTip_AllocatesNothing()
    {
        TextBox textBox = new TextBox();
        textBox.AddToRoot();
        Button button = new Button();
        button.AddToRoot();
        button.Y = 100;
        button.ToolTip = "tip";
        button.Visual.UpdateLayout();
        PlaceCursor(button.Visual);
        textBox.IsFocused = true;
        // Long enough that the measured frames see one tooltip staying open, not its timed close and reopen.
        ToolTipService.ShowDuration = TimeSpan.FromHours(1);
        try
        {
            MeasureIdleFrames("focused TextBox + hovered Button with open tooltip").ShouldBe(0);
            _cursor.VisualOver.ShouldBe(button.Visual);
            FrameworkElement.PopupRoot.Children.Count.ShouldBe(1);
        }
        finally
        {
            ToolTipService.ResetForTesting();
            ToolTipService.ShowDuration = TimeSpan.FromMilliseconds(5000);
        }
    }

    [Fact]
    public void Update_FocusedButtonWithHotReloadEnabled_AllocatesNothing()
    {
        string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "GumHotReloadAlloc_" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(folder);
        Gum.GumService service = Gum.GumService.Default;
        try
        {
            service.EnableHotReload(System.IO.Path.Combine(folder, "Project.gumx"));
            Button button = new Button();
            button.AddToRoot();
            PlaceCursorAway();
            button.IsFocused = true;

            MeasureIdleFrames("focused Button, hot reload enabled").ShouldBe(0);
        }
        finally
        {
            service._hotReloadManager?.Stop();
            service._hotReloadManager = null;
            System.IO.Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Update_HeldPressOnButton_AllocatesNothing()
    {
        Button button = new Button();
        button.AddToRoot();
        PlaceCursor(button.Visual, leftDown: true);

        MeasureIdleFrames("held press on Button").ShouldBe(0);
        _cursor.VisualPushed.ShouldBe(button.Visual);
    }

    [Fact]
    public void Update_HeldPressWithDraggingHandler_AllocatesNothing()
    {
        Button button = new Button();
        button.AddToRoot();
        int cursorReadCount = 0;
        button.Visual.Dragging += (_, args) => { if (((InputEventArgs)args).InputDevice == _cursor) cursorReadCount++; };
        PlaceCursor(button.Visual, leftDown: true);

        MeasureIdleFrames("held press on Button with Dragging handler").ShouldBe(0);
        cursorReadCount.ShouldBeGreaterThanOrEqualTo(300);
    }

    [Fact]
    public void Update_OpenComboBoxDropDown_AllocatesNothing()
    {
        ComboBox comboBox = new ComboBox();
        comboBox.AddToRoot();
        for (int i = 0; i < 5; i++)
        {
            comboBox.Items.Add("Item " + i);
        }
        PlaceCursorAway();
        Frame();
        comboBox.IsDropDownOpen = true;
        Frame();
        GraphicalUiElement firstItem = (GraphicalUiElement)comboBox.ListBox.ListBoxItems[0].Visual;
        PlaceCursor(firstItem);

        MeasureIdleFrames("open ComboBox drop-down").ShouldBe(0);
        comboBox.IsDropDownOpen.ShouldBeTrue();
        _cursor.VisualOver.ShouldBe(firstItem);
    }

    [Fact]
    public void Update_KeyboardNavigationIdleOnFocusedButton_AllocatesNothing()
    {
        FrameworkElement.KeyboardsForUiControl.Add(_keyboard);
        Button first = new Button();
        first.AddToRoot();
        Button second = new Button();
        second.AddToRoot();
        second.Y = 50;
        PlaceCursorAway();
        first.IsFocused = true;

        MeasureIdleFrames("keyboard navigation idle").ShouldBe(0);
        InteractiveGue.CurrentInputReceiver.ShouldBe(first);
    }

    [Fact]
    public void Update_GamepadNavigationIdleOnFocusedButton_AllocatesNothing()
    {
        Gum.Input.GamePad pad = new Gum.Input.GamePad();
        pad.Activity(new GamePadState(Vector2.Zero, Vector2.Zero, 0, 0, (Buttons)0), 0);
        FrameworkElement.GamePadsForUiControl.Add(pad);
        Button first = new Button();
        first.AddToRoot();
        Button second = new Button();
        second.AddToRoot();
        second.Y = 50;
        PlaceCursorAway();
        first.IsFocused = true;

        MeasureIdleFrames("gamepad navigation idle").ShouldBe(0);
        InteractiveGue.CurrentInputReceiver.ShouldBe(first);
    }

    // #8675: interaction events (a hover change, a click, typing, a drop-down toggle) allocate nothing either.
    // Each case repeats a two-frame cycle so the measured frames are steady state.
    private long MeasureAlternatingFrames(string state, Action<bool> setInput)
    {
        bool even = false;
        AllocationResult result = AllocationMeasurer.Measure(() =>
        {
            even = !even;
            setInput(even);
            Frame();
        }, warmupIterations: 60, measuredIterations: 300);
        _output.WriteLine($"{state}: {result.TotalBytes} bytes over {result.Iterations} frames");
        return result.TotalBytes;
    }

    [Fact]
    public void Update_CursorEnteringAndExitingButton_AllocatesNothing()
    {
        Button button = new Button();
        button.AddToRoot();
        int rollOn = 0;
        int rollOff = 0;
        button.Visual.RollOn += (_, _) => rollOn++;
        button.Visual.RollOff += (_, _) => rollOff++;

        long bytes = MeasureAlternatingFrames("hover enter/exit Button", over =>
        {
            if (over)
            {
                PlaceCursor(button.Visual);
            }
            else
            {
                PlaceCursorAway();
            }
        });

        bytes.ShouldBe(0);
        rollOn.ShouldBeGreaterThanOrEqualTo(150);
        rollOff.ShouldBeGreaterThanOrEqualTo(150);
    }

    [Fact]
    public void Update_CursorEnteringAndExitingButtonInsideContainer_RaisesIncludingChildrenWithoutAllocating()
    {
        Gum.Wireframe.InteractiveGue container = new Gum.GueDeriving.ContainerRuntime();
        container.Width = 400;
        container.Height = 400;
        container.WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        container.HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        container.AddToRoot();
        Button button = new Button();
        container.AddChild(button);
        int rollOn = 0;
        int rollOff = 0;
        container.RollOnIncludingChildren += (_, _) => rollOn++;
        container.RollOffIncludingChildren += (_, _) => rollOff++;
        button.Visual.RollOnIncludingChildren += (_, _) => rollOn++;
        button.Visual.RollOffIncludingChildren += (_, _) => rollOff++;

        long bytes = MeasureAlternatingFrames("hover enter/exit Button inside a container", over =>
        {
            if (over)
            {
                PlaceCursor(button.Visual);
            }
            else
            {
                PlaceCursorAway();
            }
        });

        bytes.ShouldBe(0);
        rollOn.ShouldBeGreaterThanOrEqualTo(300);
        rollOff.ShouldBeGreaterThanOrEqualTo(300);
    }

    [Fact]
    public void Update_PositionMapperMovingOnAndOffButton_AllocatesNothing()
    {
        Button button = new Button();
        button.AddToRoot();
        int rollOn = 0;
        button.Visual.RollOn += (_, _) => rollOn++;
        PlaceCursorAway();
        Vector2 onButton = new Vector2(button.Visual.AbsoluteLeft + 5, button.Visual.AbsoluteTop + 5);
        bool over = false;
        // A null result is the off-UI path, so both branches of the mapper run.
        _cursor.PositionMapper = _ => over ? onButton : null;

        long bytes = MeasureAlternatingFrames("PositionMapper on/off Button", value => over = value);

        bytes.ShouldBe(0);
        rollOn.ShouldBeGreaterThanOrEqualTo(150);
    }

    [Fact]
    public void Update_ClickHandler_ReceivesArgsNamingTheCursor()
    {
        Button button = new Button();
        button.AddToRoot();
        object? deviceInHandler = null;
        button.Click += (_, args) => deviceInHandler = ((InputEventArgs)args).InputDevice;

        PlaceCursor(button.Visual, leftDown: true);
        Frame();
        PlaceCursor(button.Visual, leftDown: false);
        Frame();

        deviceInHandler.ShouldBe(_cursor);
    }

    [Fact]
    public void Update_PressingAndReleasingButton_AllocatesNothing()
    {
        Button button = new Button();
        button.AddToRoot();
        int click = 0;
        button.Click += (_, _) => click++;

        long bytes = MeasureAlternatingFrames("press/release Button", down => PlaceCursor(button.Visual, leftDown: down));

        bytes.ShouldBe(0);
        click.ShouldBeGreaterThanOrEqualTo(150);
    }

    // A string the size of one Text value or wrapped line: header and length (22 bytes), 2 bytes a char, rounded up to 8.
    private static long StringBytes(string value) => (22 + 2L * value.Length + 7) / 8 * 8;

    // Text is a string, so each edit makes its new value and the wrapped line holding it (see TextWrapAllocationTests).
    // Those strings are the floor; the event args and notifications around an edit allocate nothing.
    [Fact]
    public void Update_TypingAndDeletingInTextBox_AllocatesOnlyTheNewTextStrings()
    {
        FrameworkElement.KeyboardsForUiControl.Add(_keyboard);
        TextBox textBox = new TextBox();
        textBox.AddToRoot();
        textBox.Text = "Player One";
        PlaceCursorAway();
        textBox.IsFocused = true;
        KeyboardState backHeld = new KeyboardState(XnaKeys.Back);
        KeyboardState noKeys = default;
        int textChanged = 0;
        textBox.TextChanged += (_, _) => textChanged++;

        long bytes = MeasureAlternatingFrames("type/delete TextBox", type =>
        {
            _keyboard.NextTypedText = type ? "a" : "";
            _keyboardState.Next = type ? noKeys : backHeld;
        });

        // 150 type/delete pairs, each making "Player Onea" and "Player One" as a value and as a wrapped line.
        long stringFloor = 150 * 2 * (StringBytes("Player Onea") + StringBytes("Player One"));
        bytes.ShouldBeLessThanOrEqualTo(stringFloor);
        textChanged.ShouldBeGreaterThanOrEqualTo(300);
        textBox.Text.ShouldBe("Player One");
    }

    // Ratchet, not zero yet: opening the drop-down re-parents its ListBox into the popup root, and that re-parenting
    // (child enumerators, parent and binding-context change notifications) allocates about 680 B a frame.
    [Fact]
    public void Update_OpeningAndClosingComboBox_AllocationBaseline()
    {
        ComboBox comboBox = new ComboBox();
        comboBox.AddToRoot();
        for (int i = 0; i < 4; i++)
        {
            comboBox.Items.Add("Item " + i);
        }
        int opened = 0;
        bool wasOpen = false;

        // A click is a press frame then a release frame, so the drop-down toggles every second frame.
        long bytes = MeasureAlternatingFrames("open/close ComboBox", down =>
        {
            if (comboBox.IsDropDownOpen && !wasOpen)
            {
                opened++;
            }
            wasOpen = comboBox.IsDropDownOpen;
            PlaceCursor(comboBox.Visual, leftDown: down);
        });

        (bytes / 300).ShouldBeLessThanOrEqualTo(700);
        opened.ShouldBeGreaterThanOrEqualTo(50);
    }
}
