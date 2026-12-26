using Gum.Tests.Shared;
using Gum.Input;
using SkiaHost.TestsCommon;

namespace BrutalGum.Tests;

public class KeyTableCoverageTests
{
    [Fact]
    public void BrutalTable_AccountsForEveryGumKey()
    {
        KeyTableCoverage.AssertEveryKeyAccountedFor(BrutalGlfwInput.GumToGlfw, KeyTableCoverage.MediaImeAndLegacyKeys);
    }

    [Fact]
    public void BrutalTable_MapsEveryKeyToItsEngineKey()
    {
        KeyTablePins.AssertTable(BrutalGlfwInput.GumToGlfw, """
            Back=Backspace Tab Enter Pause CapsLock Escape Space PageUp PageDown End Home Left Up Right Down
            PrintScreen Insert Delete D0=Number0 D1=Number1 D2=Number2 D3=Number3 D4=Number4 D5=Number5 D6=Number6
            D7=Number7 D8=Number8 D9=Number9 A B C D E F G H I J K L M N O P Q R S T U V W X Y Z
            LeftWindows=LeftSuper RightWindows=RightSuper Apps=Menu NumPad0=Kp0 NumPad1=Kp1 NumPad2=Kp2 NumPad3=Kp3
            NumPad4=Kp4 NumPad5=Kp5 NumPad6=Kp6 NumPad7=Kp7 NumPad8=Kp8 NumPad9=Kp9 Multiply=KpMultiply Add=KpAdd
            Subtract=KpSubtract Decimal=KpDecimal Divide=KpDivide F1 F2 F3 F4 F5 F6 F7 F8 F9 F10 F11 F12 NumLock
            Scroll=ScrollLock LeftShift RightShift LeftControl RightControl LeftAlt RightAlt OemSemicolon=Semicolon
            OemPlus=Equal OemComma=Comma OemMinus=Minus OemPeriod=Period OemQuestion=Slash OemTilde=GraveAccent
            OemOpenBrackets=LeftBracket OemPipe=Backslash OemCloseBrackets=RightBracket OemQuotes=Apostrophe
            OemBackslash=Backslash
            """);
    }
}
