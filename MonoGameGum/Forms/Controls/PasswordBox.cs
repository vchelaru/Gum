using Gum.Wireframe;
using System;
using System.Security;


#if FRB
using FlatRedBall.Forms.Data;
using FlatRedBall.Forms.Clipboard;
using InteractiveGue = global::Gum.Wireframe.GraphicalUiElement;
namespace FlatRedBall.Forms.Controls;
#endif


#if !FRB
namespace Gum.Forms.Controls;

#endif

public class PasswordBox : TextBoxBase
{
    #region Fields/Properties

    /// <summary>
    /// Always <c>true</c> for <see cref="PasswordBox"/> — entered characters are masked
    /// in the native keyboard dialog.
    /// </summary>
    protected override bool UseNativeKeyboardPasswordMode => true;

    // The dialog masks the text itself. Given DisplayedText, accepting it unchanged would make the mask the password.
    private protected override string NativeKeyboardInitialText => Password;

    /// <summary>
    /// Applies text returned from the native on-screen keyboard dialog to
    /// <see cref="Password"/>.
    /// </summary>
    protected override void SetTextFromNativeKeyboardInput(string value)
    {
        Password = value;
    }

    SecureString securePassword = new SecureString();

    /// <summary>
    /// Gets the password as a <see cref="SecureString"/>.
    /// </summary>
    public SecureString SecurePassword
    {
        get { return securePassword; }
    }

    /// <summary>
    /// Gets or sets the password as a plain string. 
    /// </summary>
    /// <remarks>
    /// For security-sensitive scenarios, consider using <see cref="SecurePassword"/> instead.
    /// </remarks>
    public string Password
    {
        get
        {
            return SecureStringToString(SecurePassword);

        }
        set
        {
            ClearPendingTypedCharacter();
            // The same value is not a change, so it keeps the selection like TextBox.Text does.
            keepSelectionOnTextChange = value == Password;
            SecurePassword.Clear();
            if (value != null)
            {
                foreach (var character in value)
                {
                    SecurePassword.AppendChar(character);
                }
            }
            try
            {
                CallMethodsInResponseToPasswordChanged();
            }
            finally
            {
                keepSelectionOnTextChange = false;
            }
        }
    }

    String SecureStringToString(SecureString value)
    {
        IntPtr valuePtr = IntPtr.Zero;
        try
        {
            valuePtr = System.Runtime.InteropServices.Marshal.SecureStringToGlobalAllocUnicode(value);
            return System.Runtime.InteropServices.Marshal.PtrToStringUni(valuePtr) ?? string.Empty;
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.ZeroFreeGlobalAllocUnicode(valuePtr);
        }
    }


    // Update Gum's default to include this first:
    //public char PasswordChar { get; set; } = '●';
    private char _passwordChar = '*';

    /// <summary>
    /// Gets or sets the character used to mask the characters entered in the PasswordBox. 
    /// The default value is an asterisk (*).
    /// </summary>
    public char PasswordChar {

        get => _passwordChar;

        set
        {
            if (_passwordChar == value)
            { 
                return;
            }
            _passwordChar = value;
            UpdateDisplayedCharacters();
        }
    }

    /// <summary>
    /// Raised when the password changes.
    /// </summary>
    public event EventHandler? PasswordChanged;

    // The mask has one character per UTF-16 char, so the caret steps over the password itself to keep
    // an emoji (two chars) whole.
    protected override string? CaretStepText => Password;

    protected override string DisplayedText
    {
        get
        {
            return new string(PasswordChar, SecurePassword.Length);
        }
    }

    /// <inheritdoc/>
    protected override string CategoryName => "PasswordBoxCategoryState";


    #endregion

    #region Initialize Methods

    public PasswordBox() : base() { }

    public PasswordBox(InteractiveGue visual) : base(visual) { }

    /// <summary>A password never contains a line break, so Enter always ends the edit.</summary>
    protected override bool EnterEndsEdit => true;

    protected override void ReactToVisualChanged()
    {
        base.ReactToVisualChanged();
    }

    private protected override void ShowTextOnNewComponent()
    {
        if (selectionInstance != null)
        {
            selectionInstance.Visible = false;
        }

        UpdateDisplayedCharacters();
    }
    #endregion

    #region Event Handler Methods

