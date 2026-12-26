using Gum.Tests.Shared;
using Gum.Input;
using Shouldly;
using SkiaHost.TestsCommon;
using GumKeys = Gum.Forms.Input.Keys;

namespace SilkNetGum.Tests;

public class KeyTableCoverageTests
{
    [Fact]
    public void SilkTable_AccountsForEveryGumKey()
    {
        KeyTableCoverage.AssertEveryKeyAccountedFor(Keyboard.GumToSilk, KeyTableCoverage.MediaImeAndLegacyKeys);
    }

    [Fact]
    public void AssertEveryKeyAccountedFor_NamesTheUnmappedKey()
    {
        Dictionary<GumKeys, int> table = Enum.GetValues<GumKeys>()
            .Except(new[] { GumKeys.Home })
            .ToDictionary(key => key, key => 0);

        Exception exception = Should.Throw<Exception>(() =>
            KeyTableCoverage.AssertEveryKeyAccountedFor(table, new GumKeys[0]));

        exception.Message.ShouldContain("Home");
    }

    [Fact]
    public void AssertEveryKeyAccountedFor_NamesAKeyListedUnmappedButPresent()
    {
        Dictionary<GumKeys, int> table = Enum.GetValues<GumKeys>().ToDictionary(key => key, key => 0);

        Exception exception = Should.Throw<Exception>(() =>
            KeyTableCoverage.AssertEveryKeyAccountedFor(table, new[] { GumKeys.Home }));

        exception.Message.ShouldContain("Home");
    }

    [Fact]
    public void SilkTable_MapsEveryKeyToItsEngineKey()
    {
        KeyTablePins.AssertTable(Keyboard.GumToSilk, """
            Back=Backspace Tab Enter Pause CapsLock Escape Space PageUp PageDown End Home Left Up Right Down
            PrintScreen Insert Delete D0=Number0 D1=Number1 D2=Number2 D3=Number3 D4=Number4 D5=Number5 D6=Number6
            D7=Number7 D8=Number8 D9=Number9 A B C D E F G H I J K L M N O P Q R S T U V W X Y Z
            LeftWindows=SuperLeft RightWindows=SuperRight Apps=Menu NumPad0=Keypad0 NumPad1=Keypad1 NumPad2=Keypad2
            NumPad3=Keypad3 NumPad4=Keypad4 NumPad5=Keypad5 NumPad6=Keypad6 NumPad7=Keypad7 NumPad8=Keypad8
            NumPad9=Keypad9 Multiply=KeypadMultiply Add=KeypadAdd Subtract=KeypadSubtract Decimal=KeypadDecimal
            Divide=KeypadDivide F1 F2 F3 F4 F5 F6 F7 F8 F9 F10 F11 F12 NumLock Scroll=ScrollLock LeftShift=ShiftLeft
            RightShift=ShiftRight LeftControl=ControlLeft RightControl=ControlRight LeftAlt=AltLeft
            RightAlt=AltRight OemSemicolon=Semicolon OemPlus=Equal OemComma=Comma OemMinus=Minus OemPeriod=Period
            OemQuestion=Slash OemTilde=GraveAccent OemOpenBrackets=LeftBracket OemPipe=BackSlash
            OemCloseBrackets=RightBracket OemQuotes=Apostrophe OemBackslash=BackSlash
            """);
    }
}
