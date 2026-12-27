using Gum.Forms.Controls;
using Gum.Input;
using Gum.Wireframe;
using Moq;
using RenderingLibrary;
using Shouldly;
using System.Collections.Generic;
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
    public void CopyToField_ShouldWriteBackWhatMaxLengthCut_AfterCompositionEnds()
    {
        TextBox textBox = Open(new TextBox { MaxLength = 3 });
        FakeField field = _fields[0];
        field.IsComposing = true;
        Type(field, textBox, "abcde");

        textBox.Text.ShouldBe("abc");
        field.State.Text.ShouldBe("abcde", "writing would cancel the composition");

        field.IsComposing = false;
        _input.CopyToField(textBox);
        field.State.Text.ShouldBe("abc");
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

    private TextBox Open(TextBox textBox)
    {
        _input.Open(textBox);
        textBox.IsFocused = true;
        return textBox;
    }

    private void Type(FakeField field, TextBox textBox, string text)
    {
        field.State = new InlineTextState(text, text.Length, text.Length, IsBackward: false);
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

        public InlineTextState? ReadChange()
        {
            InlineTextState? change = IsChanged ? State : null;
            IsChanged = false;
            return change;
        }

        public void Write(InlineTextState state) => State = state;
        public void PlaceOver(GraphicalUiElement visual) { }
        public void Remove() => IsRemoved = true;
    }
}
