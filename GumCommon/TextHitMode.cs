namespace Gum.Wireframe;

/// <summary>
/// What <c>TextRuntime.GetCharacterIndexAtPosition</c> returns for a point.
/// </summary>
public enum TextHitMode
{
    /// <summary>
    /// The index of the character drawn under the point, or -1 when there is none. A space counts as a character.
    /// The blank area above or below a letter within its line belongs to that letter.
    /// The "..." that ends cut-off text returns -1.
    /// </summary>
    CharacterUnderPoint,

    /// <summary>
    /// The gap between characters nearest the point, where a caret goes, from 0 to the length of the text.
    /// The text length is one past the last character, so the result is not always a valid character index.
    /// </summary>
    NearestCaretPosition,
}
