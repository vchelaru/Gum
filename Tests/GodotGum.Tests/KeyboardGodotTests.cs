using Godot;
using Gum.Input;
using Shouldly;
using SkiaHost.TestsCommon;
using Gum.Tests.Shared;
using GumKeys = Gum.Forms.Input.Keys;

namespace GodotGum.Tests;

/// <summary>The Godot keyboard's held keys and typed text come from the values of Godot's key events.</summary>
public class KeyboardGodotTests
{
    private static readonly GumKeys[] GodotFunctionKeys =
    {
        GumKeys.F13, GumKeys.F14, GumKeys.F15, GumKeys.F16, GumKeys.F17, GumKeys.F18,
        GumKeys.F19, GumKeys.F20, GumKeys.F21, GumKeys.F22, GumKeys.F23, GumKeys.F24,
    };

    private readonly Keyboard _keyboard = new Keyboard();

    private void Press(Key key, KeyLocation location = KeyLocation.Unspecified, string text = "") =>
        _keyboard.HandleKey(key, key, location, text == "" ? 0 : char.ConvertToUtf32(text, 0), isPressed: true);

    private void Release(Key key, KeyLocation location = KeyLocation.Unspecified) =>
        _keyboard.HandleKey(key, key, location, 0, isPressed: false);

    [Fact]
    public void Press_HoldsTheKeyUntilItsRelease()
    {
        Press(Key.A);
        _keyboard.Activity(0);
        _keyboard.KeyPushed(GumKeys.A).ShouldBeTrue();
        _keyboard.Activity(0.016);
        _keyboard.KeyDown(GumKeys.A).ShouldBeTrue();

        Release(Key.A);
        _keyboard.Activity(0.032);

        _keyboard.KeyDown(GumKeys.A).ShouldBeFalse();
        _keyboard.KeyReleased(GumKeys.A).ShouldBeTrue();
    }

    [Fact]
    public void PressAndReleaseBetweenFrames_IsDownForOneFrame()
    {
        Press(Key.Enter);
        Release(Key.Enter);

        _keyboard.Activity(0);
        _keyboard.KeyPushed(GumKeys.Enter).ShouldBeTrue();

        _keyboard.Activity(0.016);
        _keyboard.KeyDown(GumKeys.Enter).ShouldBeFalse();
    }

    [Theory]
    [InlineData("é")]
    [InlineData("😀")]
    public void Text_ComesFromTheEventsCharacter(string text)
    {
        Press(Key.E, text: text);
        _keyboard.Activity(0);

        _keyboard.GetStringTyped().ShouldBe(text);
    }

    [Fact]
    public void Keycode_WinsOverThePhysicalKey()
    {
        // The key labeled A on an AZERTY keyboard sits where Q is on a US one.
        _keyboard.HandleKey(Key.A, Key.Q, KeyLocation.Unspecified, 0, isPressed: true);
        _keyboard.Activity(0);

        _keyboard.KeyDown(GumKeys.A).ShouldBeTrue();
        _keyboard.KeyDown(GumKeys.Q).ShouldBeFalse();
    }

    [Fact]
    public void Release_ReportedAsAnotherKeycode_StillReleases()
    {
        // Num Lock pressed while keypad 7 is held changes its keycode to Home.
        _keyboard.HandleKey(Key.Kp7, Key.Kp7, KeyLocation.Unspecified, 0, isPressed: true);
        _keyboard.Activity(0);
        _keyboard.HandleKey(Key.Home, Key.Kp7, KeyLocation.Unspecified, 0, isPressed: false);
        _keyboard.Activity(0.016);

        _keyboard.KeyDown(GumKeys.NumPad7).ShouldBeFalse();
    }

