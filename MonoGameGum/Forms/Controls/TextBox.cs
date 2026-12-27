using Gum.Wireframe;
using System;
using System.Reflection;


#if FRB
using FlatRedBall.Forms.Clipboard;
using InteractiveGue = global::Gum.Wireframe.GraphicalUiElement;
namespace FlatRedBall.Forms.Controls;
#endif

#if !FRB
namespace Gum.Forms.Controls;

#endif

/// <summary>
/// A single-line or multi-line text input control that supports selection, clipboard operations,
/// caret navigation, and optional localization. For a masked variant (e.g. password entry),
/// see <see cref="PasswordBox"/>.
/// </summary>
public class TextBox : TextBoxBase
{
    #region Fields/Properties

    /// <summary>
    /// Returns the text currently shown in the text box. In <see cref="TextBox"/> this is
    /// identical to <see cref="Text"/>. Subclasses such as <see cref="PasswordBox"/> override
    /// this to return a masked representation (e.g. bullet characters) while keeping the
    /// actual value in <see cref="Text"/>.
    /// </summary>
    protected override string? DisplayedText => Text;

    /// <summary>
    /// Applies text returned from the native on-screen keyboard dialog. Uses
    /// <see cref="SetTextNoTranslate"/> so user-entered input is not passed through the
    /// localization service.
    /// </summary>
    protected override void SetTextFromNativeKeyboardInput(string value)
    {
        SetTextFromUi(value);
    }

#if !FRB
    private protected override bool AcceptsInlineInsertion(string inserted) => !RaisePreviewTextInput(inserted).Handled;
#endif

    /// <summary>
    /// Gets and sets the displayed Text. If the text exceeds MaxLength, it will be truncated.
    /// Setting this property applies localization if a <see cref="Gum.Localization.LocalizationService"/> is registered.
    /// To bypass localization (for example, for user-entered text), use <see cref="SetTextNoTranslate"/>.
    /// Internal typing, paste, and delete operations automatically bypass localization.
    /// </summary>
    public virtual string? Text
    {
        get => coreTextObject?.RawText;
        set
        {
            ClearPendingTypedCharacter();
            bool isChange = value != Text;
            if (isChange)
            {
                value = TruncateTextToMaxLength(value);
            }

            _textSetInCode.Record(value, translate: true);

            if (isChange)
            {
                // go through the component instead of the core text object to force a layout refresh if necessary.
                // SetProperty raises textComponent's PropertyChanged("Text"), which TextBoxBase's
                // HandleTextComponentPropertyChanged forwards into OnTextChanged -- no explicit call needed here.
                textComponent.SetProperty("Text", value);
            }
        }
    }

    /// <summary>
    /// Sets the text box text without applying localization/translation.
    /// </summary>
    /// <remarks>
    /// This is a method rather than a property because the "no translate" state is not preserved on
    /// the underlying text renderable — only the final string is stored.
    /// Use this for programmatically setting text that should not be localized, such as user-entered input.
    /// Internal typing, paste, and delete operations use this method automatically.
    /// </remarks>
    public void SetTextNoTranslate(string? value)
    {
        ClearPendingTypedCharacter();
        bool isChange = value != Text;
        if (isChange)
        {
            value = TruncateTextToMaxLength(value);
        }

        // Typing, paste and delete come through here, so user input survives RefreshStyles too.
        _textSetInCode.Record(value, translate: false);

        if (isChange)
        {
            // See the Text setter above: PropertyChanged("Text") drives OnTextChanged.
            textComponent.SetProperty("TextNoTranslate", value);
        }
    }

    private protected override LocalizedTextProperty? GetLocalizedTextProperty(string propertyName) =>
        propertyName == nameof(Text)
            ? new LocalizedTextProperty(_textSetInCode, textComponent, SetTextNoTranslate)
            : base.GetLocalizedTextProperty(propertyName);

    // True from a user-initiated edit (typing, paste, backspace, delete, cut, or native-keyboard
    // entry) until its text change is raised. OnTextChanged reads it to decide whether to
    // raise TextChangedByUi, so programmatic Text/SetTextNoTranslate assignments stay UI-silent.
    private bool _isUiTextChange;

