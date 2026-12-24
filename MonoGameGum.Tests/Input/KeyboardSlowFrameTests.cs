using Gum.Clipboard;
using Gum.Forms.Controls;
using Microsoft.Xna.Framework.Input;
using Shouldly;
using TextCopy;
using Xunit;

namespace MonoGameGum.Tests.Input;

/// <summary>
/// Keyboard input on Forms controls when several key changes land in one frame, or frames are long:
/// repeat, shortcuts, typing mixed with editing keys, and focus moving partway through.
/// </summary>
public class KeyboardSlowFrameTests : WindowKeyboardTestBase
{
    private readonly IClipboard? _originalClipboard = ClipboardImplementation.InjectedClipboard;

    public override void Dispose()
    {
        ClipboardImplementation.InjectedClipboard = _originalClipboard;
        base.Dispose();
    }

    private sealed class FakeClipboard : IClipboard
    {
        public string Text = "";

        public string? GetText() => Text;

        public Task<string?> GetTextAsync(CancellationToken cancellation = default) => Task.FromResult<string?>(Text);

        public void SetText(string text) => Text = text;

        public Task SetTextAsync(string text, CancellationToken cancellation = default)
        {
            Text = text;
            return Task.CompletedTask;
        }
    }

    private void FrameUnless(bool isOneFrame)
    {
        if (!isOneFrame)
        {
            Frame();
        }
    }

    // A script is keys separated by spaces: a letter or digit, a letter with no key name (ö), a key name, "S+" for Shift, "C+" for Ctrl.
    private void PlayScript(string script, bool isOneFrame)
    {
        foreach (string token in script.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (token[0] > 127)
            {
                Window.Down(Keys.None, token[0]);
                FrameUnless(isOneFrame);
                Window.Up(Keys.None);
                FrameUnless(isOneFrame);
                continue;
            }

            Keys? modifier = token.StartsWith("S+") ? Keys.LeftShift : token.StartsWith("C+") ? Keys.LeftControl : null;
            Keys key = Enum.Parse<Keys>(modifier == null ? token : token.Substring(2), ignoreCase: true);
            List<Action> steps = new List<Action> { () => Window.Down(key), () => Window.Up(key) };
            if (modifier != null)
            {
                steps.Insert(0, () => Window.Down(modifier.Value));
                steps.Add(() => Window.Up(modifier.Value));
            }
            foreach (Action step in steps)
            {
                step();
                FrameUnless(isOneFrame);
            }
        }

        if (isOneFrame)
        {
            Frame(600);
        }
        // Enough frames for every queued change.
        Frames(script.Split(' ').Length * 4 + 2);
    }

    [Theory]
    [InlineData("a Back b", "abcdb")]
    [InlineData("a b Back Back c", "abcdc")]
    [InlineData("Back x Back y", "abcy")]
    [InlineData("Left x", "abcxd")]
    [InlineData("Left Left x Right y", "abxcyd")]
    [InlineData("Home x End y", "xabcdy")]
    [InlineData("Home Delete x Delete", "xcd")]
    [InlineData("Left Back Delete x", "abx")]
    [InlineData("S+a S+b", "abcdAB")]
    [InlineData("S+a Back S+b c", "abcdBc")]
    [InlineData("S+Left x", "abcx")]
    [InlineData("S+Left S+Left Back x", "abx")]
    [InlineData("S+Home x y", "xy")]
    [InlineData("C+a x", "x")]
    [InlineData("C+a Delete x", "x")]
    [InlineData("a C+a b", "b")]
    [InlineData("C+a C+c End x", "abcdx")]
    [InlineData("C+a C+x x", "x")]
    [InlineData("C+Left x", "xabcd")]
    [InlineData("C+Back x", "x")]
    [InlineData("Space a", "abcd a")]
    [InlineData("Escape x", "abcdx")]
    [InlineData("ö Back é", "abcdé")]
    [InlineData("Left ö Delete é", "abcöé")]
    [InlineData("ö C+a é", "é")]
    public void TextBox_ScriptInOneFrame_MatchesTheSameKeysTypedSlowly(string script, string expected)
    {
        ClipboardImplementation.InjectedClipboard = new FakeClipboard();
        TextBox slowlyTyped = FocusedTextBox("abcd");
        PlayScript(script, isOneFrame: false);
        slowlyTyped.Text.ShouldBe(expected);

        TextBox textBox = FocusedTextBox("abcd");
        PlayScript(script, isOneFrame: true);

        textBox.Text.ShouldBe(expected);
        textBox.CaretIndex.ShouldBe(slowlyTyped.CaretIndex);
        textBox.SelectionLength.ShouldBe(slowlyTyped.SelectionLength);
    }

