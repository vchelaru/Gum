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
    public void KeyDown_WindowLosesFocusBeforeAQueuedPressPlayed_ReleasesTheKeyOnTheNextFrame()
    {
        Window.Tap(Keys.A);
        Window.Down(Keys.Right);
        Window.LoseFocusWithoutKeyUps();
        Frames(3);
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

    private sealed class NoEscapeProcessor : KeyboardStateProcessor
    {
        protected override KeyboardState GetKeyboardState() =>
            new KeyboardState(base.GetKeyboardState().GetPressedKeys().Where(key => key != Keys.Escape).ToArray());
    }

    [Fact]
    public void WindowKeys_ProcessorFiltersAKey_StayFiltered()
    {
        KeyboardStateProcessor original = Keyboard.KeyboardStateProcessor;
        Keyboard.KeyboardStateProcessor = new NoEscapeProcessor { ReadKeyboardState = original.ReadKeyboardState };
        Frame();

        Window.Tap(Keys.Escape);
        Frame();
        Keyboard.KeyPushed(Keys.Escape).ShouldBeFalse();
        Window.Down(Keys.Escape);
        Window.Down(Keys.A);
        Frame();

        Keyboard.KeyPushed(Keys.Escape).ShouldBeFalse();
        Keyboard.KeyPushed(Keys.A).ShouldBeTrue();
    }

    [Fact]
    public void TextBox_UnnamedLetterThenBackspaceOnTheNextFrame_DeletesTheLetter()
    {
        TextBox textBox = FocusedTextBox("abcd");

        Window.Down(Keys.None, 'ö');
        Frame();
        textBox.Text.ShouldBe("abcdö");
        Window.Up(Keys.None);
        Window.Down(Keys.Back);
        Frame();

        textBox.Text.ShouldBe("abcd");
    }

    [Fact]
    public void TextBox_UnnamedLettersInOneFrame_ArriveOnThatFrame()
    {
        TextBox textBox = FocusedTextBox();

        Window.TapUnnamed("привет");
        Frame(600);

        textBox.Text.ShouldBe("привет");
    }

    [Fact]
    public void TextBox_BackspaceBetweenUnnamedLettersInOneFrame_DeletesTheLetterBeforeIt()
    {
        TextBox textBox = FocusedTextBox();

        Window.TapUnnamed("öß");
        Window.Tap(Keys.Back);
        Window.TapUnnamed("é");
        Frame(600);
        Frames(4);

        textBox.Text.ShouldBe("öé");
    }

    [Fact]
    public void TextBox_BackspaceTappedAfterAHeldLetterRepeated_DeletesTheLastRepeat()
    {
        TextBox textBox = FocusedTextBox();
        Window.Down(Keys.A);
        Frame();

        // The OS repeats a held letter as more characters, with no new key change.
        Window.Down(Keys.A);
        Window.Down(Keys.A);
        Window.Tap(Keys.Back);
        Frame(600);
        Frames(3);

        textBox.Text.ShouldBe("aa");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TextBox_ArrowPressedWhileTextStillWaitsForBackspace_MovesAfterTheText(bool isBackspaceReleasedFirst)
    {
        TextBox textBox = FocusedTextBox("abcd");

        Window.Tap(Keys.LeftShift);
        Window.Down(Keys.Back);
        Window.Down(Keys.None, 'ö');
        Frames(3, 200);
        if (isBackspaceReleasedFirst)
        {
            Window.Up(Keys.Back);
        }
        Window.Up(Keys.None);
        Window.Down(Keys.Left);
        Frame(200);
        Window.Up(Keys.Left);
        Window.Up(Keys.Back);
        Frames(6);

        textBox.Text.ShouldBe("abcö");
        textBox.CaretIndex.ShouldBe(3);
    }

    [Fact]
    public void TextBox_AltGrCharacterTapped_ArrivesOnThatFrameAndHoldsNothingBack()
    {
        TextBox textBox = FocusedTextBox();

        Window.TapAltGrQ();
        Window.Tap(Keys.B);
        Frame(600);

        textBox.Text.ShouldBe("@b");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GetStringTyped_Delete_ReturnsItsCharacterOnTheFrameItIsPushed(bool isReleasedInTheSameFrame)
    {
        Window.Down(Keys.Delete);
        if (isReleasedInTheSameFrame)
        {
            Window.Up(Keys.Delete);
        }
        Frame();

        Keyboard.KeyPushed(Keys.Delete).ShouldBeTrue();
        Keyboard.GetStringTyped().ShouldBe("\u007f");
    }

    [Fact]
    public void KeyPushed_KeysPressedInTheSameFrame_ArePushedTogether()
    {
        Window.Down(Keys.Up);
        Window.Down(Keys.Right);
        Window.Down(Keys.Space);
        Frame();

        Keyboard.KeyPushed(Keys.Up).ShouldBeTrue();
        Keyboard.KeyPushed(Keys.Right).ShouldBeTrue();
        Keyboard.KeyPushed(Keys.Space).ShouldBeTrue();

        Window.Up(Keys.Right);
        Window.Down(Keys.Left);
        Frame();

        Keyboard.KeyReleased(Keys.Right).ShouldBeTrue();
        Keyboard.KeyPushed(Keys.Left).ShouldBeTrue();
        Keyboard.KeyDown(Keys.Up).ShouldBeTrue();
    }

    [Fact]
    public void KeyDown_KeyHeldWhenABatchStarts_StaysDownUntilItsReleasePlays()
    {
        Window.Down(Keys.W);
        Frame();

        Window.Tap(Keys.Back);
        Window.Up(Keys.W);
        Frames(2);
        Keyboard.KeyDown(Keys.W).ShouldBeTrue();
        Keyboard.KeyPushed(Keys.W).ShouldBeFalse();
        Frame();

        Keyboard.KeyReleased(Keys.W).ShouldBeTrue();
    }

    [Fact]
    public void KeyPushed_KeyPressedWhileABatchPlays_IsPushedOnceAfterIt()
    {
        Window.Tap(Keys.Back, Keys.Back);
        Frame();
        Window.Down(Keys.W);

        List<int> pushedOn = new List<int>();
        for (int i = 0; i < 8; i++)
        {
            Frame();
            if (Keyboard.KeyPushed(Keys.W))
            {
                pushedOn.Add(i);
            }
        }
        pushedOn.ShouldBe(new List<int> { 3 }, "because three Backspace changes were still queued");
        Keyboard.KeyDown(Keys.W).ShouldBeTrue();

        // The queue is empty again, so keys that change together are reported together.
        Window.Up(Keys.W);
        Window.Down(Keys.A);
        Frame();
        Keyboard.KeyReleased(Keys.W).ShouldBeTrue();
        Keyboard.KeyPushed(Keys.A).ShouldBeTrue();
    }

    [Fact]
    public void Activity_NoKeyChangesTwiceInAFrame_MatchesAKeyboardThatOnlyPolls()
    {
        Keyboard polled = Window.CreateKeyboard(hasKeyEvents: false);
        (Keys Key, char? Typed)[] pool =
        {
            (Keys.A, null), (Keys.B, null), (Keys.Q, null), (Keys.D1, null), (Keys.Space, null), (Keys.Back, null),
            (Keys.Delete, null), (Keys.Enter, null), (Keys.Tab, null), (Keys.Escape, null), (Keys.Up, null),
            (Keys.Right, null), (Keys.LeftShift, null), (Keys.LeftControl, null), (Keys.RightAlt, null),
            (Keys.OemComma, ','), (Keys.None, 'ö'), (Keys.F1, null),
        };
        Random random = new Random(9705);
        HashSet<Keys> held = new HashSet<Keys>();
        int simultaneous = 0;

        for (int frame = 0; frame < 3000; frame++)
        {
            int changes = random.Next(4);
            simultaneous += changes > 1 ? 1 : 0;
            foreach ((Keys key, char? typed) in pool.OrderBy(_ => random.Next()).Take(changes).ToArray())
            {
                if (held.Remove(key))
                {
                    Window.Up(key);
                }
                else
                {
                    held.Add(key);
                    Window.Down(key, typed);
                }
            }

            double time = 100 + frame / 60.0;
            Keyboard.Activity(time);
            polled.Activity(time);

            Keyboard.GetStringTyped().ShouldBe(polled.GetStringTyped(), $"frame {frame}");
            foreach ((Keys key, char? _) in pool)
            {
                (Keyboard.KeyPushed(key), Keyboard.KeyDown(key), Keyboard.KeyReleased(key), Keyboard.KeyTyped(key)).ShouldBe(
                    (polled.KeyPushed(key), polled.KeyDown(key), polled.KeyReleased(key), polled.KeyTyped(key)), $"{key}, frame {frame}");
            }
        }

        simultaneous.ShouldBeGreaterThan(1000);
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
