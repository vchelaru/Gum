using Gum.Forms.Controls;
using Gum.Wireframe;
using RenderingLibrary;
using System;
using System.Numerics;
using System.Threading.Tasks;

namespace Gum.Input;

/// <summary>
/// The text, selection and caret of a text control or of the platform field that types into it. The caret is at
/// <see cref="End"/>, or at <see cref="Start"/> when <see cref="IsBackward"/>.
/// </summary>
internal readonly record struct InlineTextState(string Text, int Start, int End, bool IsBackward);

/// <summary>An invisible text field of the platform, focused in place of a text control (see <see cref="InlineTextInput"/>).</summary>
internal interface IInlineTextField
{
    /// <summary>
    /// Whether the player is in the middle of composing a word (Japanese, or any word on an Android keyboard).
    /// Writing to the field then ends the composition.
    /// </summary>
    bool IsComposing { get; }

    /// <summary>Returns the field's contents if the player changed them since the last read, otherwise null.</summary>
    InlineTextState? ReadChange();

    /// <summary>Replaces the field's contents.</summary>
    void Write(InlineTextState state);

    /// <summary>Moves the field over the control, so the browser scrolls the control into view above its keyboard.</summary>
    void PlaceOver(GraphicalUiElement visual);

    /// <summary>Removes the field, which closes the on-screen keyboard. Does nothing the second time.</summary>
    void Remove();
}

/// <summary>
/// Types into text controls through a platform text field the player does not see (#9991). The field gets the on-screen
/// keyboard, autocorrect and composed languages from the platform; its whole contents are copied to the control, and
/// anything the control or the game changed (MaxLength, a filter) is copied back.
/// </summary>
internal sealed class InlineTextInput : INativeTextInput
{
    private readonly Func<TextBoxBase, InlineTextState, IInlineTextField> _openField;
    private TextBoxBase? _control;
    private IInlineTextField? _field;
    // What the control and the field both held after the last copy.
    private InlineTextState _synced;

    /// <param name="openField">Creates and focuses a field with the given contents.</param>
    public InlineTextInput(Func<TextBoxBase, InlineTextState, IInlineTextField> openField)
    {
        _openField = openField;
    }

    /// <summary>
    /// Opens a field for the control, replacing the one that is open. A new field for every tap, because a browser
    /// does not reopen a keyboard the player closed when the field already has focus.
    /// </summary>
    public void Open(TextBoxBase control)
    {
        IInlineTextField? previous = _field;
        // The previous field reports that it lost focus while the new one opens, which must not close anything.
        _field = null;
        _synced = control.InlineText;
        _control = control;
        // Focused before the previous one goes, so the keyboard stays open.
        _field = _openField(control, _synced);
        _field.PlaceOver(control.Visual);
        previous?.Remove();
    }

    /// <summary>The control got focus. Opens a field if the control asks for one on any focus.</summary>
    public void HandleGotFocus(TextBoxBase control)
    {
        if (_control != control && control.CanOpenInlineTextInput)
        {
            Open(control);
        }
    }

    /// <summary>The control lost focus. The field moves on with the focus if that went to another text control.</summary>
    public void HandleLostFocus(TextBoxBase control)
    {
        if (_control != control)
        {
            return;
        }

        if (InteractiveGue.CurrentInputReceiver is TextBoxBase next && next != control && next.CanOpenInlineTextInput)
        {
            Open(next);
        }
        else
        {
            Close();
        }
    }

    /// <summary>Copies what the player typed or selected to the control. Called each frame before its key input.</summary>
    public void CopyToControl(TextBoxBase control)
    {
        if (_control != control)
        {
            return;
        }

        if (!control.CanOpenInlineTextInput)
        {
            Close();
        }
        else if (_field!.ReadChange() is { } typed && typed != _synced)
        {
            InlineTextState before = _synced;
            _synced = typed;
            InlineTextState current = control.InlineText;
            if (current.Text == before.Text)
            {
                control.ApplyInlineText(typed);
            }
            else
            {
                InsertTyped(control, current, before.Text, typed.Text);
            }
        }
    }

    // The game replaced the text after the last copy, so only what was typed since then goes in, at the caret.
    private static void InsertTyped(TextBoxBase control, InlineTextState current, string oldFieldText, string newFieldText)
    {
        (_, _, string inserted) = TextBoxBase.GetInlineChange(oldFieldText, newFieldText);
        if (inserted.Length > 0)
        {
            string text = current.Text.Remove(current.Start, current.End - current.Start).Insert(current.Start, inserted);
            int caret = current.Start + inserted.Length;
            control.ApplyInlineText(new InlineTextState(text, caret, caret, IsBackward: false));
        }
    }

    /// <summary>Copies the control to the field where they differ. Called each frame after the control's key input.</summary>
    public void CopyToField(TextBoxBase control)
    {
        if (_control != control)
        {
            return;
        }

        _field!.PlaceOver(control.Visual);
        InlineTextState current = control.InlineText;
        // A composition goes on while both hold the same text. Text the control does not have must not stay in the field.
        if (current != _synced && (!_field.IsComposing || current.Text != _synced.Text))
        {
            _synced = current;
            _field.Write(current);
        }
    }

    /// <summary>The platform took focus from the field, for example with the keyboard's own Done button.</summary>
    public void HandleFieldLostFocus(IInlineTextField field)
    {
        if (_field == field)
        {
            Close();
        }
    }

    private void Close()
    {
        IInlineTextField? field = _field;
        _field = null;
        _control = null;
        field?.Remove();
    }

    /// <summary>
    /// Where a visual is in the units of the mouse and touch position the cursor was given: the inverse of what
    /// hit-testing does, except for a <c>Cursor.PositionMapper</c>, which has no inverse.
    /// </summary>
    internal static (float Left, float Top, float Width, float Height) GetPointerBounds(GraphicalUiElement visual,
        Camera camera, Matrix3x2 cursorTransform)
    {
        Matrix3x2 pointerToScreen = cursorTransform * (visual.EffectiveHitTestTransformMatrix ?? Matrix3x2.Identity);
        if (!Matrix3x2.Invert(pointerToScreen, out Matrix3x2 screenToPointer))
        {
            screenToPointer = Matrix3x2.Identity;
        }

        WorldToScreenTransform worldToScreen =
            camera.GetWorldToScreenTransform(((GraphicalUiElement)visual.GetTopParent()).Layer);
        worldToScreen.Transform(visual.AbsoluteLeft, visual.AbsoluteTop, out float left, out float top);
        worldToScreen.Transform(visual.AbsoluteLeft + visual.AbsoluteWidth, visual.AbsoluteTop + visual.AbsoluteHeight,
            out float right, out float bottom);
        Vector2 first = Vector2.Transform(new Vector2(left, top), screenToPointer);
        Vector2 second = Vector2.Transform(new Vector2(right, bottom), screenToPointer);
        Vector2 topLeft = Vector2.Min(first, second);
        Vector2 size = Vector2.Max(first, second) - topLeft;
        return (topLeft.X, topLeft.Y, size.X, size.Y);
    }

    // Text controls type through the field instead of a dialog.
    Task<string?> INativeTextInput.ShowAsync(string title, string description, string initialText, bool isPassword) =>
        Task.FromResult<string?>(null);
}
