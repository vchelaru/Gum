#if MONOGAME || KNI
using Gum.Forms.Controls;
using System.Threading.Tasks;

namespace Gum.Input;

/// <summary>
/// MonoGame / KNI implementation of <see cref="INativeTextInput"/>. Wraps
/// <c>Microsoft.Xna.Framework.Input.KeyboardInput.Show</c>, which surfaces the
/// OS's modal text-entry dialog (used most visibly on iOS). Registered onto
/// <c>GumService.NativeTextInput</c> during initialization so platform-agnostic
/// callers like <c>TextBoxBase</c> can request native text entry through
/// <c>IGumService.NativeTextInput</c>.
/// </summary>
/// <remarks>
/// FNA does not ship <c>Microsoft.Xna.Framework.Input.KeyboardInput</c>, so this
/// type is excluded from the FNA build via the surrounding preprocessor gate.
/// Web builds use <see cref="BrowserTextInput"/> instead, because <c>KeyboardInput.Show</c>
/// is not implemented there.
/// </remarks>
internal sealed class MonoGameNativeTextInput : INativeTextInput
{
    public Task<string?> ShowAsync(string title, string description, string initialText, bool isPassword) =>
        Microsoft.Xna.Framework.Input.KeyboardInput.Show(title, description, initialText, isPassword)!;
}
#endif