    /// <summary>
    /// Applies a user-initiated text change. Identical to <see cref="SetTextNoTranslate"/>
    /// except that it marks the change as UI-driven so <see cref="TextChangedByUi"/> is raised.
    /// </summary>
    private void SetTextFromUi(string? value)
    {
        _isUiTextChange = true;
        try
        {
            SetTextNoTranslate(value);
        }
        finally
        {
            _isUiTextChange = false;
        }
    }

    /// <summary>
    /// The maximum number of characters to display visually. Characters beyond this count
    /// are hidden but remain in the <see cref="Text"/> string. This is a display-only
    /// property useful for typewriter-style effects where text prints out letter-by-letter.
    /// It does <em>not</em> restrict how many characters the user can type.
    /// To limit input length, use <see cref="TextBoxBase.MaxLength"/> instead.
    /// </summary>
    public virtual int? MaxLettersToShow
    {
        get => coreTextObject != null ? coreTextObject.MaxLettersToShow : _pendingMaxLettersToShow;
        set
        {
            int? previous = MaxLettersToShow;
            if (coreTextObject == null)
            {
                // A component variable can be applied before the text child exists; it lands when the child does.
                _pendingMaxLettersToShow = value;
            }
            else if (value != MaxLettersToShow)
            {
                if (coreTextObject != null) { coreTextObject.MaxLettersToShow = value; }
            }
            if (previous != MaxLettersToShow)
            {
                ReportFormsPropertyChanged();
            }
        }
    }

    /// <summary>
    /// The maximum number of lines to display. This can be used to 
    /// limit how many lines of text are displayed at one time.
    /// </summary>
    public virtual int? MaxNumberOfLines
    {
        get => coreTextObject != null ? coreTextObject.MaxNumberOfLines : _pendingMaxNumberOfLines;
        set
        {
            int? previous = MaxNumberOfLines;
            if (coreTextObject == null)
            {
                _pendingMaxNumberOfLines = value;
            }
            else if (value != MaxNumberOfLines)
            {
                if (coreTextObject != null) { coreTextObject.MaxNumberOfLines = value; }
            }
            if (previous != MaxNumberOfLines)
            {
                ReportFormsPropertyChanged();
            }
        }
    }

    private int? _pendingMaxLettersToShow;
    private int? _pendingMaxNumberOfLines;

    /// <inheritdoc/>
    protected override void OnCoreTextObjectAssigned()
    {
        if (_pendingMaxLettersToShow != null)
        {
            coreTextObject!.MaxLettersToShow = _pendingMaxLettersToShow;
            _pendingMaxLettersToShow = null;
        }
        if (_pendingMaxNumberOfLines != null)
        {
            coreTextObject!.MaxNumberOfLines = _pendingMaxNumberOfLines;
            _pendingMaxNumberOfLines = null;
        }
    }

    /// <inheritdoc/>
    protected override string CategoryName => "TextBoxCategoryState";

    #endregion

    #region Events

    /// <summary>
    /// Event raised when the Text property changes, regardless of the change's source.
    /// </summary>
    public event EventHandler? TextChanged;

    /// <summary>
    /// Event raised when Text changes as a result of user interaction (typing, pasting,
    /// backspace, delete, cut, or native on-screen keyboard entry). This event is not raised
    /// when Text is changed in code, such as by assigning the <see cref="Text"/> property or
    /// calling <see cref="SetTextNoTranslate"/>. This is the text analog of
    /// <see cref="Primitives.ThumbRangeBase.ValueChangedByUi"/>. It is raised after the change is applied
    /// and fires with the same cadence as <see cref="TextChanged"/> for user-driven changes.
    /// </summary>
    public event EventHandler? TextChangedByUi;

    #endregion

    #region Initialize Methods

    /// <summary>
    /// Creates a new TextBox instance using the default visual.
    /// </summary>
    public TextBox() : base() { }

    /// <summary>
    /// Creates a new TextBox instance using the specified visual.
    /// </summary>
    /// <param name="visual"></param>
    public TextBox(InteractiveGue visual) : base(visual) { }


    #endregion

    #region Event Handler Methods

