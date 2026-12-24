using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Input;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Moq;
using Shouldly;
using System.Reflection;
using Xunit;
using Keyboard = Gum.Input.Keyboard;

namespace MonoGameGum.Tests.Input;

/// <summary>
/// A desktop game window's key events reach the keyboard, so a key pressed and released within one frame
/// is not lost (#9705).
/// </summary>
public class KeyboardWindowKeyEventTests : WindowKeyboardTestBase
{
    [Theory]
    [InlineData(Keys.Back, "abc")]
    [InlineData(Keys.Delete, "abcd")]
    public void TextBox_EditingKeyTappedWithinOneFrame_DeletesOneCharacter(Keys key, string expected)
    {
        TextBox textBox = FocusedTextBox("abcd");
        if (key == Keys.Delete)
        {
            textBox.Text = "xabcd";
            textBox.CaretIndex = 0;
        }

        Window.Tap(key);
        Frame(600);
        Frame();

        textBox.Text.ShouldBe(expected);
    }

    [Fact]
    public void TextBox_BackspaceBetweenLettersInOneFrame_DeletesTheLetterBeforeIt()
    {
        TextBox textBox = FocusedTextBox();

        Window.Tap(Keys.A, Keys.Back, Keys.B);
        Frame(600);
        Frames(10);

        textBox.Text.ShouldBe("b");
    }

    [Fact]
    public void TextBox_TextAfterABackspaceTyped_IsNotLostWhenTheProcessorIsReplaced()
    {
        TextBox textBox = FocusedTextBox("a");
        Window.Tap(Keys.Back, Keys.B);

        Keyboard.KeyboardStateProcessor = new KeyboardStateProcessor { ReadKeyboardState = () => new KeyboardState() };
        Frames(3);

        textBox.Text.ShouldBe("ab");
    }

    [Fact]
    public void TextBox_LettersOnlyInOneFrame_ArriveOnThatFrame()
    {
        TextBox textBox = FocusedTextBox();

        Window.Down(Keys.LeftShift);
        Window.Tap(Keys.H);
        Window.Up(Keys.LeftShift);
        Window.Tap(Keys.E, Keys.L, Keys.L, Keys.O, Keys.Space, Keys.D1);
        Frame(600);

        textBox.Text.ShouldBe("Hello 1");
    }

    [Fact]
    public void TextBox_TenBackspacesInOneFrame_DeleteTenCharactersOverTwentyFrames()
    {
        TextBox textBox = FocusedTextBox("0123456789ab");

        for (int i = 0; i < 10; i++)
        {
            Window.Tap(Keys.Back);
        }
        Frame(600);
        textBox.Text.ShouldBe("0123456789a");
        Frames(18);
        textBox.Text.ShouldBe("01");
        Frames(10);

        textBox.Text.ShouldBe("01");
    }

    [Fact]
    public void TextBox_KeysPressedWhileGumWasNotUpdating_AreNotReplayed()
    {
        TextBox textBox = FocusedTextBox("abcd");

        Window.Tap(Keys.Back);
        Milliseconds += 1500;
        Window.Tap(Keys.Back, Keys.Back);
        Frames(8);
        textBox.Text.ShouldBe("abcd");

        Window.Tap(Keys.Back);
        Frames(2);
        textBox.Text.ShouldBe("abc", "because keys pressed after the pause still count");
    }

    [Fact]
    public void TextBox_KeysStillPlayingAfterASecondOfSlowFrames_AreNotDropped()
    {
        TextBox textBox = FocusedTextBox("abcd");

        Window.Tap(Keys.Back, Keys.Back, Keys.Back);
        Frames(6, 600);

        textBox.Text.ShouldBe("a");
    }

    [Fact]
    public void KeyDown_WindowLosesFocusWithTheKeyDown_ReleasesTheKey()
    {
        Window.Down(Keys.Right);
        Frame();
        Keyboard.KeyDown(Keys.Right).ShouldBeTrue();

        Window.LoseFocusWithoutKeyUps();
        Frame();

        Keyboard.KeyDown(Keys.Right).ShouldBeFalse();
        Keyboard.KeyReleased(Keys.Right).ShouldBeTrue();
    }

    [Fact]
    public void KeyDown_WindowLosesFocusBeforeThePressPlayed_ReleasesTheKeyOnTheNextFrame()
    {
        Window.Down(Keys.Right);
        Window.LoseFocusWithoutKeyUps();
        Frame();
        Keyboard.KeyPushed(Keys.Right).ShouldBeTrue();

        Frame();

        Keyboard.KeyDown(Keys.Right).ShouldBeFalse();
    }

    [Fact]
    public void SetKeyboard_ReplacedKeyboard_StopsReceivingWindowKeysUntilInstalledAgain()
    {
        Window.Tap(Keys.Enter);

        FormsUtilities.SetKeyboard(new Mock<IInputReceiverKeyboard>().Object);
        Window.HasKeySubscriber.ShouldBeFalse();

        FormsUtilities.SetKeyboard(Keyboard);
        Window.HasKeySubscriber.ShouldBeTrue();
        Frame();
        Keyboard.KeyPushed(Keys.Enter).ShouldBeFalse("because the press was made before the keyboard was replaced");

        Window.Tap(Keys.Enter);
        Frame();
        Keyboard.KeyPushed(Keys.Enter).ShouldBeTrue();
    }

    private sealed class NoKeysProcessor : KeyboardStateProcessor
    {
        protected override KeyboardState GetKeyboardState() => new KeyboardState();
    }

    [Fact]
    public void WindowKeys_ProcessorReplacesTheInputSource_DoNotMixIn()
    {
        Keyboard.KeyboardStateProcessor = new NoKeysProcessor();
        Frame();

        Window.Tap(Keys.Enter);
        Frame();

        Keyboard.KeyPushed(Keys.Enter).ShouldBeFalse();
    }

    [Fact]
    public void CreateWindowKeyEventSource_WebBuildOrNoWindow_IsNull()
    {
        GameWindow window = new Mock<GameWindow>().Object;

        Keyboard.CreateWindowKeyEventSource(window, isBrowser: true).ShouldBeNull();
        Keyboard.CreateWindowKeyEventSource(null, isBrowser: false).ShouldBeNull();
    }

    [Fact]
    public void CreateWindowKeyEventSource_DesktopWindow_DeliversItsKeyEventsUntilUnsubscribed()
    {
        GameWindow window = new Mock<GameWindow>().Object;
        List<(Keys Key, bool IsDown)> received = new List<(Keys Key, bool IsDown)>();
        Action<Keys, bool> onKey = (key, isDown) => received.Add((key, isDown));
        IWindowKeyEventSource source = Keyboard.CreateWindowKeyEventSource(window, isBrowser: false)!;

        source.Subscribe(onKey);
        Raise(window, "OnKeyDown", Keys.Back);
        Raise(window, "OnKeyUp", Keys.Back);
        source.Unsubscribe(onKey);
        Raise(window, "OnKeyDown", Keys.A);

        received.ShouldBe(new[] { (Keys.Back, true), (Keys.Back, false) });
    }

    private static void Raise(GameWindow window, string method, Keys key) =>
        typeof(GameWindow).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!
            .Invoke(window, new object[] { new InputKeyEventArgs(key) });
}
