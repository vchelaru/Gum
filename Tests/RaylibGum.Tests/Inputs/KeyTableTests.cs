using Gum.Input;
using Gum.Tests.Shared;
using Raylib_cs;
using System;
using System.Collections.Generic;
using System.Linq;
using GumKeys = Gum.Forms.Input.Keys;

namespace RaylibGum.Tests.Inputs;

public class KeyTableTests : BaseTestClass
{
    [Fact]
    public void RaylibTable_MapsEveryKeyToItsEngineKey()
    {
        KeyTablePins.AssertTable(TableReader.Read(), """
            Back=Backspace Tab Enter Pause CapsLock Escape Space PageUp PageDown End Home Left Up Right Down
            PrintScreen Insert Delete D0=Zero D1=One D2=Two D3=Three D4=Four D5=Five D6=Six D7=Seven D8=Eight
            D9=Nine A B C D E F G H I J K L M N O P Q R S T U V W X Y Z LeftWindows=LeftSuper
            RightWindows=RightSuper Apps=KeyboardMenu NumPad0=Kp0 NumPad1=Kp1 NumPad2=Kp2 NumPad3=Kp3 NumPad4=Kp4
            NumPad5=Kp5 NumPad6=Kp6 NumPad7=Kp7 NumPad8=Kp8 NumPad9=Kp9 Multiply=KpMultiply Add=KpAdd
            Subtract=KpSubtract Decimal=KpDecimal Divide=KpDivide F1 F2 F3 F4 F5 F6 F7 F8 F9 F10 F11 F12 NumLock
            Scroll=ScrollLock LeftShift RightShift LeftControl RightControl LeftAlt RightAlt VolumeDown VolumeUp
            OemSemicolon=Semicolon OemPlus=Equal OemComma=Comma OemMinus=Minus OemPeriod=Period OemQuestion=Slash
            OemTilde=Grave OemOpenBrackets=LeftBracket OemPipe=Backslash OemCloseBrackets=RightBracket
            OemQuotes=Apostrophe OemBackslash=Backslash
            """);
    }

    private sealed class TableReader : Keyboard
    {
        public static Dictionary<GumKeys, KeyboardKey> Read() => Enum.GetValues<GumKeys>().Distinct()
            .Where(key => ToRaylibKey(key) != null)
            .ToDictionary(key => key, key => ToRaylibKey(key)!.Value);
    }
}