    /// <summary>
    /// Will update the Text based on what was pressed, if existing text was already selected, or enter pressed.  Also updates the caret position.  
    /// Does not handle control keys like(LEFT, RIGHT, UP, DOWN, HOME, END, BACKSPACE, DELETE, CTRL+C, CTRL+X, CTRL+V, CTRL+A)
    /// control key situations are handled by TextBoxBase.HandleKeyDown
    /// Key information is gathered from Keyboard.cs in the Activity method, then passed during TextBoxBase.DoKeyboardAction
    /// </summary>
    /// <param name="character">The ascii code character that we need to perform an action on</param>
    public override void HandleCharEntered(char character)
    {
        // not sure why we require this to be focused. It blocks things like the
        // OnScreenKeyboard from adding characters
        //if(IsFocused)
        if(!IsReadOnly && TryCombineTypedCharacter(character, out string typedText))
        {
            if (selectionLength != 0 && CharacterAddsText(character))
            {
                DeleteSelection();
            }

            SnapCaretToCharacterStart();

            // If text is null force it to be an empty string so we can add characters
            string textAfterAdd = Text ?? "";
            string? newlyAddedText = null;

            // We handle these actions in TextBoxBase.HandleKeyDown based on Keyboard.GetState()
            if (character == '\b'           // BACKSPACE key
                || character == (char)127   // DEL key
                || character == (char)27)   // ESC key (Not handled anywhere, unsure why we are ignoring it?)
            {
                //    HandleBackspace();    // handled by TextBoxBase
            }
            else if (character == '\r'      // \r is triggerd by CTRL+ENTER on windows
                || character == '\n')
            {
                if (AcceptsReturn)
                {
                    newlyAddedText = "\n";
                    textAfterAdd = textAfterAdd.Insert(caretIndex, newlyAddedText);
                }
                else
                {
                    var textBinding = PropertyRegistry.GetBindingExpression(nameof(Text));
                    textBinding?.UpdateSource();
                }
            }
            else
            {
                newlyAddedText = typedText;
                textAfterAdd = textAfterAdd.Insert(caretIndex, newlyAddedText);
                // could be limited by MaxLength:
            }

            // Vic asks - should RaisePreviewTextInput be called before truncating max length?
            textAfterAdd = TruncateTextToMaxLength(textAfterAdd) ?? "";
            var caretIndexBefore = caretIndex;

            var wasHandledByEvent = false;
            if (newlyAddedText != null)
            {
                var args = RaisePreviewTextInput(newlyAddedText);
                wasHandledByEvent = args.Handled;
                if (!wasHandledByEvent)
                {
                    // set caretIndex before assigning Text so that the events are
                    // raised with the new caretIndex value
                    int newCaretIndex = System.Math.Min(caretIndex + newlyAddedText.Length, textAfterAdd.Length);
                    caretIndex = newCaretIndex;
                    // Use SetTextFromUi because this is user-typed input
                    SetTextFromUi(textAfterAdd);
                    KeepCaretAfterFilteredEdit(textAfterAdd, newCaretIndex);
                }
            }

            if (!wasHandledByEvent)
            {
                RefreshCaretAfterEdit();
            }

            if(caretIndex != caretIndexBefore)
            {
                RaiseCaretIndexChanged();
            }
        }
    }

    /// <summary>
    /// Performs logic to handle backspace. This includes deleting individual letters, deleting selection, or deleting the previous word if ctrl is down.
    /// </summary>
    /// <param name="isCtrlDown">Whether the ctrl key is held. If true, the entire word is deleted rather than a single character.</param>
    public override void HandleBackspace(bool isCtrlDown = false)
    {
        if ((caretIndex > 0 || selectionLength > 0) && Text != null)
        {
            if (selectionLength > 0)
            {
                // DeleteSelection routes through the CaretIndex setter, which already
                // calls RefreshCaretAfterEdit internally — no extra call needed here.
                DeleteSelection();
            }
            else if (isCtrlDown)
            {
                // A caret inside a character (a programmatic CaretIndex) takes the whole character with the word.
                int end = GetBackspaceEnd(Text, caretIndex);
                var indexToDeleteTo = GetPreviousWordStart(end);


                // Use SetTextFromUi because this is user-initiated editing
                SetTextFromUi(Text.Remove(indexToDeleteTo, end - indexToDeleteTo));

                caretIndex = indexToDeleteTo;
                RefreshCaretAfterEdit();
            }
            else
            {
                // A caret inside a CRLF or an emoji (a programmatic CaretIndex) removes the whole character.
                var (whereToRemoveFrom, lengthToRemove) = GetBackspaceRange(Text, caretIndex);
                // Move the caret left before removing from the text. Otherwise, if the
                // caret is at the end of the word, modifying the word will shift the caret to
                // the left, and that could cause it to shift over two times.
                caretIndex = whereToRemoveFrom;
                // Use SetTextFromUi because this is user-initiated editing
                SetTextFromUi(this.Text.Remove(whereToRemoveFrom, lengthToRemove));
                RefreshCaretAfterEdit();
            }
        }
    }