    [Theory]
    [InlineData(Key.Shift, GumKeys.LeftShift, GumKeys.RightShift)]
    [InlineData(Key.Ctrl, GumKeys.LeftControl, GumKeys.RightControl)]
    [InlineData(Key.Alt, GumKeys.LeftAlt, GumKeys.RightAlt)]
    [InlineData(Key.Meta, GumKeys.LeftWindows, GumKeys.RightWindows)]
    public void Modifiers_AreToldApartByLocation(Key key, GumKeys left, GumKeys right)
    {
        Press(key, KeyLocation.Right);
        _keyboard.Activity(0);
        _keyboard.KeyDown(right).ShouldBeTrue();
        _keyboard.KeyDown(left).ShouldBeFalse();
        Release(key, KeyLocation.Right);

        // Godot reports no location where the platform has none.
        Press(key);
        _keyboard.Activity(0.016);
        _keyboard.KeyDown(left).ShouldBeTrue();
        _keyboard.KeyDown(right).ShouldBeFalse();
    }

    [Theory]
    [InlineData(Key.KpEnter, GumKeys.Enter)]
    [InlineData(Key.Backtab, GumKeys.Tab)]
    public void GodotOnlyKeys_ActAsTheirGumKey(Key key, GumKeys expected)
    {
        Press(key);
        _keyboard.Activity(0);

        _keyboard.KeyDown(expected).ShouldBeTrue();
    }

    [Fact]
    public void ReleaseAll_ReleasesHeldAndTappedKeys()
    {
        Press(Key.Shift, KeyLocation.Left);

        _keyboard.ReleaseAll();
        _keyboard.Activity(0);

        _keyboard.KeyDown(GumKeys.LeftShift).ShouldBeFalse();
    }

    [Theory]
    [InlineData(Key.W, true, true)]
    [InlineData(Key.Escape, true, true)]
    [InlineData(Key.F1, true, false)]
    [InlineData(Key.F35, true, false)]
    [InlineData(Key.W, false, false)]
    [InlineData(Key.Escape, false, false)]
    [InlineData(Key.Tab, false, true)]
    [InlineData(Key.Space, false, true)]
    [InlineData(Key.Left, false, true)]
    [InlineData(Key.Pagedown, false, true)]
    public void IsTakenByFocusedControl_LeavesTheGameItsKeys(Key key, bool isTextControl, bool expected) =>
        Keyboard.IsTakenByFocusedControl(key, isTextControl).ShouldBe(expected);

    [Fact]
    public void GodotTable_AccountsForEveryGumKey() =>
        KeyTableCoverage.AssertEveryKeyAccountedFor(
            Keyboard.GumToGodot, KeyTableCoverage.MediaImeAndLegacyKeys.Except(GodotFunctionKeys));

    [Fact]
    public void GodotTable_MapsEveryKeyToItsEngineKey() =>
        KeyTablePins.AssertTable(Keyboard.GumToGodot.ToDictionary(pair => pair.Key, pair => pair.Value.Key), """
            Back=Backspace Tab Enter Pause CapsLock=Capslock Escape Space PageUp=Pageup PageDown=Pagedown End Home
            Left Up Right Down PrintScreen=Print Insert Delete D0=Key0 D1=Key1 D2=Key2 D3=Key3 D4=Key4 D5=Key5
            D6=Key6 D7=Key7 D8=Key8 D9=Key9 A B C D E F G H I J K L M N O P Q R S T U V W X Y Z
            LeftWindows=Meta RightWindows=Meta Apps=Menu NumPad0=Kp0 NumPad1=Kp1 NumPad2=Kp2 NumPad3=Kp3 NumPad4=Kp4
            NumPad5=Kp5 NumPad6=Kp6 NumPad7=Kp7 NumPad8=Kp8 NumPad9=Kp9 Multiply=KpMultiply Add=KpAdd
            Subtract=KpSubtract Decimal=KpPeriod Divide=KpDivide F1 F2 F3 F4 F5 F6 F7 F8 F9 F10 F11 F12 F13 F14 F15
            F16 F17 F18 F19 F20 F21 F22 F23 F24 NumLock=Numlock Scroll=Scrolllock LeftShift=Shift RightShift=Shift
            LeftControl=Ctrl RightControl=Ctrl LeftAlt=Alt RightAlt=Alt OemSemicolon=Semicolon OemPlus=Equal
            OemComma=Comma OemMinus=Minus OemPeriod=Period OemQuestion=Slash OemTilde=Quoteleft
            OemOpenBrackets=Bracketleft OemPipe=Backslash OemCloseBrackets=Bracketright OemQuotes=Apostrophe
            OemBackslash=Backslash
            """);
}
