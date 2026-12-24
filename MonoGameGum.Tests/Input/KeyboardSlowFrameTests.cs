using TextCopy;
using Gum.Forms.Controls;
using Microsoft.Xna.Framework.Input;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Input;

/// <summary>
/// Keyboard input on Forms controls when several key changes land in one frame, or frames are long:
/// repeat, shortcuts, typing mixed with editing keys, and focus moving partway through.
/// </summary>
public class KeyboardSlowFrameTests : WindowKeyboardTestBase
{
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
}
