using Gum.Input;
using Microsoft.Xna.Framework.Input;
using Shouldly;
using Xunit;
using Keyboard = Gum.Input.Keyboard;

namespace MonoGameGum.Tests.Input;

/// <summary>
/// On a MonoGame web build the engine takes keys and typed text from the whole page, so keys typed in an
/// HTML input elsewhere on the page also show up in its polled state and text input (#9147). While the
/// game doesn't have keyboard focus, Gum ignores them.
/// </summary>
public class KeyboardPageFocusTests
{
    private bool _isGameFocused = true;
    private Keys[] _polled = System.Array.Empty<Keys>();

    private KeyboardStateProcessor Processor() => new KeyboardStateProcessor
    {
        ReadKeyboardState = () => new KeyboardState(_polled),
        ReadIsGameFocused = () => _isGameFocused,
    };

    [Fact]
    public void Update_KeyHeldInGameWhenFocusLeaves_IsReleasedOnce()
    {
        KeyboardStateProcessor processor = Processor();
        _polled = new[] { Keys.Y };
        processor.Update();
        processor.KeyPushed(Keys.Y).ShouldBeTrue();

        _isGameFocused = false;
        processor.Update();
        processor.IsKeyDown(Keys.Y).ShouldBeFalse();
        processor.KeyReleased(Keys.Y).ShouldBeTrue();

        _polled = System.Array.Empty<Keys>();
        processor.Update();
        processor.KeyReleased(Keys.Y).ShouldBeFalse();
    }

    [Fact]
    public void Update_KeyPressedOutsideGame_StaysIgnoredUntilReleasedEvenAfterFocusReturns()
    {
        KeyboardStateProcessor processor = Processor();
        _isGameFocused = false;
        _polled = new[] { Keys.X };
        processor.Update();
        processor.IsKeyDown(Keys.X).ShouldBeFalse();
        processor.KeyPushed(Keys.X).ShouldBeFalse();

        _isGameFocused = true;
        processor.Update();
        processor.IsKeyDown(Keys.X).ShouldBeFalse();
        processor.KeyPushed(Keys.X).ShouldBeFalse();

        _polled = System.Array.Empty<Keys>();
        processor.Update();
        processor.KeyReleased(Keys.X).ShouldBeFalse();

        _polled = new[] { Keys.X };
        processor.Update();
        processor.KeyPushed(Keys.X).ShouldBeTrue();
    }

    [Fact]
    public void Update_KeyPressedOutsideGame_OtherKeysPressedInGameStillCount()
    {
        KeyboardStateProcessor processor = Processor();
        _isGameFocused = false;
        _polled = new[] { Keys.LeftShift };
        processor.Update();

        _isGameFocused = true;
        _polled = new[] { Keys.LeftShift, Keys.A };
        processor.Update();

        processor.KeyPushed(Keys.A).ShouldBeTrue();
        processor.IsKeyDown(Keys.LeftShift).ShouldBeFalse();
    }

    [Fact]
    public void RecordKeyDown_KeyPressedOutsideGameThenPressedAgainInGame_IsPushed()
    {
        KeyboardStateProcessor processor = Processor();
        _isGameFocused = false;
        _polled = new[] { Keys.X };
        processor.Update();

        // Released and pressed again on the canvas between two frames: the polled state never shows it up.
        _isGameFocused = true;
        processor.RecordKeyUp(Keys.X);
        processor.RecordKeyDown(Keys.X);
        processor.Update();

        processor.KeyPushed(Keys.X).ShouldBeTrue();

        // Still held on the next frame, once the recorded press has played out.
        processor.Update();
        processor.IsKeyDown(Keys.X).ShouldBeTrue();
    }

    [Fact]
    public void Activity_TextTypedWhileGameUnfocused_IsDropped()
    {
        TypingKeyboard keyboard = new TypingKeyboard();
        keyboard.KeyboardStateProcessor = Processor();

        _isGameFocused = false;
        keyboard.Text = "q";
        keyboard.Activity(0.016);
        keyboard.GetStringTyped().ShouldBe("");

        _isGameFocused = true;
        keyboard.Text = "c";
        keyboard.Activity(0.032);
        keyboard.GetStringTyped().ShouldBe("c");
    }

    private sealed class TypingKeyboard : Keyboard
    {
        public string Text { get; set; } = "";

        protected override string GetTypedText() => Text;
    }
}
