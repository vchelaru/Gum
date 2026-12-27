using Gum.Clipboard;
using Gum.Forms.Controls;
using Microsoft.Xna.Framework.Input;
using MonoGameGum.Tests.Input;
using Moq;
using RenderingLibrary;
using Shouldly;
using TextCopy;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// Cut removes the text only once it is on the clipboard (#9978). A browser's or an injected clipboard
/// answers later and may refuse, and the player can keep editing until it does.
/// </summary>
public class TextBoxCutTests : WindowKeyboardTestBase
{
    private readonly IClipboard? _originalClipboard = ClipboardImplementation.InjectedClipboard;
    private readonly IGumService? _originalService = IGumService.Default;
    private readonly HeldClipboard _clipboard = new HeldClipboard();

    public TextBoxCutTests()
    {
        ClipboardImplementation.InjectedClipboard = _clipboard;
    }

    public override void Dispose()
    {
        ClipboardImplementation.InjectedClipboard = _originalClipboard;
        IGumService.Default = _originalService;
        base.Dispose();
    }

    /// <summary>A clipboard whose writes finish when the test says so.</summary>
    private sealed class HeldClipboard : IClipboard
    {
        private readonly List<TaskCompletionSource> _writes = new List<TaskCompletionSource>();

        public Task SetTextAsync(string text, CancellationToken cancellation = default)
        {
            TaskCompletionSource write = new TaskCompletionSource();
            _writes.Add(write);
            return write.Task;
        }

        // From another thread, as an injected clipboard on desktop does.
        public Task FinishWritesAsync(bool succeed) => Task.Run(() =>
        {
            foreach (TaskCompletionSource write in _writes)
            {
                if (succeed)
                {
                    write.SetResult();
                }
                else
                {
                    write.SetException(new InvalidOperationException("Refused"));
                }
            }
        });

        public Task<string?> GetTextAsync(CancellationToken cancellation = default) => throw new NotSupportedException();

        public string? GetText() => throw new NotSupportedException();

        public void SetText(string text) => throw new NotSupportedException();
    }

    private TextBox CutPart(string text, int start, int length)
    {
        TextBox textBox = FocusedTextBox(text);
        textBox.CaretIndex = start + length;
        textBox.SelectionStart = start;
        textBox.SelectionLength = length;
        textBox.HandleKeyDown(Gum.Forms.Input.Keys.X, false, false, true);
        textBox.Text.ShouldBe(text, "because the text is not on the clipboard yet");
        return textBox;
    }

    [Fact]
    public async Task Cut_WriteRefused_KeepsTheTextAndTheSelection()
    {
        TextBox textBox = CutPart("hello", 0, 5);

        await _clipboard.FinishWritesAsync(succeed: false);
        Frame();

        textBox.Text.ShouldBe("hello");
        textBox.SelectionLength.ShouldBe(5);
    }

    [Fact]
    public void Cut_ServiceHasNoClipboard_KeepsTheText()
    {
        Mock<IGumService> service = new Mock<IGumService>();
        TextBox textBox = FocusedTextBox("hello");
        textBox.SelectAll();
        IGumService.Default = service.Object;

        textBox.HandleKeyDown(Gum.Forms.Input.Keys.X, false, false, true);

        textBox.Text.ShouldBe("hello");
    }

    [Fact]
    public void Cut_ClipboardThatDoesNotReport_RemovesTheTextAtOnce()
    {
        Mock<IGumClipboard> clipboard = new Mock<IGumClipboard>();
        Mock<IGumService> service = new Mock<IGumService>();
        service.SetupGet(item => item.Clipboard).Returns(clipboard.Object);
        TextBox textBox = FocusedTextBox("hello");
        textBox.SelectAll();
        IGumService.Default = service.Object;

        textBox.HandleKeyDown(Gum.Forms.Input.Keys.X, false, false, true);

        clipboard.Verify(item => item.SetText("hello"), Times.Once);
        textBox.Text.ShouldBe("");
    }

