using Gum.Input;
using SDL3;
using Shouldly;
using GumKeys = Gum.Forms.Input.Keys;

namespace Sdl3Gum.Tests;

/// <summary>The SDL3 keyboard's held keys and typed text come from forwarded SDL key and text-input events.</summary>
public class KeyboardSdl3Tests
{
    [Fact]
    public void KeyDownEvent_HoldsTheMappedKey()
    {
        Keyboard keyboard = new Keyboard();

        keyboard.HandleSdlEvent(SdlEvents.Key(SDL.Scancode.Backspace, true));
        keyboard.Activity(0);

        keyboard.KeyDown(GumKeys.Back).ShouldBeTrue();
        keyboard.KeyPushed(GumKeys.Back).ShouldBeTrue();
    }

    [Fact]
    public void KeyUpEvent_ReleasesTheKey()
    {
        Keyboard keyboard = new Keyboard();
        keyboard.HandleSdlEvent(SdlEvents.Key(SDL.Scancode.A, true));
        keyboard.Activity(0);

        keyboard.HandleSdlEvent(SdlEvents.Key(SDL.Scancode.A, false));
        keyboard.Activity(0.016);

        keyboard.KeyDown(GumKeys.A).ShouldBeFalse();
        keyboard.KeyReleased(GumKeys.A).ShouldBeTrue();
    }

    [Fact]
    public void FocusLost_ReleasesHeldKeys()
    {
        Keyboard keyboard = new Keyboard();
        keyboard.HandleSdlEvent(SdlEvents.Key(SDL.Scancode.LShift, true));

        keyboard.HandleSdlEvent(SdlEvents.FocusLost());
        keyboard.Activity(0);

        keyboard.KeyDown(GumKeys.LeftShift).ShouldBeFalse();
    }

    [Fact]
    public void TextInputEvent_IsTypedText()
    {
        Keyboard keyboard = new Keyboard();

        SdlEvents.WithText("hé", e => keyboard.HandleSdlEvent(e));
        keyboard.Activity(0);

        keyboard.GetStringTyped().ShouldBe("hé");
    }
}