    protected override void HandleDelete(bool isCtrlDown = false)
    {
        if (selectionLength > 0)
        {
            // DeleteSelection routes through the CaretIndex setter, see note above.
            DeleteSelection();
        }
        else if (Text is { } text && caretIndex < text.Length)
        {
            // Use SetTextFromUi because this is user-initiated editing
            // A caret inside a CRLF or an emoji (a programmatic CaretIndex) removes the whole character.
            var (whereToRemoveFrom, lengthToRemove) = GetDeleteRange(text, caretIndex, isCtrlDown);
            caretIndex = whereToRemoveFrom;
            SetTextFromUi(text.Remove(whereToRemoveFrom, lengthToRemove));
            RefreshCaretAfterEdit();
        }
    }

    protected override void HandleCopy()
    {
        if (GetSelectedText() is { } whatToCopy)
        {
#if FRB
            ClipboardImplementation.PushStringToClipboard(whatToCopy);
#else
            global::RenderingLibrary.IGumService.Default?.Clipboard?.SetText(whatToCopy);
#endif
        }
    }

    protected override void HandleCut()
    {
        if (GetSelectedText() is { } whatToCut)
        {
#if FRB
            ClipboardImplementation.PushStringToClipboard(whatToCut);
            DeleteSelection();
#else
            // The text goes only once it is on the clipboard.
            switch (global::RenderingLibrary.IGumService.Default?.Clipboard)
            {
                case IReportingClipboard reportingClipboard:
                    CutOnceWritten(reportingClipboard, whatToCut);
                    break;
                case { } clipboard:
                    clipboard.SetText(whatToCut);
                    DeleteSelection();
                    break;
            }
#endif
        }
    }

    // The selected text, widened to whole characters like DeleteSelection, so Cut removes
    // exactly what it copied. Null when nothing is selected.
    private string? GetSelectedText()
    {
        if (selectionLength == 0 || DisplayedText is not { } displayedText)
        {
            return null;
        }

        var (start, length) = GetWholeCharacterSelection(displayedText, selectionStart, selectionLength);
        return displayedText.Substring(start, length);
    }

#if !FRB
    // Goes up with every text change, so a cut still waiting for the clipboard can tell the text was edited.
    private int _textVersion;

    private void CutOnceWritten(IReportingClipboard clipboard, string whatToCut)
    {
        int cutStart = selectionStart;
        int cutLength = selectionLength;
        int textVersion = _textVersion;
        clipboard.SetText(whatToCut, isWritten =>
        {
            // After an edit the positions no longer point at the text that was cut, so it stays.
            if (isWritten && textVersion == _textVersion)
            {
                DeleteCutText(cutStart, cutLength);
            }
        });
    }

    // Deletes the cut selection. If the caret or selection moved since, they stay on the text they were on.
    private void DeleteCutText(int cutStart, int cutLength)
    {
        if (selectionStart == cutStart && selectionLength == cutLength)
        {
            DeleteSelection();
            return;
        }

        string text = Text ?? "";
        var (start, length) = GetWholeCharacterSelection(text, cutStart, cutLength);
        int IndexAfterCut(int index) => index <= start ? index : System.Math.Max(start, index - length);
        int newCaretIndex = IndexAfterCut(caretIndex);
        int newSelectionStart = IndexAfterCut(selectionStart);
        int newSelectionLength = IndexAfterCut(selectionStart + selectionLength) - newSelectionStart;

        SelectionLength = 0;
        SetTextFromUi(text.Remove(start, length));
        CaretIndex = newCaretIndex;
        SelectionStart = newSelectionStart;
        SelectionLength = newSelectionLength;
    }
#endif