    [Theory]
    [InlineData("Enter x", "ab\ncd\nx")]
    [InlineData("x Enter y", "ab\ncdx\ny")]
    [InlineData("Enter Enter x", "ab\ncd\n\nx")]
    [InlineData("Enter Back x", "ab\ncdx")]
    [InlineData("Up x", "abx\ncd")]
    [InlineData("Up x Down y", "abx\ncdy")]
    [InlineData("Home Back x", "abxcd")]
    public void TextBox_AcceptsReturnScriptInOneFrame_MatchesTheSameKeysTypedSlowly(string script, string expected)
    {
        foreach (bool isOneFrame in new[] { false, true })
        {
            TextBox textBox = FocusedTextBox();
            textBox.AcceptsReturn = true;
            textBox.Text = "ab\ncd";
            textBox.CaretIndex = textBox.Text.Length;

            PlayScript(script, isOneFrame);

            textBox.Text.ShouldBe(expected, $"one frame: {isOneFrame}");
        }
    }

    [Fact]
    public void TextBox_RandomScriptsInOneFrame_MatchTheSameKeysTypedSlowly()
    {
        ClipboardImplementation.InjectedClipboard = new FakeClipboard();
        string[] tokens =
        {
            "a", "b", "ö", "é", "Space", "S+d", "Back", "Back", "Delete", "Left", "Right", "Home", "End",
            "S+Left", "S+Right", "S+Home", "S+End", "C+a", "C+c", "C+Left", "C+Right", "Enter", "Up", "Down",
        };
        Random random = new Random(9705);
        TextBox textBox = FocusedTextBox();
        textBox.AcceptsReturn = true;

        for (int i = 0; i < SweepScale.Cases(150); i++)
        {
            string script = string.Join(' ', Enumerable.Range(0, random.Next(2, 8)).Select(_ => tokens[random.Next(tokens.Length)]));
            (string? Text, int Caret, int Selection)[] results = new (string? Text, int Caret, int Selection)[2];
            for (int pass = 0; pass < 2; pass++)
            {
                textBox.Text = "one two\nthree";
                textBox.SelectionLength = 0;
                textBox.CaretIndex = 5;
                PlayScript(script, isOneFrame: pass == 1);
                results[pass] = (textBox.Text, textBox.CaretIndex, textBox.SelectionLength);
            }

            results[1].ShouldBe(results[0], script);
        }
    }

    [Fact]
    public void TextBox_BackspaceOverlappingTheNextKey_DeletesOnce()
    {
        TextBox textBox = FocusedTextBox("abcd");

        Window.Down(Keys.Back);
        Window.Down(Keys.X);
        Window.Up(Keys.Back);
        Window.Up(Keys.X);
        Frames(6, 600);

        textBox.Text.ShouldBe("abcx", "because Backspace was released, so waiting to play its release is not a held key");
    }

    [Fact]
    public void TextBox_BackspaceHeldAcrossSlowFrames_RepeatsOncePerFrameUntilReleased()
    {
        TextBox textBox = FocusedTextBox("abcdef");

        Window.Down(Keys.Back);
        Frame(600);
        textBox.Text.ShouldBe("abcde");
        Frames(2, 600);
        textBox.Text.ShouldBe("abc");
        Window.Up(Keys.Back);
        Frames(3, 600);

        textBox.Text.ShouldBe("abc");
    }

    [Fact]
    public void TextBox_BackspaceTappedThenHeld_RepeatsWhileHeld()
    {
        TextBox textBox = FocusedTextBox("abcdef");

        Window.Tap(Keys.Back);
        Window.Down(Keys.Back);
        Frames(3);
        textBox.Text.ShouldBe("abcd");
        Frames(2, 600);

        textBox.Text.ShouldBe("ab");
    }

    [Fact]
    public void TextBox_CopyInOneFrame_CopiesTheSelection()
    {
        FakeClipboard clipboard = new FakeClipboard();
        ClipboardImplementation.InjectedClipboard = clipboard;
        TextBox textBox = FocusedTextBox("abcd");

        Window.Chord(Keys.LeftControl, Keys.A, Keys.C);
        Window.Tap(Keys.Back);
        Frame(600);
        Frames(10);

        clipboard.Text.ShouldBe("abcd");
        textBox.Text.ShouldBe("");
    }

