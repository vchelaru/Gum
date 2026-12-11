using Gum.Input;
using Microsoft.Xna.Framework.Input;
using Shouldly;
using Xunit;
using Keyboard = Gum.Input.Keyboard;

namespace MonoGameGum.Tests.Input;

/// <summary>
/// The browser key listener takes a key press only while the game has keyboard focus, so typing in an
/// HTML input elsewhere on the page doesn't reach Gum (#9134). Releases always reach it, so a key can't
/// stick down when focus moves while it is held.
/// </summary>
public class BrowserKeyTargetTests
{
    const int TabKeyCode = 9;

    [Theory]
    [InlineData("CANVAS")]
    [InlineData("BODY")]
    [InlineData("HTML")]
    public void IsGameKeyboardTarget_CanvasOrPage_IsTrue(string targetTagName)
    {
        BrowserInputEvents.IsGameKeyboardTarget(targetTagName).ShouldBeTrue();
    }

    [Theory]
    [InlineData("INPUT")]
    [InlineData("TEXTAREA")]
    [InlineData("SELECT")]
    [InlineData("BUTTON")]
    [InlineData("A")]
    [InlineData("DIV")]
    [InlineData(null)]
    public void IsGameKeyboardTarget_AnotherPageElement_IsFalse(string? targetTagName)
    {
        BrowserInputEvents.IsGameKeyboardTarget(targetTagName).ShouldBeFalse();
    }

    [Fact]
    public void RaiseKeyDown_InAnotherPageElement_IsNotRecorded()
    {
        BrowserInputEvents events = new BrowserInputEvents();
        Keyboard keyboard = AttachedKeyboard(events);

        events.RaiseKeyDown(TabKeyCode, 0, "INPUT");
        events.RaiseKeyUp(TabKeyCode, 0, "INPUT");
        keyboard.Activity(0.016);

        keyboard.KeyPushed(Keys.Tab).ShouldBeFalse();
    }

    [Fact]
    public void RaiseKeyUp_InAnotherPageElementAfterAGamePress_ReleasesTheKey()
    {
        BrowserInputEvents events = new BrowserInputEvents();
        Keyboard keyboard = AttachedKeyboard(events);

        events.RaiseKeyDown(TabKeyCode, 0, "CANVAS");
        keyboard.Activity(0.016);
        keyboard.KeyDown(Keys.Tab).ShouldBeTrue();

        events.RaiseKeyUp(TabKeyCode, 0, "INPUT");
        keyboard.Activity(0.016);

        keyboard.KeyDown(Keys.Tab).ShouldBeFalse();
        keyboard.KeyReleased(Keys.Tab).ShouldBeTrue();
    }

    [Fact]
    public void RaiseKeyDown_RepeatOfAKeyPressedInAnotherPageElement_IsNotRecorded()
    {
        BrowserInputEvents events = new BrowserInputEvents();
        Keyboard keyboard = AttachedKeyboard(events);

        // Held in an HTML input, then the canvas is clicked: the key's repeats now target the canvas.
        events.RaiseKeyDown(TabKeyCode, 0, "INPUT");
        events.RaiseKeyDown(TabKeyCode, 0, "CANVAS", isRepeat: true);
        keyboard.Activity(0.016);

        keyboard.KeyPushed(Keys.Tab).ShouldBeFalse();
    }

    private static Keyboard AttachedKeyboard(BrowserInputEvents events)
    {
        Keyboard keyboard = new Keyboard();
        keyboard.KeyboardStateProcessor = new KeyboardStateProcessor { ReadKeyboardState = () => new KeyboardState() };
        events.Attach(keyboard);
        keyboard.Activity(0);
        return keyboard;
    }
}
