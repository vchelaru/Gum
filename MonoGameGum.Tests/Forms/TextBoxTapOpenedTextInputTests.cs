using Gum.Forms.Controls;
using Gum.Threading;
using Gum.Wireframe;
using Moq;
using RenderingLibrary;
using Shouldly;
using System;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// When a text control opens the text box web builds show over the game (<see cref="ITapOpenedTextInput"/>,
/// #9980), and what it does with the result.
/// </summary>
public class TextBoxTapOpenedTextInputTests : BaseTestClass
{
    private readonly Mock<ITapOpenedTextInput> _input = new Mock<ITapOpenedTextInput>();
    private readonly Mock<ICursor> _cursor = new Mock<ICursor>();
    private readonly DeferredActionQueue _deferredQueue = new DeferredActionQueue();
    private readonly TaskCompletionSource<string?> _result = new TaskCompletionSource<string?>();
    private readonly IGumService? _originalService = IGumService.Default;
    private readonly ICursor? _originalCursor = FrameworkElement.MainCursor;

    public TextBoxTapOpenedTextInputTests()
    {
        _input.Setup(i => i.ShowAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<bool>(), It.IsAny<bool>())).Returns(_result.Task);
        Mock<IGumService> service = new Mock<IGumService>();
        service.Setup(s => s.NativeTextInput).Returns(_input.Object);
        service.Setup(s => s.DeferredQueue).Returns(_deferredQueue);
        IGumService.Default = service.Object;
        FrameworkElement.MainCursor = _cursor.Object;
    }

    public override void Dispose()
    {
        InteractiveGue.CurrentInputReceiver = null;
        IGumService.Default = _originalService!;
        FrameworkElement.MainCursor = _originalCursor!;
        base.Dispose();
    }

    [Fact]
    public async Task Accept_ShouldApplyText_TruncatedToMaxLength()
    {
        TextBox textBox = new TextBox { Text = "old", MaxLength = 5 };
        Click(textBox, InputDevice.TouchScreen);

        await CloseWithAsync("new text", hasArrived: () => textBox.Text != "old");

        textBox.Text.ShouldBe("new t");
    }

    [Fact]
    public async Task Accept_ShouldPutCaretAtEnd()
    {
        TextBox textBox = new TextBox();
        Click(textBox, InputDevice.TouchScreen);

        await CloseWithAsync("hello", hasArrived: () => textBox.Text == "hello");

        textBox.CaretIndex.ShouldBe(5);
    }

    [Fact]
    public async Task Accept_ShouldPutCaretAtEnd_InPasswordBox()
    {
        PasswordBox passwordBox = new PasswordBox();
        Click(passwordBox, InputDevice.TouchScreen);

        await CloseWithAsync("hello", hasArrived: () => passwordBox.Password == "hello");

        passwordBox.CaretIndex.ShouldBe(5);
    }

    [Fact]
    public async Task Cancel_ShouldLeaveText_AndNextTapShouldOpenAgain()
    {
        TextBox textBox = new TextBox { Text = "old" };
        Click(textBox, InputDevice.TouchScreen);
        Click(textBox, InputDevice.TouchScreen);
        VerifyShown(Times.Once(), "because it is already open");

        await CloseWithAsync(null, hasArrived: () =>
        {
            Click(textBox, InputDevice.TouchScreen);
            return _input.Invocations.Count == 2;
        });

        textBox.Text.ShouldBe("old");
    }

    [Fact]
    public void Focus_WithoutATap_ShouldNotOpen()
    {
        _cursor.Setup(c => c.LastInputDevice).Returns(InputDevice.TouchScreen);

        InteractiveGue.CurrentInputReceiver = new TextBox();

        VerifyShown(Times.Never());
    }

    [Fact]
    public void MouseClick_ShouldNotOpen()
    {
        Click(new TextBox(), InputDevice.Mouse);

        VerifyShown(Times.Never());
    }

    [Fact]
    public void MouseClick_ShouldOpen_WhenShowNativeKeyboardOnFocusIsSetToTrue()
    {
        Click(new TextBox { ShowNativeKeyboardOnFocus = true }, InputDevice.Mouse);

        VerifyShown(Times.Once());
    }

    [Fact]
    public void Tap_ShouldNotOpen_WhenReadOnly()
    {
        Click(new TextBox { IsReadOnly = true }, InputDevice.TouchScreen);

        VerifyShown(Times.Never());
    }

    [Fact]
    public void Tap_ShouldNotOpen_WhenShowNativeKeyboardOnFocusIsSetToFalse()
    {
        Click(new TextBox { ShowNativeKeyboardOnFocus = false }, InputDevice.TouchScreen);

        VerifyShown(Times.Never());
    }

    [Fact]
    public void Tap_ShouldPassPasswordMode_AndTheRealPassword()
    {
        Click(new PasswordBox { Password = "secret" }, InputDevice.TouchScreen);

        _input.Verify(i => i.ShowAsync("Enter text", "", "secret", true, false), Times.Once());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Tap_ShouldPassText_AndMultiLineWhenEnterAddsALine(bool acceptsReturn)
    {
        TextBox textBox = new TextBox { Text = "current", AcceptsReturn = acceptsReturn };

        Click(textBox, InputDevice.TouchScreen);

        _input.Verify(i => i.ShowAsync("Enter text", "", "current", false, acceptsReturn), Times.Once());
    }

    private void Click(TextBoxBase textBox, InputDevice device)
    {
        _cursor.Setup(c => c.LastInputDevice).Returns(device);
        textBox.Visual.CallClick();
    }

    // Closes the open text box, then runs game frames until its result has arrived.
    private async Task CloseWithAsync(string? text, Func<bool> hasArrived)
    {
        _result.SetResult(text);
        using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!hasArrived())
        {
            // The result is queued from a thread pool continuation.
            await Task.Delay(1, timeout.Token);
            _deferredQueue.ProcessPending();
        }
    }

    private void VerifyShown(Times times, string? because = null) =>
        _input.Verify(i => i.ShowAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<bool>(), It.IsAny<bool>()), times, because ?? "");
}
