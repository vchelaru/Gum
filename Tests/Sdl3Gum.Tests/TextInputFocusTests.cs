using Gum;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Input;
using Gum.Wireframe;
using Moq;
using Shouldly;
using SkiaHostTests;

namespace Sdl3Gum.Tests;

/// <summary>
/// SDL's text input runs only while a text control has focus, because it also opens the on-screen keyboard. The rules
/// shared with FNA are in MonoGameGum.Tests' KeyboardTextInputFocusTests.
/// </summary>
public class TextInputFocusTests : SkiaHostTestBase
{
    private readonly IInputReceiverKeyboard? _originalKeyboard = FormsUtilities.Keyboard;
    private readonly List<string> _calls = new List<string>();
    private readonly Keyboard _keyboard = new Keyboard();
    private readonly TextBox _textBox = new TextBox();

    public TextInputFocusTests()
    {
        _keyboard.StartableTextInput = new SharedTextInput(
            () => _calls.Add("start"), () => _calls.Add("stop"), isActive: () => false);
        FormsUtilities.SetKeyboard(_keyboard);
        _textBox.AddToRoot();
    }

    protected override void ResetInput()
    {
        InteractiveGue.CurrentInputReceiver = null;
        FormsUtilities.SetKeyboard(_originalKeyboard!);
    }

    [Fact]
    public void TextInput_RunsOnlyWhileTextControlHasFocus()
    {
        _calls.ShouldBeEmpty("because no text control has focus yet");

        _textBox.IsFocused = true;
        _calls.ShouldBe(new[] { "start" });

        // Moving to another text control keeps it on.
        PasswordBox passwordBox = new PasswordBox();
        passwordBox.AddToRoot();
        passwordBox.IsFocused = true;
        _calls.ShouldBe(new[] { "start" });

        passwordBox.IsFocused = false;
        _calls.ShouldBe(new[] { "start", "stop" });
    }

    [Fact]
    public void SetKeyboard_WhileTextControlIsFocused_MovesTextInputToTheInstalledKeyboard()
    {
        _textBox.IsFocused = true;

        FormsUtilities.SetKeyboard(new Mock<IInputReceiverKeyboard>().Object);
        _calls.ShouldBe(new[] { "start", "stop" });

        FormsUtilities.SetKeyboard(_keyboard);
        _calls.ShouldBe(new[] { "start", "stop", "start" });
    }

    [Fact]
    public void Dispose_WhileTextControlIsFocused_StopsTextInputForGood()
    {
        _textBox.IsFocused = true;

        // What GumService.Uninitialize does to the keyboard it created.
        _keyboard.Dispose();
        ((IInputReceiverKeyboard)_keyboard).ShowKeyboard();

        _calls.ShouldBe(new[] { "start", "stop" });
    }

    [Fact]
    public void ClickOutside_ClearsFocusOfATextBoxOnly()
    {
        Cursor cursor = new Cursor();
        ICursor originalCursor = FormsUtilities.Cursor!;
        FormsUtilities.SetCursor(cursor);
        try
        {
            CheckBox checkBox = new CheckBox { Y = 100 };
            checkBox.AddToRoot();

            ClickOutside(checkBox, cursor, 1);
            checkBox.IsFocused.ShouldBeTrue();

            ClickOutside(_textBox, cursor, 2);
            _textBox.IsFocused.ShouldBeFalse();
        }
        finally
        {
            FormsUtilities.SetCursor(originalCursor);
        }
    }

    private static void ClickOutside(FrameworkElement control, Cursor cursor, double time)
    {
        control.IsFocused = true;
        GumService.Default.Update(time);
        cursor.HandleSdlEvent(SdlEvents.Button(1, true, 600, 500));
        GumService.Default.Update(time + 0.016);
        cursor.HandleSdlEvent(SdlEvents.Button(1, false, 600, 500));
        GumService.Default.Update(time + 0.032);
    }
}