    protected override void HandlePaste()
    {
#if FRB
        var whatToPaste = ClipboardImplementation.GetText(HandlePaste);
#else
        var whatToPaste = global::RenderingLibrary.IGumService.Default?.Clipboard?.GetText(HandlePaste);
#endif
        //////////////////////Early Out////////////////////
        if (string.IsNullOrEmpty(whatToPaste)) return;
        ///////////////////End Early Out///////////////////

        var args = RaisePreviewTextInput(whatToPaste);

        if(args.Handled == false)
        {
            whatToPaste = whatToPaste.Replace("\r\n", "\n");

            if (selectionLength != 0)
            {
                DeleteSelection();
            }
            // Insert the whole paste, then cut to MaxLength from the end, the way typing does. Text may
            // legitimately be null (e.g. explicitly cleared), so guard it the same way HandleCharEntered does (#4099).
            string textAfterPaste = TruncateTextToMaxLength((Text ?? "").Insert(caretIndex, whatToPaste)) ?? "";
            // Set caretIndex before assigning Text so that the events are raised with the new caretIndex value.
            int newCaretIndex = System.Math.Min(caretIndex + whatToPaste.Length, textAfterPaste.Length);
            caretIndex = newCaretIndex;
            // Use SetTextFromUi because this is user-pasted input.
            SetTextFromUi(textAfterPaste);
            KeepCaretAfterFilteredEdit(textAfterPaste, newCaretIndex);
            RefreshCaretAfterEdit();
        }
    }

    /// <summary>
    /// Deletes the selected text, updates the caret position, and sets the SelectionLength to 0.
    /// </summary>
    public void DeleteSelection()
    {
        var text = Text ?? "";
        // An edge of the selection inside a CRLF or an emoji takes the whole character, so no half is left behind.
        var (start, lengthToRemove) = GetWholeCharacterSelection(text, selectionStart, selectionLength);
        selectionStart = start;
        // Cleared before the text changes so the shortened text does not clamp (and report) it a second time.
        SelectionLength = 0;
        // Use SetTextFromUi because this is user-initiated editing
        SetTextFromUi(text.Remove(selectionStart, lengthToRemove));
        CaretIndex = selectionStart;
    }

    #endregion

    /// <summary>
    /// Sets the SelectionStart to 0 and the SelectionLength to the length of the text, if any.
    /// </summary>
    public override void SelectAll()
    {
        if (this.Text != null)
        {
            this.SelectionStart = 0;
            this.SelectionLength = this.Text.Length;
        }
    }

    #region Truncation

    protected override void TruncateTextToMaxLength()
    {
        string? truncated = TruncateTextToMaxLength(Text);
        if (truncated != Text)
        {
            // The text is already translated, so it must not go through translation again.
            SetTextNoTranslate(truncated);
        }
    }

    private string? TruncateTextToMaxLength(string? text)
    {
        if (text != null && MaxLength is int maxLength && text.Length > maxLength)
        {
            text = text.Substring(0, GetTruncatedLength(text, maxLength));
        }

        return text;
    }

    #endregion

    protected override void OnTextChanged(string? value)
    {
#if !FRB
        _textVersion++;
#endif

        CaretIndex = System.Math.Min(CaretIndex, value?.Length ?? 0);
        ClearSelectionAfterTextChange(value?.Length ?? 0);

        // The edit made only this change; one a TextChanged handler makes in code is not UI-driven.
        bool isUiTextChange = _isUiTextChange;
        _isUiTextChange = false;

        TextChanged?.Invoke(this, EventArgs.Empty);

        if (isUiTextChange)
        {
            TextChangedByUi?.Invoke(this, EventArgs.Empty);
        }

        UpdatePlaceholderVisibility();

        PushValueToViewModel(nameof(Text));
    }
}
