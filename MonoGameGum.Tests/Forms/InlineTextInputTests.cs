using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Input;
using Gum.Wireframe;
using Moq;
using RenderingLibrary;
using Shouldly;
using System.Collections.Generic;
using System.Numerics;
using System.Text.RegularExpressions;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// Typing through the platform's invisible text field (#9991), driven with a fake field. The browser's own part
/// (focus inside the tap, composition, selection events) needs a browser.
/// </summary>
public class InlineTextInputTests : BaseTestClass
{
    private readonly List<FakeField> _fields = new List<FakeField>();
    private readonly InlineTextInput _input;
    private readonly IGumService? _originalService;

    public InlineTextInputTests()
    {
        _originalService = IGumService.Default;
        InlineTextInput? input = null;
        input = new InlineTextInput((_, state) =>
        {
            // A browser reports that the focused field lost focus while the next one opens.
            if (_fields.Count > 0)
            {
                input!.HandleFieldLostFocus(_fields[^1]);
            }
            FakeField field = new FakeField { State = state };
            _fields.Add(field);
            return field;
        });
        _input = input;
        Mock<IGumService> service = new Mock<IGumService>();
        service.Setup(s => s.NativeTextInput).Returns(_input);
        IGumService.Default = service.Object;
    }

    public override void Dispose()
    {
        InteractiveGue.CurrentInputReceiver = null;
        IGumService.Default = _originalService!;
        base.Dispose();
    }

    [Fact]
    public void Composing_ShouldKeepTheField_WhileTheTextBoxTakesTheWord()
    {
        TextBox textBox = Open(new TextBox());
        FakeField field = _fields[0];
        field.IsComposing = true;

        foreach (string text in new[] { "に", "にほ", "にほん", "日本" })
        {
            Type(field, textBox, text);
            textBox.Text.ShouldBe(text);
        }
        // The game moves the caret, which does not change the word.
        textBox.CaretIndex = 0;
        _input.CopyToField(textBox);

        field.WriteCount.ShouldBe(0, "writing would cut the composition short");
    }

    [Fact]
    public void Composing_ShouldNotBringBackText_TheGameReplaced()
    {
        TextBox textBox = Open(new TextBox());
        FakeField field = _fields[0];
        field.IsComposing = true;
        Type(field, textBox, "cat");

        textBox.Text = "";
        _input.CopyToField(textBox);
        field.State.Text.ShouldBe("");
        Type(field, textBox, "d");
        textBox.Text.ShouldBe("d");

        // The same, with the letter typed before the field got the game's text.
        textBox.Text = "";
        Type(field, textBox, "de");
        textBox.Text.ShouldBe("e");
        field.State.Text.ShouldBe("e");
    }

    [Fact]
    public void Composing_ShouldTakeOutOfTheField_WhatMaxLengthCut()
    {
        TextBox textBox = Open(new TextBox { MaxLength = 3 });
        FakeField field = _fields[0];
        field.IsComposing = true;

        Type(field, textBox, "abcde");
        textBox.Text.ShouldBe("abc");
        field.State.Text.ShouldBe("abc");

        Type(field, textBox, field.State.Text.Substring(0, 2));
        textBox.Text.ShouldBe("ab");
    }