    [Fact]
    public void TextBox_MaxLengthReached_BackspaceMakesRoomForTheNextLetter()
    {
        TextBox textBox = FocusedTextBox("abcd");
        textBox.MaxLength = 4;

        Window.Tap(Keys.X, Keys.Back, Keys.Y);
        Frame(600);
        Frames(8);

        textBox.Text.ShouldBe("abcy");
    }

    [Fact]
    public void PasswordBox_BackspaceBetweenLettersInOneFrame_DeletesTheLetterBeforeIt()
    {
        PasswordBox passwordBox = new PasswordBox();
        passwordBox.AddToRoot();
        passwordBox.IsFocused = true;

        Window.Tap(Keys.A, Keys.Back, Keys.B);
        Frame(600);
        Frames(8);

        passwordBox.Password.ShouldBe("b");
    }

    [Fact]
    public void TextBox_TabBetweenLettersInOneFrame_TypesInBothTextBoxes()
    {
        TextBox first = FocusedTextBox();
        TextBox second = new TextBox();
        second.Y = 100;
        second.AddToRoot();
        second.Text = "";

        Window.Tap(Keys.A, Keys.Tab, Keys.B, Keys.Back, Keys.C);
        Frame(600);
        Frames(12);

        first.Text.ShouldBe("a");
        second.Text.ShouldBe("c");
        second.IsFocused.ShouldBeTrue();
    }

    [Fact]
    public void TextBox_ShiftTabBetweenLettersInOneFrame_TypesInThePreviousTextBox()
    {
        TextBox first = new TextBox();
        first.AddToRoot();
        first.Text = "";
        TextBox second = FocusedTextBox();
        second.Y = 100;

        Window.Tap(Keys.A);
        Window.Chord(Keys.LeftShift, Keys.Tab);
        Window.Tap(Keys.B);
        Frame(600);
        Frames(12);

        second.Text.ShouldBe("a");
        first.Text.ShouldBe("b");
    }

    [Fact]
    public void Button_TabTabEnterInOneFrame_ClicksOnlyTheThirdButton()
    {
        int[] clicks = new int[3];
        List<Button> buttons = new List<Button>();
        for (int i = 0; i < 3; i++)
        {
            int index = i;
            Button button = new Button();
            button.Y = i * 50;
            button.AddToRoot();
            button.Click += (_, _) => clicks[index]++;
            buttons.Add(button);
        }
        buttons[0].IsFocused = true;

        Window.Tap(Keys.Tab, Keys.Tab, Keys.Enter);
        Frame(600);
        Frames(8);

        clicks.ShouldBe(new[] { 0, 0, 1 });
    }

    [Fact]
    public void Button_ThreeEntersInOneFrame_ClicksThreeTimes()
    {
        Button button = new Button();
        button.AddToRoot();
        int clicks = 0;
        int keyDowns = 0;
        button.Click += (_, _) => clicks++;
        button.KeyDown += (_, _) => keyDowns++;
        button.IsFocused = true;

        Window.Tap(Keys.Enter, Keys.Enter, Keys.Enter);
        Frame(600);
        Frames(8);

        clicks.ShouldBe(3);
        keyDowns.ShouldBe(3);
    }

    [Fact]
    public void Button_RemovedByItsClick_LaterKeysReachNothing()
    {
        Button button = new Button();
        button.AddToRoot();
        int clicks = 0;
        button.Click += (_, _) =>
        {
            clicks++;
            button.RemoveFromRoot();
            button.IsFocused = false;
        };
        button.IsFocused = true;

        Window.Tap(Keys.Enter, Keys.Enter);
        Frame(600);
        Frames(6);

        clicks.ShouldBe(1);
    }

    [Fact]
    public void CheckBox_TwoEntersInOneFrame_EndsWhereItStarted()
    {
        CheckBox checkBox = new CheckBox();
        checkBox.AddToRoot();
        List<bool?> values = new List<bool?>();
        checkBox.Checked += (_, _) => values.Add(true);
        checkBox.Unchecked += (_, _) => values.Add(false);
        checkBox.IsFocused = true;

        Window.Tap(Keys.Enter, Keys.Enter);
        Frame(600);
        Frames(6);

        values.ShouldBe(new bool?[] { true, false });
    }

