using System.Threading.Tasks;

namespace Gum.Forms.Controls
{
    /// <summary>
    /// An <see cref="INativeTextInput"/> that a text control also opens when it is tapped by touch, even if the
    /// game never set <c>ShowNativeKeyboardOnFocus</c>. Web builds use this, because a browser runs on phones
    /// and on computers alike, and only a touch tells that the player may have no keyboard.
    /// </summary>
    internal interface ITapOpenedTextInput : INativeTextInput
    {
        /// <summary>
        /// <see cref="INativeTextInput.ShowAsync"/>, with <paramref name="isMultiLine"/> for whether Enter adds a
        /// line instead of accepting the text.
        /// </summary>
        Task<string?> ShowAsync(string title, string description, string initialText, bool isPassword, bool isMultiLine);
    }
}