    /// <summary>
    /// Will update the Text based on what was pressed, if existing text was already selected, or enter pressed.  Also updates the caret position.
    /// See TextBox.cs for more details
    /// </summary>
    /// <param name="character">The ascii code character that we need to perform an action on</param>
    public override void HandleCharEntered(char character)
    {
        //if (HasFocus) // See TextBox on why we don't check IsFocused
        if (!IsReadOnly && TryCombineTypedCharacter(character, out string typedText))
        {
            if (selectionLength != 0 && CharacterAddsText(character))
            {
                DeleteSelection();
            }

            SnapCaretToCharacterStart();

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
                // no enter supported on passwords, do we send an event?
                var passwordBinding = PropertyRegistry.GetBindingExpression(nameof(Password));
                passwordBinding?.UpdateSource();
            }
            else if (caretIndex >= MaxLength)
            {
                // An emoji arrives whole (TryCombineTypedCharacter), so one that overflows MaxLength is dropped whole by TruncateTextToMaxLength.
                // If they enter more than the allowed characters, SecrueString.InsertAt will thow an error, so prevent that
                // throw new ArgumentOutOfRangeException(nameof(index), SR.ArgumentOutOfRange_IndexString);
            }
            else
            {
                for (int i = 0; i < typedText.Length; i++)
                {
                    InsertCharacterAtIndex(typedText[i], caretIndex + i);
                }
                caretIndex += typedText.Length;

                CallMethodsInResponseToPasswordChanged();
            }
        }
    }

    private void CallMethodsInResponseToPasswordChanged()
    {
        TruncateTextToMaxLength();
        caretIndex = System.Math.Min(caretIndex, SecurePassword.Length);
        // First: scrolling measures the displayed characters.
        UpdateDisplayedCharacters();
        UpdateCaretPositionFromCaretIndex();
        OffsetTextToKeepCaretInView();
        ClearSelectionAfterTextChange(SecurePassword.Length);
        UpdatePlaceholderVisibility();
        PasswordChanged?.Invoke(this, EventArgs.Empty);
        PushValueToViewModel(nameof(Password));
    }

    private void InsertCharacterAtIndex(char character, int caretIndex)
    {
        this.SecurePassword.InsertAt(caretIndex, character);
    }

    public override void HandleBackspace(bool isCtrlDown = false)
    {
        if (caretIndex > 0 || SelectionLength > 0)
        {
            if (selectionLength > 0)
            {
                DeleteSelection();
            }
            else if (isCtrlDown)
            {
                // A caret inside a character (a programmatic CaretIndex) takes the whole character with it.
                RemoveRange(0, GetBackspaceEnd(Password, caretIndex));

                caretIndex = 0;
            }
            else
            {
                var (whereToRemoveFrom, lengthToRemove) = GetBackspaceRange(Password, caretIndex);
                // Move the caret to the left before removing from the text. Otherwise, if the
                // caret is at the end of the word, modifying the word will shift the caret to the left, 
                // and that could cause it to shift over two times.
                caretIndex = whereToRemoveFrom;
                RemoveRange(whereToRemoveFrom, lengthToRemove);
            }
            CallMethodsInResponseToPasswordChanged();
        }
    }

    private void RemoveRange(int start, int length)
    {
        for (int i = 0; i < length; i++)
        {
            SecurePassword.RemoveAt(start);
        }
    }

    public void DeleteSelection()
    {
        var (start, lengthToRemove) = GetWholeCharacterSelection(Password, selectionStart, selectionLength);
        selectionStart = start;
        // Cleared before the text changes so the shortened text does not clamp (and report) it a second time.
        SelectionLength = 0;
        RemoveRange(selectionStart, lengthToRemove);
        CallMethodsInResponseToPasswordChanged();

        CaretIndex = selectionStart;
    }

    protected override void HandleDelete(bool isCtrlDown = false)
    {
        if (selectionLength > 0)
        {
            DeleteSelection();
        }
        else if (caretIndex < SecurePassword.Length)
        {
            var (whereToRemoveFrom, lengthToRemove) = GetDeleteRange(Password, caretIndex, isCtrlDown);
            caretIndex = whereToRemoveFrom;
            RemoveRange(whereToRemoveFrom, lengthToRemove);

            CallMethodsInResponseToPasswordChanged();
        }
    }

    public void Clear()
    {
        SecurePassword.Clear();
        CallMethodsInResponseToPasswordChanged();
    }

    protected override void HandlePaste()
    {

#if FRB
        var whatToPaste = ClipboardImplementation.GetText(HandlePaste);
#else
        var whatToPaste = global::RenderingLibrary.IGumService.Default?.Clipboard?.GetText(HandlePaste);
#endif
        if (!string.IsNullOrEmpty(whatToPaste))
        {
            if (selectionLength != 0)
            {
                DeleteSelection();
            }
            foreach (var character in whatToPaste)
            {
                InsertCharacterAtIndex(character, caretIndex);
                caretIndex++;
            }
            CallMethodsInResponseToPasswordChanged();
        }
    }

    private void UpdateDisplayedCharacters()
    {
        var newText = new string(PasswordChar, SecurePassword.Length);

        // The masked text always comes from the password, never from the Visual, so it is always restored.
        _textSetInCode.Record(newText, translate: false);

        if (this.coreTextObject.RawText != newText)
        {
            // Use TextNoTranslate because mask characters (e.g. "●●●●") should never be translated
            textComponent.SetProperty("TextNoTranslate", newText);

            CaretIndex = System.Math.Min(CaretIndex, Password?.Length ?? 0);

        }
    }

    #endregion

    public override void SelectAll()
    {
        if (this.DisplayedText != null)
        {
            this.SelectionStart = 0;
            this.SelectionLength = this.DisplayedText.Length;
        }
    }

    protected override void TruncateTextToMaxLength()
    {
        if (SecurePassword.Length > MaxLength)
        {
            // Cut by the password text so an emoji that straddles MaxLength is dropped whole.
            int lengthToKeep = GetTruncatedLength(Password, MaxLength.Value);
            while (SecurePassword.Length > lengthToKeep)
            {
                SecurePassword.RemoveAt(SecurePassword.Length - 1);
            }

            // A caret that was past the cut text (a paste that overflowed) would index past the end.
            caretIndex = System.Math.Min(caretIndex, SecurePassword.Length);
        }
    }
}
