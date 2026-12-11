using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Input;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;
using Shouldly;
using Xunit;
using Keyboard = Gum.Input.Keyboard;

namespace MonoGameGum.Tests.Input;

/// <summary>
/// A key pressed and released between two frames (#9134): the polled keyboard state shows the key up
/// on both frames, so only the key events the platform reported reveal the press.
/// </summary>
public class KeyboardSubFrameKeyTests : BaseTestClass
{
    private readonly ICursor? _originalCursor = FormsUtilities.Cursor;
    private readonly IInputReceiverKeyboard? _originalKeyboard = FormsUtilities.Keyboard;
    private TimeSpan _total;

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

    private sealed class IdleCursor : Cursor
    {
        public IdleCursor() : base((GameWindow?)null) { }

        protected override MouseState GetMouseState() => new MouseState();

        protected override TouchCollection GetTouchCollection() => new TouchCollection();
    }

    private static KeyboardStateProcessor Processor(Func<KeyboardState> polled) =>
        new KeyboardStateProcessor { ReadKeyboardState = polled };

    private void Frame()
    {
        TimeSpan step = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / 60);
        _total += step;
        Gum.GumService.Default.Update(new GameTime(_total, step));
    }

    // Installs a keyboard that polls no keys and drives Forms controls.
    private Keyboard InstallKeyboard()
    {
        Keyboard keyboard = new Keyboard();
        keyboard.KeyboardStateProcessor = Processor(() => new KeyboardState());
        FormsUtilities.SetKeyboard(keyboard);
        FormsUtilities.SetCursor(new IdleCursor());
        FrameworkElement.KeyboardsForUiControl.Add(keyboard);
        return keyboard;
    }

    [Fact]
    public void Update_KeyDownAndUpBetweenFrames_PushesThenReleasesOnTheNextFrames()
    {
        KeyboardStateProcessor processor = Processor(() => new KeyboardState());
        processor.Update();

        processor.RecordKeyDown(Keys.Enter);
        processor.RecordKeyUp(Keys.Enter);
        processor.Update();

        processor.KeyPushed(Keys.Enter).ShouldBeTrue();
        processor.IsKeyDown(Keys.Enter).ShouldBeTrue();
        processor.KeyReleased(Keys.Enter).ShouldBeFalse();

        processor.Update();

        processor.KeyPushed(Keys.Enter).ShouldBeFalse();
        processor.IsKeyDown(Keys.Enter).ShouldBeFalse();
        processor.KeyReleased(Keys.Enter).ShouldBeTrue();

        processor.Update();

        processor.KeyPushed(Keys.Enter).ShouldBeFalse();
        processor.KeyReleased(Keys.Enter).ShouldBeFalse();
    }

    [Fact]
    public void Update_HeldKeyWithRepeatedKeyDownEvents_PushesOnceAndStaysDown()
    {
        KeyboardState polled = new KeyboardState();
        KeyboardStateProcessor processor = Processor(() => polled);
        processor.Update();

        processor.RecordKeyDown(Keys.Right);
        polled = new KeyboardState(Keys.Right);
        int pushes = 0;
        for (int i = 0; i < 4; i++)
        {
            // The browser repeats keydown while a key is held.
            processor.RecordKeyDown(Keys.Right);
            processor.Update();
            if (processor.KeyPushed(Keys.Right)) pushes++;
            processor.IsKeyDown(Keys.Right).ShouldBeTrue();
        }

        pushes.ShouldBe(1);
    }

    [Fact]
    public void Update_TwoKeysPressedBetweenFrames_PlayOneTransitionPerFrameInOrder()
    {
        KeyboardStateProcessor processor = Processor(() => new KeyboardState());
        processor.Update();

        processor.RecordKeyDown(Keys.A);
        processor.RecordKeyUp(Keys.A);
        processor.RecordKeyDown(Keys.B);
        processor.RecordKeyUp(Keys.B);

        processor.Update();
        processor.KeyPushed(Keys.A).ShouldBeTrue();
        processor.IsKeyDown(Keys.B).ShouldBeFalse();
        processor.Update();
        processor.KeyReleased(Keys.A).ShouldBeTrue();
        processor.IsKeyDown(Keys.B).ShouldBeFalse();
        processor.Update();
        processor.KeyPushed(Keys.B).ShouldBeTrue();
        processor.IsKeyDown(Keys.A).ShouldBeFalse();
        processor.Update();
        processor.KeyReleased(Keys.B).ShouldBeTrue();
    }

    [Fact]
    public void Clear_DropsQueuedKeys()
    {
        KeyboardStateProcessor processor = Processor(() => new KeyboardState());
        processor.Update();

        processor.RecordKeyDown(Keys.Enter);
        processor.Clear();
        processor.Update();

        processor.KeyPushed(Keys.Enter).ShouldBeFalse();
    }

    [Theory]
    [InlineData(9, 0, Keys.Tab)]
    [InlineData(13, 0, Keys.Enter)]
    [InlineData(27, 0, Keys.Escape)]
    [InlineData(40, 0, Keys.Down)]
    [InlineData(65, 0, Keys.A)]
    [InlineData(16, 1, Keys.LeftShift)]
    [InlineData(16, 2, Keys.RightShift)]
    [InlineData(17, 1, Keys.LeftControl)]
    [InlineData(17, 2, Keys.RightControl)]
    [InlineData(18, 1, Keys.LeftAlt)]
    [InlineData(18, 2, Keys.RightAlt)]
    public void BrowserEvents_KeyCodeAndLocation_ReachTheKeyboardAsXnaKeys(int keyCode, int location, Keys expected)
    {
        BrowserInputEvents events = new BrowserInputEvents();
        Keyboard keyboard = new Keyboard();
        keyboard.KeyboardStateProcessor = Processor(() => new KeyboardState());
        events.Attach(keyboard);
        keyboard.Activity(0);

        events.RaiseKeyDown(keyCode, location, "CANVAS");
        events.RaiseKeyUp(keyCode, location, "CANVAS");
        keyboard.Activity(0.016);

        keyboard.KeyPushed(expected).ShouldBeTrue();
    }

    [Fact]
    public void BrowserEvents_AfterDetach_ReachNoKeyboard()
    {
        BrowserInputEvents events = new BrowserInputEvents();
        Keyboard keyboard = new Keyboard();
        keyboard.KeyboardStateProcessor = Processor(() => new KeyboardState());
        events.Attach(keyboard);
        keyboard.Activity(0);

        events.Detach();
        events.RaiseKeyDown(13, 0, "CANVAS");
        keyboard.Activity(0.016);

        keyboard.KeyPushed(Keys.Enter).ShouldBeFalse();
    }

    [Fact]
    public void Update_TabDownAndUpBetweenFrames_MovesFocusToTheNextControl()
    {
        Keyboard keyboard = InstallKeyboard();
        Button first = new Button();
        first.AddToRoot();
        Button second = new Button();
        second.Y = 100;
        second.AddToRoot();
        first.IsFocused = true;
        Frame();

        keyboard.KeyboardStateProcessor.RecordKeyDown(Keys.Tab);
        keyboard.KeyboardStateProcessor.RecordKeyUp(Keys.Tab);
        Frame();
        Frame();
        Frame();

        second.IsFocused.ShouldBeTrue();
        first.IsFocused.ShouldBeFalse();
    }

    [Fact]
    public void Update_EnterDownAndUpBetweenFrames_ClicksTheFocusedButtonOnce()
    {
        Keyboard keyboard = InstallKeyboard();
        Button button = new Button();
        button.AddToRoot();
        int clicks = 0;
        button.Click += (_, _) => clicks++;
        button.IsFocused = true;
        Frame();

        keyboard.KeyboardStateProcessor.RecordKeyDown(Keys.Enter);
        keyboard.KeyboardStateProcessor.RecordKeyUp(Keys.Enter);
        Frame();
        Frame();
        Frame();

        clicks.ShouldBe(1);
    }
}