    [Fact]
    public void Composing_ShouldTakeOutOfTheField_WhatPreviewTextInputRejected()
    {
        TextBox textBox = Open(new TextBox());
        textBox.PreviewTextInput += (_, args) => args.Handled = !Regex.IsMatch(args.Text, "^[0-9]+$");
        FakeField field = _fields[0];
        field.IsComposing = true;

        Type(field, textBox, field.State.Text + "a");
        Type(field, textBox, field.State.Text + "5");

        textBox.Text.ShouldBe("5");
        field.State.Text.ShouldBe("5");
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void Disabling_ShouldStopTyping(bool isPassword, bool disablesParent)
    {
        TextBoxBase control = isPassword ? new PasswordBox() : new TextBox();
        StackPanel panel = new StackPanel();
        panel.AddChild(control);
        _input.Open(control);
        control.IsFocused = true;
        FakeField field = _fields[0];
        Type(field, control, "ab");

        if (disablesParent)
        {
            // The control keeps focus.
            panel.IsEnabled = false;
        }
        else
        {
            control.IsEnabled = false;
        }
        Type(field, control, "abc");

        (control is PasswordBox passwordBox ? passwordBox.Password : ((TextBox)control).Text).ShouldBe("ab");
        field.IsRemoved.ShouldBeTrue();
    }

    [Fact]
    public void Emoji_ShouldBeTypedAndDeletedWhole()
    {
        TextBox textBox = Open(new TextBox { MaxLength = 3 });
        FakeField field = _fields[0];

        Type(field, textBox, "a😀");
        textBox.Text.ShouldBe("a😀");
        textBox.CaretIndex.ShouldBe(3);

        Type(field, textBox, "a");
        textBox.Text.ShouldBe("a");

        // The second half would not fit.
        Type(field, textBox, "ab😀");
        textBox.Text.ShouldBe("ab");
        field.State.Text.ShouldBe("ab");
    }

    [Fact]
    public void GetPointerBounds_ShouldUndoTheCursorTransforms()
    {
        ContainerRuntime visual = new ContainerRuntime { X = 30, Y = 40, Width = 100, Height = 20 };
        visual.HitTestTransformMatrix = Matrix3x2.CreateScale(0.5f);
        // The UI is drawn at twice its size, 10 pixels from the left.
        Matrix3x2 cursorTransform = Matrix3x2.CreateTranslation(-10, 0);

        (float left, float top, float width, float height) =
            InlineTextInput.GetPointerBounds(visual, new Camera(), cursorTransform);

        left.ShouldBe(70);
        top.ShouldBe(80);
        width.ShouldBe(200);
        height.ShouldBe(40);
    }

    [Fact]
    public void HandleLostFocus_ShouldOpenAFieldForTheNextTextBox_AndCloseForAnythingElse()
    {
        TextBox first = Open(new TextBox());
        TextBox second = new TextBox { Text = "second" };

        second.IsFocused = true;
        _fields.Count.ShouldBe(2);
        _fields[0].IsRemoved.ShouldBeTrue();
        _fields[1].State.Text.ShouldBe("second");

        second.IsFocused = false;
        _fields[1].IsRemoved.ShouldBeTrue();
        first.IsFocused.ShouldBeFalse();
    }

    [Fact]
    public void LineBreaks_ShouldStayAsTheGameSetThem_WhenTheFieldEditsAroundThem()
    {
        TextBox textBox = Open(new TextBox { AcceptsReturn = true, Text = "one\r\ntwo\r\nsix" });
        FakeField field = _fields[0];
        field.State.Text.ShouldBe("one\ntwo\nsix");

        // The caret goes after "tw", then "X" is typed there.
        field.State = new InlineTextState("one\ntwo\nsix", 6, 6, IsBackward: false);
        Sync(field, textBox);
        textBox.Text.ShouldBe("one\r\ntwo\r\nsix");
        textBox.CaretIndex.ShouldBe(7);
        field.State = new InlineTextState("one\ntwXo\nsix", 7, 7, IsBackward: false);
        Sync(field, textBox);

        textBox.Text.ShouldBe("one\r\ntwXo\r\nsix");
        textBox.CaretIndex.ShouldBe(8);
        field.State.ShouldBe(new InlineTextState("one\ntwXo\nsix", 7, 7, IsBackward: false));
    }

    [Fact]
    public void Open_ShouldKeepTyping_WhenTheSameControlIsTappedAgain()
    {
        TextBox textBox = Open(new TextBox());
        _input.Open(textBox);

        Type(_fields[1], textBox, "hi");

        textBox.Text.ShouldBe("hi");
        textBox.CaretIndex.ShouldBe(2);
    }

    [Fact]
    public void PreviewTextInput_ShouldReject_WhatTheFieldTyped()
    {
        TextBox textBox = Open(new TextBox { Text = "ab" });
        string? previewed = null;
        textBox.PreviewTextInput += (_, args) =>
        {
            previewed = args.Text;
            args.Handled = true;
        };

        Type(_fields[0], textBox, "ab1");

        previewed.ShouldBe("1");
        textBox.Text.ShouldBe("ab");
        _fields[0].State.Text.ShouldBe("ab");
    }

    [Fact]
    public void Typing_ShouldKeepTheCaretInFrontOfTheSameText_WhenTheGameFiltersDigitsOut()
    {
        TextBox textBox = Open(new TextBox { Text = "ABCD" });
        textBox.TextChanged += (_, _) => textBox.Text = Regex.Replace(textBox.Text ?? "", "[0-9]", "");

        _fields[0].State = new InlineTextState("ABx9yCD", 5, 5, IsBackward: false);
        Sync(_fields[0], textBox);

        textBox.Text.ShouldBe("ABxyCD");
        textBox.CaretIndex.ShouldBe(4);
        _fields[0].State.ShouldBe(new InlineTextState("ABxyCD", 4, 4, IsBackward: false));
    }

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(60, 0, false)]
    [InlineData(0, 60, false)]
    public void TouchTap_ShouldOpenAField_AndADragShouldNot(int moveX, int moveY, bool shouldOpen)
    {
        TextBox textBox = new TextBox { X = 20, Y = 20, Width = 200, Height = 200 };
        ShowOnScreen(textBox);
        Cursor cursor = new Cursor(null);
        BrowserTextTap tap = new BrowserTextTap(_input);

        tap.HandleTouchDown(cursor, 50, 50);
        tap.HandleTouchUp(cursor, 50 + moveX, 50 + moveY);

        _fields.Count.ShouldBe(shouldOpen ? 1 : 0);
        textBox.IsFocused.ShouldBe(shouldOpen);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TouchTap_ShouldNotOpenAField_WhenReadOnlyOrTurnedOff(bool isReadOnly)
    {
        TextBox textBox = new TextBox { X = 20, Y = 20, Width = 200, Height = 200 };
        textBox.IsReadOnly = isReadOnly;
        if (!isReadOnly)
        {
            textBox.ShowNativeKeyboardOnFocus = false;
        }
        ShowOnScreen(textBox);
        Cursor cursor = new Cursor(null);
        BrowserTextTap tap = new BrowserTextTap(_input);

        tap.HandleTouchDown(cursor, 50, 50);
        tap.HandleTouchUp(cursor, 50, 50);

        _fields.ShouldBeEmpty();
    }

    // The tap looks for the control in what the last update showed.
    private static void ShowOnScreen(TextBox textBox)
    {
        GraphicalUiElement root = Gum.GumService.Default.Root;
        root.AddChild(textBox.Visual);
        Gum.Forms.FormsUtilities.Update(null, new Microsoft.Xna.Framework.GameTime(), root);
    }

    private TextBox Open(TextBox textBox)
    {
        _input.Open(textBox);
        textBox.IsFocused = true;
        return textBox;
    }

    private void Type(FakeField field, TextBoxBase textBox, string text)
    {
        field.State = new InlineTextState(text, text.Length, text.Length, IsBackward: false);
        Sync(field, textBox);
    }

    // One frame after the player changed the field.
    private void Sync(FakeField field, TextBoxBase textBox)
    {
        field.IsChanged = true;
        _input.CopyToControl(textBox);
        _input.CopyToField(textBox);
    }

    private sealed class FakeField : IInlineTextField
    {
        public InlineTextState State { get; set; }
        public bool IsChanged { get; set; }
        public bool IsRemoved { get; private set; }
        public bool IsComposing { get; set; }
        public int WriteCount { get; private set; }

        public InlineTextState? ReadChange()
        {
            InlineTextState? change = IsChanged ? State : null;
            IsChanged = false;
            return change;
        }

        public void Write(InlineTextState state)
        {
            State = state;
            WriteCount++;
        }

        public void PlaceOver(GraphicalUiElement visual) { }
        public void Remove() => IsRemoved = true;
    }
}