    [Fact]
    public async Task Cut_WriteSucceedsLater_RemovesTheTextOnTheNextUpdate()
    {
        TextBox textBox = CutPart("one two", 3, 4);
        int uiChanges = 0;
        textBox.TextChangedByUi += (_, _) => uiChanges++;

        await _clipboard.FinishWritesAsync(succeed: true);
        textBox.Text.ShouldBe("one two", "because the game loop has not run yet");
        Frame();

        textBox.Text.ShouldBe("one");
        textBox.CaretIndex.ShouldBe(3);
        textBox.SelectionLength.ShouldBe(0);
        uiChanges.ShouldBe(1);
    }

    [Fact]
    public async Task Cut_TextTypedElsewhereBeforeTheWriteFinishes_RemovesNothing()
    {
        TextBox textBox = CutPart("one two", 0, 3);
        textBox.SelectionLength = 0;
        textBox.CaretIndex = 0;
        textBox.HandleCharEntered('x');

        await _clipboard.FinishWritesAsync(succeed: true);
        Frame();

        textBox.Text.ShouldBe("xone two");
    }

    // What Ctrl+X, Ctrl+V does when the paste arrives first: the text is equal, but it is the pasted one.
    [Fact]
    public async Task Cut_SelectionReplacedWithTheSameTextBeforeTheWriteFinishes_RemovesNothing()
    {
        TextBox textBox = CutPart("a", 0, 1);
        textBox.HandleCharEntered('a');

        await _clipboard.FinishWritesAsync(succeed: true);
        Frame();

        textBox.Text.ShouldBe("a");
    }

    // "one two three", cutting "two " (4 to 8): selection start, length and caret when the write
    // finishes, then what they become.
    [Theory]
    [InlineData(0, 0, 13, 0, 0, 9)]     // caret after the cut text moves with the text behind it
    [InlineData(0, 0, 2, 0, 0, 2)]      // caret before it stays
    [InlineData(0, 0, 6, 0, 0, 4)]      // caret inside it goes to where it was
    [InlineData(8, 5, 13, 4, 5, 9)]     // another selection stays on the same text
    [InlineData(0, 13, 13, 0, 9, 9)]    // a larger selection loses only the cut text
    public async Task Cut_SelectionMovedBeforeTheWriteFinishes_RemovesOnlyTheCutText(
        int start, int length, int caret, int expectedStart, int expectedLength, int expectedCaret)
    {
        TextBox textBox = CutPart("one two three", 4, 4);
        textBox.SelectionLength = 0;
        textBox.CaretIndex = caret;
        textBox.SelectionStart = start;
        textBox.SelectionLength = length;

        await _clipboard.FinishWritesAsync(succeed: true);
        Frame();

        textBox.Text.ShouldBe("one three");
        textBox.CaretIndex.ShouldBe(expectedCaret);
        textBox.SelectionLength.ShouldBe(expectedLength);
        if (expectedLength > 0)
        {
            textBox.SelectionStart.ShouldBe(expectedStart);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cut_FocusLostOrControlRemovedBeforeTheWriteFinishes_StillRemovesTheCutText(bool isRemoved)
    {
        TextBox textBox = CutPart("one two", 3, 4);
        textBox.IsFocused = false;
        if (isRemoved)
        {
            textBox.RemoveFromRoot();
        }
        Frame();
        textBox.Text.ShouldBe("one two");

        await _clipboard.FinishWritesAsync(succeed: true);
        Frame();

        textBox.Text.ShouldBe("one");
    }

    [Fact]
    public async Task Cut_PressedTwiceBeforeTheWriteFinishes_RemovesTheTextOnce()
    {
        TextBox textBox = CutPart("abab", 0, 2);
        textBox.HandleKeyDown(Gum.Forms.Input.Keys.X, false, false, true);

        await _clipboard.FinishWritesAsync(succeed: true);
        Frame();

        textBox.Text.ShouldBe("ab");
    }
}