    [Fact]
    public void Slider_ThreeRightTapsInOneFrame_MovesThreeSteps()
    {
        Slider slider = new Slider();
        slider.AddToRoot();
        slider.Minimum = 0;
        slider.Maximum = 100;
        slider.SmallChange = 5;
        slider.Value = 50;
        slider.IsFocused = true;

        Window.Tap(Keys.Right, Keys.Right, Keys.Right, Keys.Left);
        Frame(600);
        Frames(10);

        slider.Value.ShouldBe(60);
    }

    [Fact]
    public void ListBox_DownTapsInOneFrame_MoveOneItemEach()
    {
        ListBox listBox = new ListBox();
        listBox.AddToRoot();
        for (int i = 0; i < 6; i++)
        {
            listBox.Items.Add("Item " + i);
        }
        listBox.SelectedIndex = 0;
        listBox.IsFocused = true;
        Window.Tap(Keys.Enter);
        Frames(4);

        Window.Tap(Keys.Down, Keys.Down, Keys.Down, Keys.Up);
        Frame(600);
        Frames(10);

        listBox.SelectedIndex.ShouldBe(2);
    }

    [Theory]
    [InlineData(Keys.Enter, 2)]
    [InlineData(Keys.Escape, 2)]
    public void ComboBox_OpenMoveAndCloseInOneFrame_MatchesTheSameKeysTypedSlowly(Keys closingKey, int expectedIndex)
    {
        foreach (bool isOneFrame in new[] { false, true })
        {
            ComboBox comboBox = new ComboBox();
            comboBox.AddToRoot();
            for (int i = 0; i < 5; i++)
            {
                comboBox.Items.Add("Item " + i);
            }
            comboBox.SelectedIndex = 0;
            comboBox.IsFocused = true;
            Frame();

            PlayScript("Enter Down Down " + closingKey, isOneFrame);

            comboBox.IsDropDownOpen.ShouldBeFalse($"one frame: {isOneFrame}");
            comboBox.SelectedIndex.ShouldBe(expectedIndex, $"one frame: {isOneFrame}");
        }
    }

    [Fact]
    public void Keyboard_TapsInOneFrame_PushDownReleaseAndTypedAgree()
    {
        int pushes = 0;
        int releases = 0;
        int typed = 0;

        Window.Tap(Keys.Up, Keys.Up, Keys.Up);
        for (int i = 0; i < 10; i++)
        {
            Frame(i == 0 ? 600 : 16);
            bool isPushed = Keyboard.KeyPushed(Keys.Up);
            pushes += isPushed ? 1 : 0;
            releases += Keyboard.KeyReleased(Keys.Up) ? 1 : 0;
            typed += Keyboard.KeyTyped(Keys.Up) ? 1 : 0;
            Keyboard.KeyDown(Keys.Up).ShouldBe(isPushed);
        }

        pushes.ShouldBe(3);
        releases.ShouldBe(3);
        typed.ShouldBe(3);
        Keyboard.KeyboardStateProcessor.AnyKeyPushed().ShouldBeFalse();
    }

    [Fact]
    public void Keyboard_ShortcutInOneFrame_ReportsTheModifierDownWhenTheKeyIsPushed()
    {
        List<bool> isCtrlDownOnPush = new List<bool>();

        Window.Chord(Keys.LeftControl, Keys.S);
        Window.Tap(Keys.S);
        for (int i = 0; i < 8; i++)
        {
            Frame(i == 0 ? 600 : 16);
            if (Keyboard.KeyPushed(Keys.S))
            {
                isCtrlDownOnPush.Add(Keyboard.IsCtrlDown);
            }
        }

        isCtrlDownOnPush.ShouldBe(new[] { true, false });
    }

    [Fact]
    public void Keyboard_KeyHeldWhileOthersAreTapped_StaysDown()
    {
        Window.Down(Keys.W);
        Frame();

        Window.Tap(Keys.Up, Keys.Left);
        for (int i = 0; i < 6; i++)
        {
            Frame();
            Keyboard.KeyDown(Keys.W).ShouldBeTrue();
            Keyboard.KeyPushed(Keys.W).ShouldBeFalse();
        }
        Window.Up(Keys.W);
        Frame();

        Keyboard.KeyReleased(Keys.W).ShouldBeTrue();
    }
}
