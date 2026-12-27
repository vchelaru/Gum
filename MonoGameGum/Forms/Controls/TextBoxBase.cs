#if MONOGAME || KNI || XNA4 || FNA
#define XNALIKE
#endif
using Gum.Wireframe;
using RenderingLibrary;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.ComponentModel;
using Gum.DataTypes.Variables;
using System.Linq;

#if FRB
using Microsoft.Xna.Framework.Input;
using MonoGameGum.Forms.Controls;
using FlatRedBall.Forms.Input;
using FlatRedBall.Gui;
using FlatRedBall.Input;
using InteractiveGue = global::Gum.Wireframe.GraphicalUiElement;
using GamepadButton = FlatRedBall.Input.Xbox360GamePad.Button;
using RenderingLibrary.Graphics;
namespace FlatRedBall.Forms.Controls;
#else
using Gum.Input;
using GamepadButton = Gum.Input.GamepadButton;
using Keys = Gum.Forms.Input.Keys;
using RenderingLibrary.Graphics;
#endif

#if !FRB
namespace Gum.Forms.Controls;
#endif

#region TextCompositionEventArgs Class
public class TextCompositionEventArgs : RoutedEventArgs
{
    /// <summary>
    /// The new text value.
    /// </summary>
    public string Text { get; internal set; }
    public TextCompositionEventArgs(string text) { Text = text; }
}
#endregion

public abstract class TextBoxBase :
#if FRB
    FrameworkElement,
#else
    Gum.Forms.Controls.FrameworkElement,
#endif
    IInputReceiver
{
    #region Fields/Properties

    [Obsolete("Use IsFocused instead")]
    public bool HasFocus
    {
        get => IsFocused;
        set => IsFocused = value;

    }
    public override bool IsFocused
    {
        get => base.IsFocused;
        set
        {
            // Captured before base.IsFocused mutates the field: UpdateToIsFocused runs on
            // every assignment (even a same-value no-op, e.g. the constructor's initial
            // "IsFocused = false"), so it needs the pre-assignment value to tell a real
            // focus-loss transition apart from a redundant false->false call.
            bool wasFocused = isFocused;
            base.IsFocused = value;
            if (!value)
            {
                ClearPendingTypedCharacter();
            }
            // Refused because this control is disabled or hidden. The control that had focus may have left the
            // keyboard open for this one.
            bool refusedFocus = value && !isFocused;
            UpdateToIsFocused(wasFocused, refusedFocus);
        }
    }

    // Required parts of the visual, assigned whenever a visual is set.
    protected GraphicalUiElement textComponent = null!;
    protected IFormsText coreTextObject = null!;
    GraphicalUiElement caretComponent = null!;

    protected GraphicalUiElement? placeholderComponent;
    protected IFormsText? placeholderTextObject;

    protected GraphicalUiElement? selectionInstance;
    float _selectionInstanceYOffset;

    // The caret's Y as the visual authored it, which is where a single-line box keeps it.
    float _caretSingleLineY;

    // Resting X of the text instance as set by the visual template. KeepCaretEdgeInsideParent
    // clamps textComponent.X to never exceed this value, so a horizontal scroll-left
    // (negative offset) applied during typing/overflow snaps back here when the content
    // shrinks again. See issue #2683.
    float _textRestingX;
    float _textRestingY;

    List<GraphicalUiElement> _selectionInstances = new List<GraphicalUiElement>();

    // The caret and selection turn with the text's own rotation (#6609); see TurnWithText.
    // Single-line mode never sets the caret's Y, so the Y and rotation it had before it was
    // turned are kept here and restored before it is placed again, so the turn never piles up.
    bool _isCaretTurnedWithText;
    float _caretUnturnedY;
    float _caretTurnedY;
    float _caretUnturnedRotation;
    float _caretTurnedRotation;
    float _selectionAuthoredRotation;
    bool _isSelectionTurnedWithText;

    // The text's absolute rotation when the caret and selection were last placed. An ancestor's
    // rotation raises no event on the text, so OnFocusUpdate compares it to re-place them (#6646).
    float _placedTextAbsoluteRotation;

    GraphicalUiElement? selectionTemplate;

    /// <summary>
    /// Raised every frame while this control has input focus. Can be used
    /// to perform custom per-frame logic while the control is focused.
    /// </summary>
    public event Action<IInputReceiver>? FocusUpdate;

    /// <summary>
    /// Whether clicking outside the text box causes it to lose focus. Defaults to <c>true</c>.
    /// </summary>
    public bool LosesFocusWhenClickedOff { get; set; } = true;

    /// <summary>
    /// If true, focusing this control displays the OS-provided modal keyboard dialog
    /// (via MonoGame's <c>Microsoft.Xna.Framework.Input.KeyboardInput.Show</c>). The text
    /// entered in the dialog is applied to this control when the user accepts. Defaults to
    /// <c>true</c> on Android and iOS, and <c>false</c> on every other platform, because:
    /// <list type="bullet">
    ///   <item><description>Desktop (Windows/Mac/Linux): hardware keyboard input works directly, and the native dialog is a stub — enabling it would break normal typing.</description></item>
    ///   <item><description>Web (KNI and MonoGame): a browser runs on phones and computers alike. Until this is set, tapping the control by touch opens the on-screen keyboard, and mouse and keyboard users type directly. If this is <c>true</c>, any focus asks for the keyboard. If this is set to <c>false</c>, it never opens.</description></item>
    /// </list>
    /// You can override the default by setting this property explicitly after the control is created.
    /// A control whose <see cref="IsReadOnly"/> is <c>true</c> never opens it.
    /// </summary>
    public bool ShowNativeKeyboardOnFocus
    {
        get => _showNativeKeyboardOnFocus ?? IsNativeKeyboardShownOnFocusByDefault;
        set => _showNativeKeyboardOnFocus = value;
    }

    // Null until the game sets it, so that a browser can decide by how the control was tapped.
    bool? _showNativeKeyboardOnFocus;

    static readonly bool IsNativeKeyboardShownOnFocusByDefault =
#if NET5_0_OR_GREATER
        OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
#else
        // netstandard2.1 (Unity) has no OperatingSystem.IsAndroid/IsIOS. A host whose runtime doesn't
        // report these platform names sets this property itself.
        System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Create("ANDROID"))
        || System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Create("IOS"));
#endif

    /// <summary>
    /// Title shown at the top of the native keyboard dialog when
    /// <see cref="ShowNativeKeyboardOnFocus"/> is <c>true</c>. Ignored on platforms that
    /// do not display a native dialog.
    /// </summary>
    public string NativeKeyboardTitle { get; set; } = "Enter text";

    /// <summary>
    /// Description text shown below the title on the native keyboard dialog when
    /// <see cref="ShowNativeKeyboardOnFocus"/> is <c>true</c>. Ignored on platforms that
    /// do not display a native dialog.
    /// </summary>
    public string NativeKeyboardDescription { get; set; } = string.Empty;

    // Guards against re-entering the native dialog if focus toggles while it is visible.
    bool _isNativeKeyboardShowing;

    protected int caretIndex;

    // Set when the caret goes after the last character of a wrapped line that does not end in whitespace (End,
    // Up/Down, or a click or drag past the row's end). That index is also the next line's start; the flag draws
    // it at the end of its own row instead of the start of the next (caret affinity, #8889). Any other caret
    // move or text change clears it.
    bool _isCaretAtEndOfWrappedLine;
    /// <summary>
    /// Gets or sets the zero-based character position of the caret. Setting this value
    /// updates the caret visual and scrolls the text to keep the caret in view.
    /// </summary>
    public int CaretIndex
    {
        get => caretIndex; 
        set
        {
            // Like SelectionStart and SelectionLength, the caret stays within the text.
            value = System.Math.Clamp(value, 0, DisplayedText?.Length ?? 0);
            bool valueChanged = value != caretIndex;

            caretIndex = value;
            _isCaretAtEndOfWrappedLine = false;
            UpdateCaretPositionFromCaretIndex();

            if (valueChanged)
            {
                OffsetTextToKeepCaretInView();
                PushValueToViewModel();
                CaretIndexChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    /// <summary>
    /// A list of keys that should be ignored by this control. Empty by default.
    /// </summary>
    public List<Keys> IgnoredKeys => _ignoredKeys ??= new List<Keys>();
    List<Keys>? _ignoredKeys;

    /// <summary>
    /// Whether this control is currently capable of receiving input. Always true for TextBoxBase.
    /// </summary>
    public bool TakingInput => true;

    /// <summary>
    /// The next control to receive focus when the user presses the tab key.
    /// </summary>
    public IInputReceiver? NextInTabSequence { get; set; }

    public override bool IsEnabled
    {
        get
        {
            return base.IsEnabled;
        }
        set
        {
            base.IsEnabled = value;
            if (!IsEnabled)
            {
                IsFocused = false;
            }
            UpdateState();
        }
    }

    /// <summary>
    /// The text currently displayed in the text box. This may differ from the actual
    /// internal text (e.g. in a PasswordBox).
    /// </summary>
    protected abstract string? DisplayedText { get; }

    TextWrapping textWrapping = TextWrapping.NoWrap;
    /// <summary>
    /// Controls visual wrapping behavior of the displayed text. When set to
    /// <see cref="Gum.Forms.TextWrapping.Wrap"/>, text that exceeds the container's width
    /// wraps to additional visual lines. When <see cref="Gum.Forms.TextWrapping.NoWrap"/>
    /// (the default), text continues horizontally and the visible region scrolls
    /// horizontally to keep the caret in view.
    /// </summary>
    /// <remarks>
    /// This property is independent of <see cref="AcceptsReturn"/>:
    /// <list type="bullet">
    ///   <item><description><b>NoWrap, AcceptsReturn=false</b> (default) — single-line input. The text never grows vertically through user typing; horizontal scrolling keeps the caret visible.</description></item>
    ///   <item><description><b>NoWrap, AcceptsReturn=true</b> — code-editor feel. User can type Enter for explicit newlines; long lines overflow horizontally rather than wrapping.</description></item>
    ///   <item><description><b>Wrap, AcceptsReturn=false</b> — read-mostly multi-line display. Long text wraps; user can't add explicit newlines via Enter.</description></item>
    ///   <item><description><b>Wrap, AcceptsReturn=true</b> — standard multi-line text area.</description></item>
    /// </list>
    /// The Visual is placed in its "Multi" / "MultiNoWrap" <c>LineModeCategory</c> state
    /// whenever either property would produce vertical content (wrapping enabled OR Enter inserts newlines);
    /// otherwise the "Single" state is used. Vertical scrolling is enabled in any non-single state;
    /// horizontal scrolling is enabled whenever wrapping is off.
    /// </remarks>
    public TextWrapping TextWrapping
    {
        get => textWrapping;
        set
        {
            if (value != textWrapping)
            {
                textWrapping = value;
                ReportFormsPropertyChanged();
                UpdateStateForSingleOrMultiLine();
                // Refresh the selection template after the state has been applied so the
                // clone picks up the new "Multi" / "MultiNoWrap" / "Single" variable values.
                RefreshTemplateFromSelectionInstance();
                ResetScrollForLineModeChange();
            }
        }
    }

    /// <summary>
    /// The cursor index where the cursor was last pushed, used for drag+select
    /// </summary>
    private int? indexPushed;

    protected int selectionStart;
    /// <summary>
    /// Gets or sets the zero-based character index of the start of the current selection.
    /// </summary>
    public int SelectionStart
    {
        get { return selectionStart; }
        set
        {
            if (selectionStart != value)
            {
                selectionStart = value;
                UpdateToSelection();
            }
        }
    }

    protected int selectionLength;
    /// <summary>
    /// Gets or sets the number of characters in the current selection. A value of 0 means
    /// nothing is selected. The selection spans from <see cref="SelectionStart"/> to
    /// <see cref="SelectionStart"/> + <see cref="SelectionLength"/>.
    /// </summary>
    public int SelectionLength
    {
        get { return selectionLength; }
        set
        {
            if (selectionLength != value)
            {
                if (value < 0)
                {
                    throw new Exception($"Value cannot be less than 0, but is {value}");
                }

                var maxSelectionLengthAllowed = 0;
                if (!string.IsNullOrEmpty(this.DisplayedText))
                {
                    maxSelectionLengthAllowed = DisplayedText.Length - selectionStart;
                }

                selectionLength = System.Math.Min(maxSelectionLengthAllowed, value);
                UpdateToSelection();
                UpdateCaretVisibility();
                RaiseSelectionChanged();
            }
        }
    }

    bool isCaretVisibleWhenNotFocused;
    /// <summary>
    /// Whether the caret is visible when not focused. If true, the caret will always stay visible even if the TextBox has lost focus.
    /// </summary>
    public bool IsCaretVisibleWhenNotFocused
    {
        get => isCaretVisibleWhenNotFocused;
        set
        {
            if (value != isCaretVisibleWhenNotFocused)
            {
                isCaretVisibleWhenNotFocused = value;
                UpdateCaretVisibility();
            }
        }
    }

    /// <summary>
    /// Gets or sets the placeholder text displayed when the text box is empty.
    /// Setting this property applies localization if a <see cref="Gum.Localization.LocalizationService"/> is registered.
    /// To bypass localization, use <see cref="SetPlaceholderNoTranslate"/>.
    /// </summary>
    public virtual string? Placeholder
    {
        get => placeholderTextObject?.RawText;
        set
        {
            string? previous = placeholderTextObject?.RawText;
            _placeholderSetInCode.Record(value, translate: true);
            if (placeholderComponent != null)
            {
                // go through the component instead of the renderable to apply localization and force a layout refresh
                placeholderComponent.SetProperty("Text", value);
            }
            // Compared after the set, so a key that translates to the text already shown is not a change. A language
            // change re-translates through GraphicalUiElement.RefreshLocalization, which reports on its own.
            if (previous != placeholderTextObject?.RawText)
            {
                ReportFormsPropertyChanged();
            }
        }
    }

    /// <summary>
    /// Sets the placeholder text without applying localization/translation.
    /// </summary>
    /// <remarks>
    /// This is a method rather than a property because the "no translate" state is not preserved on
    /// the underlying text renderable — only the final string is stored.
    /// Use this for placeholder text that should not be localized.
    /// </remarks>
    public void SetPlaceholderNoTranslate(string? value)
    {
        string? previous = placeholderTextObject?.RawText;
        _placeholderSetInCode.Record(value, translate: false);
        if (placeholderComponent != null)
        {
            placeholderComponent.SetProperty("TextNoTranslate", value);
        }
        if (previous != placeholderTextObject?.RawText)
        {
            ReportFormsPropertyChanged(nameof(Placeholder));
        }
    }

    /// <summary>
    /// The name of the Gum state category used to apply visual states (Enabled, Focused, etc.)
    /// to this control's visual. Each concrete text box type provides its own category name
    /// so the correct set of states is applied at runtime.
    /// </summary>
    protected abstract string CategoryName { get; }

    int? maxLength;
    /// <summary>
    /// The maximum number of characters the user can enter. When set, typing, pasting, and
    /// programmatic text assignment are all truncated to this length. A value of <c>null</c>
    /// (the default) means no limit. This is equivalent to WPF's
    /// <c>TextBox.MaxLength</c>.
    /// To limit how many characters are <em>displayed</em> without restricting input,
    /// see <see cref="TextBox.MaxLettersToShow"/> instead.
    /// </summary>
    public int? MaxLength
    {
        get => maxLength;
        set
        {
            int? previous = maxLength;
            maxLength = value;
            TruncateTextToMaxLength();
            if (previous != value)
            {
                ReportFormsPropertyChanged();
            }
        }
    }

    /// <summary>
    /// Whether the text box is read-only. When <c>true</c>, the user cannot type, paste,
    /// delete, or otherwise modify the text, but can still select and copy.
    /// </summary>
    public bool IsReadOnly
    {
        get => _isReadOnly;
        set
        {
            if (_isReadOnly != value)
            {
                _isReadOnly = value;
                ReportFormsPropertyChanged();
            }
        }
    }

    bool _isReadOnly;

    /// <summary>
    /// Whether the caret is visible when <see cref="IsReadOnly"/> is <c>true</c>.
    /// Defaults to <c>false</c>.
    /// </summary>
    public bool IsCaretVisibleWhenReadOnly { get; set; }

    /// <summary>
    /// Whether pressing the tab key inserts a tab character. If true, then
    /// tab characters can be inserted and tab navigation (moving focus to the next control) is disabled.
    /// </summary>
    public bool AcceptsTab
    {
        get => _acceptsTab;
        set
        {
            if (_acceptsTab != value)
            {
                _acceptsTab = value;
                ReportFormsPropertyChanged();
            }
        }
    }

    bool _acceptsTab;

    /// <summary>
    /// Returns true if tab navigation is enabled. This is the inverse of <see cref="AcceptsTab"/>.
    /// </summary>
    public override bool IsTabNavigationEnabled => AcceptsTab == false;

    #endregion

    #region Events

    /// <summary>
    /// Raised when a controller button is pushed while the control is focused.
    /// </summary>
    public event Action<GamepadButton>? ControllerButtonPushed;
    /// <summary>
    /// Raised before new text is inserted (by typing or pasting). Set
    /// <see cref="RoutedEventArgs.Handled"/> to <c>true</c> to cancel the insertion.
    /// Similar to WPF's <c>PreviewTextInput</c>.
    /// </summary>
    public event Action<object, TextCompositionEventArgs>? PreviewTextInput;
    /// <summary>
    /// Raised when the <see cref="CaretIndex"/> changes.
    /// </summary>
    public event EventHandler? CaretIndexChanged;
    protected void RaiseCaretIndexChanged() => CaretIndexChanged?.Invoke(this, EventArgs.Empty);
    /// <summary>
    /// Raised when the selection (SelectionStart or SelectionLength) changes.
    /// </summary>
    public event EventHandler? SelectionChanged;
    protected void RaiseSelectionChanged() => SelectionChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>
    /// Raised when the user presses Enter while this control is focused and Enter does not add a line break:
    /// always for a <see cref="PasswordBox"/>, and for a <see cref="TextBox"/> when <see cref="AcceptsReturn"/>
    /// is <c>false</c>. Raised from the keyboard only; text added in code or by an on-screen keyboard does not
    /// raise it. The control keeps focus; the handler decides where focus goes.
    /// </summary>
    public event EventHandler? EditCommitted;

    /// <summary>
    /// Raised when the user presses Escape while this control is focused. Raised from the keyboard only. The
    /// control keeps focus and its text; the handler decides what to restore and where focus goes.
    /// </summary>
    public event EventHandler? EditCancelled;

    /// <summary>
    /// Whether Enter ends the edit (raises <see cref="EditCommitted"/>) rather than adding a line break.
    /// </summary>
    protected virtual bool EnterEndsEdit => !AcceptsReturn;

    // With no PreviewTextInput subscriber nothing can keep the args, so one instance is reused (#8675).
    private TextCompositionEventArgs? unobservedTextCompositionArgs;

    protected virtual TextCompositionEventArgs RaisePreviewTextInput(string newText)
    {
        if (PreviewTextInput == null)
        {
            unobservedTextCompositionArgs ??= new TextCompositionEventArgs(newText);
            unobservedTextCompositionArgs.Text = newText;
            unobservedTextCompositionArgs.Handled = false;
            return unobservedTextCompositionArgs;
        }

        var args = new TextCompositionEventArgs(newText);
        PreviewTextInput.Invoke(this, args);

        return args;
    }

    /// <summary>
    /// The parent input receiver for this control.
    /// </summary>
    public IInputReceiver? ParentInputReceiver =>
        this.GetParentInputReceiver();

    #endregion

    #region Initialize Methods

    public TextBoxBase() : base() { }

    public TextBoxBase(InteractiveGue visual) : base(visual) { }

    protected override void ReactToVisualChanged()
    {
        // A text box is always in exactly one line-mode state, so the new visual is put in the
        // state that matches this control's TextWrapping and AcceptsReturn, whatever it was authored in.
        UpdateStateForSingleOrMultiLine();

        RefreshInternalVisualReferences();



#if FRB
        Visual.Click += _ => this.HandleClick(this, EventArgs.Empty);
        Visual.Push += _ => this.HandlePush(this, EventArgs.Empty);
        Visual.RollOn += _ => this.HandleRollOn(this, EventArgs.Empty);
        Visual.RollOver += _ => this.HandleRollOver(this, EventArgs.Empty);
        Visual.DragOver += _ => this.HandleDrag(this, EventArgs.Empty);
        Visual.RollOff += _ => this.HandleRollOff(this, EventArgs.Empty);
#else
        Visual.Click += this.HandleClick;
        Visual.Push += this.HandlePush;
        Visual.RollOver += this.HandleRollOver;
        Visual.Dragging += this.HandleDrag;
#endif
        Visual.SizeChanged += HandleVisualSizeChanged;

        base.ReactToVisualChanged();

        // The box's text, not the visual's authored state, decides placeholder visibility.
        UpdatePlaceholderVisibility();

        // don't do this, the layout may not have yet been performed yet:
        //OffsetTextToKeepCaretInView();

        IsFocused = false;

        SyncCaretAndSelectionToVisual();
    }

    // The new visual shows its own text, so the caret and selection are clamped to it,
    // as OnTextChanged does for the caret, and then drawn on the new visual.
    private void SyncCaretAndSelectionToVisual()
    {
        int textLength = DisplayedText?.Length ?? 0;

        int oldSelectionLength = selectionLength;
        selectionStart = System.Math.Min(selectionStart, textLength);
        selectionLength = System.Math.Min(selectionLength, textLength - selectionStart);

        CaretIndex = System.Math.Min(caretIndex, textLength);
        UpdateToSelection();
        UpdateCaretVisibility();

        if (selectionLength != oldSelectionLength)
        {
            RaiseSelectionChanged();
        }
    }

    /// <summary>True while text is re-applied without being a new value (RefreshStyles, assigning the same password), so the selection stays.</summary>
    protected bool keepSelectionOnTextChange;

    /// <summary>
    /// Clears the selection after the text was replaced, as a TextBox in other UI frameworks does, so text
    /// set from code cannot leave a selection and its highlight over the new text, where the next typed
    /// character would replace all of it. Raises SelectionChanged only when a selection was cleared.
    /// </summary>
    protected void ClearSelectionAfterTextChange(int textLength)
    {
        if (keepSelectionOnTextChange)
        {
            return;
        }

        selectionStart = System.Math.Min(selectionStart, textLength);
        SelectionLength = 0;
    }

    /// <inheritdoc/>
    protected override void ReactToVisualRemoved()
    {
        base.ReactToVisualRemoved();

        // FRB1 only: these lambdas cannot be unsubscribed when the Visual is replaced, so the old
        // Visual keeps driving this control after a swap (see #6208). Not fixed until a FRB1 project needs it.
#if !FRB
        Visual.Click -= this.HandleClick;
        Visual.Push -= this.HandlePush;
        Visual.RollOver -= this.HandleRollOver;
        Visual.Dragging -= this.HandleDrag;
#endif
        Visual.SizeChanged -= HandleVisualSizeChanged;

        if (textComponent != null)
        {
            textComponent.PropertyChanged -= HandleTextComponentPropertyChanged;
        }
    }

    protected override void RefreshInternalVisualReferences()
    {
        // The new visual's text is authoritative; text set on the previous visual does not carry over.
        _textSetInCode.Clear();
        _placeholderSetInCode.Clear();

        RefreshNamedChildren();
    }

    // Each part is set up only when its instance changed: the text and caret move while the user types and scrolls,
    // so reading their resting positions again from the same instances would keep the scrolled ones.
    internal override void RefreshNamedChildren()
    {
        GraphicalUiElement foundText = base.Visual.GetGraphicalUiElementByName("TextInstance")
            ?? throw new Exception("Gum object must have an object called \"TextInstance\"");
        GraphicalUiElement foundCaret = base.Visual.GetGraphicalUiElementByName("CaretInstance")
            ?? throw new Exception("Gum object must have an object called \"CaretInstance\"");
        IFormsText foundCoreText = foundText.RenderableComponent as IFormsText
            ?? throw new Exception("The Text instance must be of type Text");

        if (textComponent != null)
        {
            textComponent.PropertyChanged -= HandleTextComponentPropertyChanged;
        }

        bool isTextNew = foundText != textComponent;
        if (isTextNew)
        {
            textComponent = foundText;
            coreTextObject = foundCoreText;
            // A text-input control edits characters, so the text it holds is shown literally, never parsed as BBCode (#8329).
            textComponent.SetProperty("IsBbCodeEnabled", false);
            OnCoreTextObjectAssigned();

            textComponent.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
            _textRestingX = textComponent.X;
            _textRestingY = textComponent.Y;
        }

        if (foundCaret != caretComponent)
        {
            caretComponent = foundCaret;
            caretComponent.X = 0;
            _caretSingleLineY = caretComponent.Y;
            _isCaretTurnedWithText = false;
        }

        // optional:
        GraphicalUiElement? foundSelection = base.Visual.GetGraphicalUiElementByName("SelectionInstance");
        if (foundSelection != selectionInstance)
        {
            RefreshSelectionInstance(foundSelection);
        }

        GraphicalUiElement? foundPlaceholder = base.Visual.GetGraphicalUiElementByName("PlaceholderTextInstance");
        placeholderTextObject = foundPlaceholder?.RenderableComponent as IFormsText;
        _placeholderSetInCode.MoveTo(ref placeholderComponent, foundPlaceholder);

        if (isTextNew)
        {
            // Before subscribing, so showing the text again is not reported as a change of it.
            ShowTextOnNewComponent();
        }
        textComponent!.PropertyChanged += HandleTextComponentPropertyChanged;
    }

    /// <summary>Puts the text the control holds on a text component it was not showing it on yet.</summary>
    private protected virtual void ShowTextOnNewComponent() => _textSetInCode.Restore(textComponent);

    private void RefreshSelectionInstance(GraphicalUiElement? found)
    {
        RemoveSelectionCopies();
        _selectionInstances.Clear();
        selectionTemplate = null;
        _isSelectionTurnedWithText = false;

        selectionInstance = found;
        if (selectionInstance != null)
        {
            _selectionInstanceYOffset = selectionInstance.Y;
            _selectionAuthoredRotation = selectionInstance.Rotation;
            _selectionInstances.Add(selectionInstance);
            RefreshTemplateFromSelectionInstance();
        }
    }

    /// <summary>Called once the text renderable exists, for values set before it did.</summary>
    protected virtual void OnCoreTextObjectAssigned()
    {
    }

    private void HandleTextComponentPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch(e.PropertyName)
        {
            case "Text":
#if !FRB
                if (GraphicalUiElement.IsReapplyingStyles && _hasSavedCaret)
                {
                    // Authored text can show here until ApplyRuntimeProperties, which reports a text that stays changed.
                    return;
                }
#endif
                OnTextChanged(this.coreTextObject.RawText);
                break;
            case "HorizontalAlignment":
            case nameof(GraphicalUiElement.Rotation):
                UpdateCaretPositionFromCaretIndex();
                UpdateToSelection();
                break;
        }
    }

    protected virtual void OnTextChanged(string? value)
    {

    }

    private void RefreshTemplateFromSelectionInstance()
    {
        if (selectionInstance != null)
        {
            // We need to do an if-check to support older FRB games that don't have this
            if (GraphicalUiElement.CloneRenderableFunction != null || selectionInstance?.RenderableComponent is ICloneable)
            { 
                selectionTemplate = selectionInstance.Clone();
            }

            RemoveSelectionCopies();
        }
    }

    // The first is the SelectionInstance itself; the rest were added by this control for more lines.
    private void RemoveSelectionCopies()
    {
        for (int i = _selectionInstances.Count - 1; i > 0; i--)
        {
            GraphicalUiElement toRemove = _selectionInstances[i];
            toRemove.Parent?.Children.Remove(toRemove);
            _selectionInstances.RemoveAt(i);
        }
    }


    #endregion

    #region Event Handler Methods

    private void HandleVisualSizeChanged(object? sender, EventArgs e)
    {
        OffsetTextToKeepCaretInView();
    }

    private void HandlePush(object? sender, EventArgs args)
    {
        // September 7, 2025
        // When pushing on a TextBox,
        // the selection can begin. Since
        // the TextBox selection is changing,
        // the TextBox should immediately receive
        // focus.
        InteractiveGue.CurrentInputReceiver = this;

        if (MainCursor.PrimaryDoublePush)
        {
            indexPushed = null;
            SetSelectionRange(0, DisplayedText?.Length ?? 0);
        }
        else
        {
            indexPushed = GetCaretIndexAtCursor();
            this.SelectionLength = 0;
            UpdateCaretIndexFromCursor();
        }
    }

    private void HandleClick(object? sender, EventArgs args)
    {
        InteractiveGue.CurrentInputReceiver = this;
    }

    SingleNextPushAction? _pushOffAction;

    private void QueuePushOff()
    {
        _pushOffAction ??= new SingleNextPushAction(this, HandlePushOff);
        _pushOffAction.Queue();
    }

    private void HandlePushOff()
    {
        // Another action run by this same push can have taken the focus already.
        if (!isFocused)
        {
            return;
        }

        // A push on a descendant (a suggestion list placed inside the TextBox, even outside its
        // bounds with RaiseChildrenEventsOutsideOfBounds) keeps focus.
        if (!GetIfIsOnThisOrChildVisual(MainCursor) &&
            timeFocused != InteractiveGue.CurrentGameTime &&
            LosesFocusWhenClickedOff)
        {
            IsFocused = false;
        }
        else
        {
            QueuePushOff();
        }
    }

#if FRB
    private void HandleRollOn(object? sender, EventArgs args)
    {
        UpdateState();
    }
#endif

    private void HandleRollOver(object? sender, EventArgs args)
    {
    }

    private void HandleDrag(object? sender, EventArgs args)
    {
        if (MainCursor.LastInputDevice == InputDevice.Mouse)
        {
            if (MainCursor.WindowPushed == this.Visual && indexPushed != null && MainCursor.PrimaryDown && !MainCursor.PrimaryDoublePush)
            {
                var currentIndex = GetCaretIndexAtCursor(out bool isAtEndOfWrappedLine);

                var minIndex = System.Math.Min(currentIndex, indexPushed.Value);

                var maxIndex = System.Math.Max(currentIndex, indexPushed.Value);

                // The caret follows the dragged end, so Shift+arrows then move that end.
                SetCaretIndexFromHit(currentIndex, isAtEndOfWrappedLine);
                SetSelectionRange(minIndex, maxIndex - minIndex);
            }
        }
        if (MainCursor.LastInputDevice == InputDevice.TouchScreen)
        {
            if (MainCursor.WindowPushed == this.Visual && MainCursor.PrimaryDown && textComponent.Parent != null)
            {
                var xChange = MainCursor.XChange / global::RenderingLibrary.ISystemManagers.Default.Renderer.Camera.Zoom;

                var newTextValue = System.Math.Max(textComponent.X + xChange, GetMinimumTextX());
                newTextValue = System.Math.Min(newTextValue, _textRestingX);

                var amountToShift = newTextValue - textComponent.X;
                textComponent.X += amountToShift;
                ShiftCaretXByPixels(amountToShift);
            }
        }
    }

#if FRB
    private void HandleRollOff(object? sender, EventArgs args)
    {
        UpdateState();
    }
#endif

    private void UpdateCaretIndexFromCursor()
    {
        int index = GetCaretIndexAtCursor(out bool isAtEndOfWrappedLine);

        SetCaretIndexFromHit(index, isAtEndOfWrappedLine);
    }

    // A hit past the end of a row whose end is the next line's start keeps the caret drawn on the hit row.
    private void SetCaretIndexFromHit(int index, bool isAtEndOfWrappedLine)
    {
        CaretIndex = index;
        if (isAtEndOfWrappedLine)
        {
            _isCaretAtEndOfWrappedLine = true;
            RefreshCaretAfterEdit();
        }
    }

    private int GetCaretIndexAtCursor() => GetCaretIndexAtCursor(out _);

    private int GetCaretIndexAtCursor(out bool isAtEndOfWrappedLine)
    {
        var cursorScreenX = MainCursor.XRespectingGumZoomAndBounds();
        var cursorScreenY = MainCursor.YRespectingGumZoomAndBounds();
        return GetCaretIndexAtPosition(cursorScreenX, cursorScreenY, out isAtEndOfWrappedLine);
    }

    // Internal for tests; otherwise this would be private. Exposes the
    // screen-coordinates -> caret-index hit-test used by mouse clicks.
    internal int GetCaretIndexAtPosition(float screenX, float screenY) =>
        GetCaretIndexAtPosition(screenX, screenY, out _);

    // isAtEndOfWrappedLine: the hit is past the end of a row whose end is the next line's start (see
    // _isCaretAtEndOfWrappedLine).
    private int GetCaretIndexAtPosition(float screenX, float screenY, out bool isAtEndOfWrappedLine)
    {
        isAtEndOfWrappedLine = false;
        TextHitTesting.UnrotatePoint(coreTextObject, ref screenX, ref screenY);

        var cursorOffset = screenX - this.textComponent.GetAbsoluteLeft();

        if (IsRenderedAsSingleLine)
        {
            return GetIndex(cursorOffset - GetLineXOffsetForHorizontalAlignment(DisplayedText ?? string.Empty), DisplayedText);
        }

        var topOfText = this.textComponent.GetAbsoluteTop() + VerticalAlignmentOffset;
        float yOffset = screenY - topOfText;

        int wrappedIndex = TextHitTesting.GetIndexInWrappedLines(
            coreTextObject.WrappedText,
            cursorOffset,
            yOffset,
            coreTextObject.GetDrawnLineTop,
            GetLineXOffsetForHorizontalAlignment,
            GetIndex);
        isAtEndOfWrappedLine = IsHitAtEndOfWrappedLine(wrappedIndex, yOffset);
        return WrappedToTextIndex(DisplayedText, wrappedIndex);
    }

    // Whether a hit at wrappedIndex, yOffset below the first line's top, is the end of a row whose end is the
    // next line's start: the hit index is that start, but the hit is above the next row.
    private bool IsHitAtEndOfWrappedLine(int wrappedIndex, float yOffset)
    {
        var lines = coreTextObject.WrappedText;
        int startOfNextLine = 0;
        for (int i = 0; i < lines.Count - 1; i++)
        {
            startOfNextLine += lines[i].Length;
            if (startOfNextLine >= wrappedIndex)
            {
                return startOfNextLine == wrappedIndex && EndsAtNextLineStart(i)
                    && yOffset < coreTextObject.GetDrawnLineTop(i + 1);
            }
        }
        return false;
    }

    // The same hit test as TextExtensions.GetCharacterIndexAtPosition, in TextHitTesting.GetIndexInLine.
    // Per-character advance comes from IFormsText.GetDrawnCharacterAdvance: the XNA-family Text reads it
    // allocation-free off the drawn BitmapFont (#3542); other backends measure a one-character string.
    private int GetIndex(float cursorOffset, string? textToUse) =>
        TextHitTesting.GetIndexInLine(textToUse, cursorOffset, coreTextObject.GetDrawnCharacterAdvance, coreTextObject.GetDrawnKerning);

    /// <summary>
    /// Handles special situations only like [LEFT, HOME, END, BACK (Backspace), RIGHT, UP, DOWN, DELETE, CTRL+C, CTRL+X, CTRL+V, CTRL+A]
    /// Data comes from the MonogameGum.Input.Keyboard.Activity() method earlier in the call stack, which gets the data from Monogame's Keyboard.GetState()
    /// </summary>
    /// <param name="key"></param>
    /// <param name="isShiftDown"></param>
    /// <param name="isAltDown"></param>
    /// <param name="isCtrlDown"></param>
    public void HandleKeyDown(Keys key, bool isShiftDown, bool isAltDown, bool isCtrlDown) =>
        HandleKeyDown(key, isShiftDown, isAltDown, isCtrlDown, isCommandDown: false);

    /// <summary>
    /// As <see cref="HandleKeyDown(Keys, bool, bool, bool)"/>, with the macOS Command key, which stands in for Ctrl
    /// in the clipboard and select-all shortcuts only. Word navigation and deletion stay on Ctrl.
    /// </summary>
    public void HandleKeyDown(Keys key, bool isShiftDown, bool isAltDown, bool isCtrlDown, bool isCommandDown)
    {
        var isShortcutDown = isCtrlDown || isCommandDown;
        //////////////////////////Early Out////////////////////////
        if (!isFocused) return;
        /////////////////////////End Early Out/////////////////////
        // A caret inside a CRLF (set from code) acts as the one before the break for the navigation keys, so
        // End there does not "move" and select the lone CR.
        if (key is Keys.Home or Keys.End or Keys.Up or Keys.Down or Keys.Left or Keys.Right)
        {
            SnapCaretToCharacterStart();
        }
        var oldIndex = caretIndex;
        bool wasAtEndOfWrappedLine = _isCaretAtEndOfWrappedLine;
        bool isEndingAtEndOfWrappedLine = false;

        switch (key)
        {
            case Keys.Left:
                // todo - extract this so that we can also use CTRL for shift and delete/backspace...
                if (selectionLength != 0 && isShiftDown == false)
                {
                    caretIndex = selectionStart;
                    SelectionLength = 0;
                }
                else if (caretIndex > 0)
                {
                    // Both WPF (and visual Studio) Move to the beginning of the
                    // current word. Discord works differently but we're going to
                    // match WPF behavior. For example:
                    // 12 34
                    // If the cursor is at 4, pressing left moves the cursor
                    // before the 3 but after the space.
                    caretIndex = isCtrlDown
                        ? GetPreviousWordStart(caretIndex)
                        : StepLeft(CaretStepText, caretIndex);
                }
                break;
            case Keys.Home:
                {
                    GetWrappedLineNumber(caretIndex, out int _, out int wrappedStartOfLine, out int _, _isCaretAtEndOfWrappedLine);
                    caretIndex = WrappedToTextIndex(DisplayedText, wrappedStartOfLine);
                }
                break;
            case Keys.End:
                {
                    if (string.IsNullOrEmpty(DisplayedText))
                    {
                        caretIndex = 0;
                    }
                    else
                    {
                        GetWrappedLineNumber(caretIndex, out int lineNumber, out int _, out int _, _isCaretAtEndOfWrappedLine);
                        if(lineNumber == coreTextObject.WrappedText.Count-1)
                        {
                            caretIndex = (DisplayedText?.Length ?? 0);
                        }
                        else
                        {
                            // A line ending in whitespace ends before it: before the space of a space-wrapped
                            // line, and before the '\n' (in Text, before the '\r' of a "\r\n") of a hard break.
                            // Any other line ends at the next line's start, drawn on this row through the flag.
                            var startOfNextLine = GetWrappedStartOfLine(lineNumber + 1);
                            isEndingAtEndOfWrappedLine = EndsAtNextLineStart(lineNumber);
                            caretIndex = WrappedToTextIndex(DisplayedText,
                                isEndingAtEndOfWrappedLine ? startOfNextLine : startOfNextLine - 1);
                        }
                    }
                }
                break;
            case Keys.Back:
                if (!IsReadOnly)
                {
                    HandleBackspace(isCtrlDown);
                }
                break;
            case Keys.Right:
                if (selectionLength != 0 && isShiftDown == false)
                {
                    caretIndex = selectionStart + selectionLength;
                    SelectionLength = 0;
                }
                else if (caretIndex < (DisplayedText?.Length ?? 0))
                {
                    // Ctrl matches Visual Studio: go to the start of the next word.
                    caretIndex = isCtrlDown
                        ? GetNextWordStart(caretIndex)
                        : StepRight(CaretStepText, caretIndex);
                }
                break;
            case Keys.Up:
                MoveCursorUpOneLine();
                break;
            case Keys.Down:
                MoveCursorDownOneLine();
                break;
            case Keys.Delete:
                if (!IsReadOnly)
                {
                    if (caretIndex < (DisplayedText?.Length ?? 0) || selectionLength > 0)
                    {
                        HandleDelete(isCtrlDown);
                    }
                }
                break;
            case Keys.C:
                    
                if (isShortcutDown)
                {
                    HandleCopy();
                }
                break;
            case Keys.X:
                if (!IsReadOnly)
                {
                    if (isShortcutDown)
                    {
                        HandleCut();
                    }
                }
                break;
            case Keys.V:
                if (!IsReadOnly)
                {
                    if (isShortcutDown)
                    {
                        SnapCaretToCharacterStart();
                        HandlePaste();
                    }
                }
                break;
            case Keys.A:

                if(isShortcutDown)
                {
                    SelectAll();
                }
                break;
            case Keys.Enter:
                // Raised here, not from HandleCharEntered: the key path is gated on focus and runs once per press.
                if (EnterEndsEdit)
                {
                    EditCommitted?.Invoke(this, EventArgs.Empty);
                }
                break;
            case Keys.Escape:
                EditCancelled?.Invoke(this, EventArgs.Empty);
                break;
        }


        // Without Shift, Home and End collapse a selection even when the caret is already at the
        // line's edge, like Left and Right do.
        if (oldIndex == caretIndex && !isShiftDown && key is Keys.Home or Keys.End && selectionLength != 0)
        {
            SelectionLength = 0;
        }

        if (key == Keys.End)
        {
            _isCaretAtEndOfWrappedLine = isEndingAtEndOfWrappedLine;
        }
        // Up and Down set or clear it themselves.
        else if (oldIndex != caretIndex && key is not (Keys.Up or Keys.Down))
        {
            _isCaretAtEndOfWrappedLine = false;
        }

        if (oldIndex != caretIndex)
        {
            UpdateToCaretChanged(oldIndex, caretIndex, isShiftDown);
            RefreshCaretAfterEdit();
            CaretIndexChanged?.Invoke(this, EventArgs.Empty);
        }
        else if (wasAtEndOfWrappedLine != _isCaretAtEndOfWrappedLine)
        {
            // Same index, other row.
            RefreshCaretAfterEdit();
        }

#if !FRB
        RaiseKeyDown((Gum.Forms.Input.Keys)(int)key);
#endif
    }

    private void MoveCursorUpOneLine() => MoveCaretToAdjacentLine(-1);

    private void MoveCursorDownOneLine() => MoveCaretToAdjacentLine(1);

    // Works in the text's own unrotated frame: the caret keeps its x offset from the text's left
    // edge and moves to the middle of the adjacent line, so rotation never enters the math (#6607).
    private void MoveCaretToAdjacentLine(int direction)
    {
        GetWrappedLineNumber(caretIndex, out int lineNumber, out _, out int relativeIndexOnLine, _isCaretAtEndOfWrappedLine);
        var lines = coreTextObject.WrappedText;
        int targetLine = lineNumber + direction;

        if (lineNumber <= 0 && direction < 0)
        {
            CaretIndex = 0;
        }
        else if (lineNumber >= lines.Count - 1 && direction > 0)
        {
            CaretIndex = DisplayedText?.Length ?? 0;
        }
        else
        {
            float caretXOffset = 0;
            if (lineNumber >= 0)
            {
                string line = lines[lineNumber];
                caretXOffset = GetDrawnCaretOffsetInLine(line, relativeIndexOnLine)
                    + GetLineXOffsetForHorizontalAlignment(line);
            }
            float targetTop = coreTextObject.GetDrawnLineTop(targetLine);
            float targetMiddle = (targetTop + coreTextObject.GetDrawnLineTop(targetLine + 1)) / 2.0f;
            int wrappedIndex = TextHitTesting.GetIndexInWrappedLines(
                lines,
                caretXOffset,
                targetMiddle,
                coreTextObject.GetDrawnLineTop,
                GetLineXOffsetForHorizontalAlignment,
                GetIndex);
            // Landing after the last character of the target line keeps the caret on that row, as End does.
            SetCaretIndexFromHit(WrappedToTextIndex(DisplayedText, wrappedIndex),
                IsHitAtEndOfWrappedLine(wrappedIndex, targetMiddle));
        }
    }

    // Whether the end of a wrapped line is the next line's start, an index drawn on the next row unless
    // _isCaretAtEndOfWrappedLine says otherwise. A line ending in whitespace (a space-wrapped line, a hard
    // break) has its end before that whitespace instead.
    private bool EndsAtNextLineStart(int lineNumber)
    {
        var lines = coreTextObject.WrappedText;
        if (lineNumber < 0 || lineNumber >= lines.Count - 1)
        {
            return false;
        }
        string line = lines[lineNumber];
        return line.Length > 0 && !char.IsWhiteSpace(line[line.Length - 1]);
    }

    protected virtual void HandleCopy()
    {

    }

    protected virtual void HandleCut()
    {

    }

    protected virtual void HandlePaste()
    {

    }

    protected virtual void UpdateToCaretChanged(int oldIndex, int newIndex, bool isShiftDown)
    {
        if (isShiftDown)
        {
            var change = oldIndex - newIndex;

            if (SelectionLength == 0)
            {
                SetSelectionRange(System.Math.Min(oldIndex, newIndex), System.Math.Abs(oldIndex - newIndex));
            }
            else
            {
                int leftMost = 0;
                int rightMost = 0;
                if (oldIndex == selectionStart)
                {
                    leftMost = System.Math.Min(selectionStart + selectionLength, newIndex);
                    rightMost = System.Math.Max(selectionStart + selectionLength, newIndex);
                }
                else
                {
                    leftMost = System.Math.Min(selectionStart, newIndex);
                    rightMost = System.Math.Max(selectionStart, newIndex);
                }

                SetSelectionRange(leftMost, rightMost - leftMost);
            }
        }
        else
        {
            SelectionLength = 0;
        }
    }

    // Sets both values and always redraws. Assigning the field and then SelectionLength skips the
    // redraw when the length is unchanged but the start moved, which leaves the old rectangles.
    private void SetSelectionRange(int start, int length)
    {
        int oldStart = selectionStart;
        int oldLength = selectionLength;
        selectionStart = start;
        SelectionLength = length;
        if (selectionLength == oldLength && selectionStart != oldStart)
        {
            UpdateToSelection();
        }
    }

    public abstract void HandleBackspace(bool isCtrlDown = false);

    protected abstract void HandleDelete(bool isCtrlDown = false);

    public abstract void HandleCharEntered(char character);

    /// <summary>
    /// Whether <paramref name="character"/> adds text (and so replaces a selection). Backspace, delete and escape
    /// are handled by <see cref="HandleKeyDown(Keys, bool, bool, bool)"/>, and Enter adds nothing unless it adds a
    /// line break, so none of them may edit the text or the selection from <see cref="HandleCharEntered"/>.
    /// </summary>
    protected bool CharacterAddsText(char character)
    {
        if (character == '\b' || character == (char)127 || character == (char)27)
        {
            return false;
        }
        return !((character == '\r' || character == '\n') && EnterEndsEdit);
    }

    // Typed input arrives one char at a time, so an emoji comes as its two surrogate halves (#8948).
    private char? pendingHighSurrogate;

    // A half held across focus loss or a text set from code would pair with an unrelated low half later.
    private protected void ClearPendingTypedCharacter() => pendingHighSurrogate = null;

    /// <summary>
    /// Combines a typed char with the one before it so that a surrogate pair is entered once, as one character.
    /// Returns false while a high surrogate waits for its low half, and for a half without its partner, which
    /// is dropped: it is not a character, and stored alone it would make the text invalid UTF-16.
    /// </summary>
    private protected bool TryCombineTypedCharacter(char character, out string typedText)
    {
        char? highSurrogate = pendingHighSurrogate;
        pendingHighSurrogate = null;
        typedText = "";

        if (char.IsHighSurrogate(character))
        {
            pendingHighSurrogate = character;
            return false;
        }
        if (char.IsLowSurrogate(character))
        {
            if (highSurrogate == null)
            {
                return false;
            }
            typedText = new string(new[] { highSurrogate.Value, character });
            return true;
        }
        typedText = character.ToString();
        return true;
    }

    public void OnFocusUpdatePreview(RoutedEventArgs args)
    {
    }

    public void OnFocusUpdate()
    {
        if (textComponent != null && textComponent.GetAbsoluteRotation() != _placedTextAbsoluteRotation)
        {
            UpdateCaretPositionFromCaretIndex();
            // Placing writes the values the caret already has, which does not re-run its layout, so
            // the ancestor's turn would not reach its drawn position.
            caretComponent.UpdateLayout();
            UpdateToSelection();
        }

        var gamepads = FrameworkElement.GamePadsForUiControl;

        for (int i = 0; i < gamepads.Count; i++)
        {
            var gamepad = gamepads[i];

            HandleGamepadNavigation(gamepad);

            if (IsEnabled && gamepad.ButtonPushed(GamepadButton.A))
            {
#if FRB
                this.Visual.CallClick();
#else
                this.Visual.CallClick(gamepad);
#endif

                ControllerButtonPushed?.Invoke(GamepadButton.A);
            }

        }

#if FRB
        var genericGamepads = GuiManager.GenericGamePadsForUiControl;
        for (int i = 0; i < genericGamepads.Count; i++)
        {
            var gamepad = genericGamepads[i];

            HandleGamepadNavigation(gamepad);

            var inputDevice = gamepad as IInputDevice;

            if (inputDevice.DefaultConfirmInput.WasJustPressed)
            {
                this.Visual.CallClick();

                ControllerButtonPushed?.Invoke(Xbox360GamePad.Button.A);
            }
        }
#endif

#if !FRB
        base.HandleKeyboardFocusUpdate();
#endif

        FocusUpdate?.Invoke(this);

#if !FRB
        InlineTextInput?.CopyToField(this);
#endif
    }

    public void OnGainFocus()
    {
        IsFocused = true;
    }

    [Obsolete("Use OnLoseFocus instead")]
    public void LoseFocus() => OnLoseFocus();

    public void OnLoseFocus()
    {
        IsFocused = false;
    }

    /// <summary>
    /// Performs key actions based on the keyboard input gathered during Keyboard.cs's Activity() method
    /// </summary>
    /// <param name="keyboard">State of keyboard from TextInput and Keyboard.GetKeys</param>
    public void DoKeyboardAction(IInputReceiverKeyboard keyboard)
    {
#if !FRB
        ReceiveInput();

        InlineTextInput?.CopyToControl(this);

        // A disabled control can hold focus (AllowFocusWhenDisabled) but does not take typing.
        if (!IsEnabled)
        {
            return;
        }

        var shift = keyboard.IsShiftDown;
        var ctrl = keyboard.IsCtrlDown;
        var command = keyboard.IsCommandDown;
        var alt = keyboard.IsAltDown;




        // This allocates. We could potentially make this return 
        // an IList or List. That's a breaking change for a tiny amount
        // of allocation....what to do....

        // Handle all the special situations only based on Keyboard.GetState
        //   Situations: LEFT, HOME, END, BACK (Backspace), RIGHT, UP, DOWN, DELETE, CTRL+C, CTRL+X, CTRL+V, CTRL+A
        foreach (Keys key in keyboard.KeysTyped)
        {
            HandleKeyDown(key, shift, alt, ctrl, command);
        }

        // String of letters typed and captured via the TextInput() Monogame event
        var stringTyped = keyboard.GetStringTyped();

        // Command+letter is a shortcut on macOS and never types text. Ctrl is not filtered because
        // AltGr arrives as Ctrl+Alt on Windows and types real characters.
        if (stringTyped != null && !command)
        {
            for (int i = 0; i < stringTyped.Length; i++)
            {
                // If a \t character is here it could be from..
                // * pressing tab
                // * repeat rate tab
                // * paste
                // If AcceptsTab is false, we should ignore tabs altogether
                // Maybe in the future we can inspect if it was pasted but this
                // is trickier because we are relying on the Windows implementation.
                // receiver could get nulled out by itself when something like enter is pressed
                var character = stringTyped[i];
                if(character != '\t' || AcceptsTab)
                {
                    HandleCharEntered(character);
                }
            }
        }
#endif
    }

    public void ReceiveInput()
    {
    }
#endregion

    #region UpdateTo Methods

    // Only text and a placeholder assigned through the property (code, binding, or user input)
    // are restored after RefreshStyles; ones the Visual authored are re-applied from the
    // Visual's state instead.
    internal CodeAssignedText _textSetInCode;
    private CodeAssignedText _placeholderSetInCode;

    private protected override LocalizedTextProperty? GetLocalizedTextProperty(string propertyName) =>
        propertyName == nameof(Placeholder)
            ? new LocalizedTextProperty(_placeholderSetInCode, placeholderComponent, SetPlaceholderNoTranslate)
            : null;

    private float _keptTextX;
    private float _keptTextY;

    private protected override void KeepOwnPartValues()
    {
        base.KeepOwnPartValues();
        _keptTextX = textComponent.X;
        _keptTextY = textComponent.Y;
    }

    private protected override void PutBackOwnPartValues()
    {
        // The project's resting place, unless this visual has none and still holds the scrolled one.
        float restingX = textComponent.X == _keptTextX ? _textRestingX : textComponent.X;
        float restingY = textComponent.Y == _keptTextY ? _textRestingY : textComponent.Y;

        base.PutBackOwnPartValues();

        // Scrolled as far from it as before.
        textComponent.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
        textComponent.X = restingX + _keptTextX - _textRestingX;
        textComponent.Y = restingY + _keptTextY - _textRestingY;
        _textRestingX = restingX;
        _textRestingY = restingY;
    }

    internal override void PlaceOwnPartsAgain()
    {
        base.PlaceOwnPartsAgain();
        UpdateCaretPositionFromCaretIndex();
        UpdateToSelection();
    }

    private bool _hasSavedCaret;
    private string? _savedRawText;
    private int _savedCaretIndex;
    private int _savedSelectionLength;

    /// <inheritdoc/>
    public override void SaveRuntimeProperties()
    {
        _savedCaretIndex = caretIndex;
        _savedSelectionLength = selectionLength;
        _savedRawText = coreTextObject?.RawText;
        _hasSavedCaret = true;
        base.SaveRuntimeProperties();
    }

    /// <inheritdoc/>
    public override void ApplyRuntimeProperties()
    {
        _placeholderSetInCode.Restore(placeholderComponent);

        if (_hasSavedCaret && coreTextObject != null)
        {
            keepSelectionOnTextChange = true;
            try
            {
                _textSetInCode.Restore(textComponent);
                _hasSavedCaret = false;
#if !FRB
                if (GraphicalUiElement.IsReapplyingStyles && coreTextObject.RawText != _savedRawText)
                {
                    OnTextChanged(coreTextObject.RawText);
                }
#endif
            }
            finally
            {
                keepSelectionOnTextChange = false;
            }
            caretIndex = System.Math.Min(_savedCaretIndex, DisplayedText?.Length ?? 0);
            selectionLength = _savedSelectionLength;

            // UpdateToIsFocused calls UpdateState which re-applies categorical
            // state — must run first so placeholder/selection updates aren't undone
            UpdateToIsFocused();
            UpdatePlaceholderVisibility();
            UpdateToSelection();
        }
        _hasSavedCaret = false;
        base.ApplyRuntimeProperties();
    }

    public override void UpdateState()
    {
        var cursor = MainCursor;

        if (IsEnabled == false)
        {
            Visual.SetProperty(CategoryName, DisabledStateName);
        }
        else if (IsFocused)
        {
            // todo - need to unify this by using
            // Focused instead of Selected. Will need
            // to do a gradual migration by checking which
            // state exists and setting the proper state...
            Visual.SetProperty(CategoryName, SelectedStateName);
            // Update June 15, 2025:
            // FocusedStateName is the
            // proper state, but we need
            // to respect old setups that 
            // still use selected, so we'll
            // set both.
            Visual.SetProperty(CategoryName, FocusedStateName);
        }
        // A render-only host (SkiaGum) has no cursor, so nothing can hover the text box there.
        else if (cursor != null && cursor.LastInputDevice != InputDevice.TouchScreen && Visual.EffectiveManagers != null
            && GetIfIsOnThisOrChildVisual(cursor))
        {
            Visual.SetProperty(CategoryName, HighlightedStateName);
        }
        else
        {
            Visual.SetProperty(CategoryName, EnabledStateName);
        }
    }

    public int GetAbsoluteCharacterIndexForLine(int lineNumber) =>
        WrappedToTextIndex(DisplayedText, GetWrappedStartOfLine(lineNumber));

    // Start of the line as an index into the wrapped text (see WrappedToTextIndex).
    private int GetWrappedStartOfLine(int lineNumber)
    {
        int absoluteIndex = 0;

        for(int i = 0; i < lineNumber && i < coreTextObject.WrappedText.Count; i++)
        {
            absoluteIndex += coreTextObject.WrappedText[i].Length;
        }
        return absoluteIndex;
    }

    // The wrapped text has "\r\n" collapsed to "\n", so an index into Text (CaretIndex, SelectionStart)
    // is not an index into the wrapped lines when Text has a CRLF. These two convert between them. A
    // position between the '\r' and '\n' maps to the position before the break.
    internal static int TextToWrappedIndex(string? text, int textIndex)
    {
        if (text == null) return textIndex;
        int removed = 0;
        int end = System.Math.Min(textIndex, text.Length);
        for (int i = 0; i < end; i++)
        {
            if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
            {
                removed++;
            }
        }
        return textIndex - removed;
    }

    internal static int WrappedToTextIndex(string? text, int wrappedIndex)
    {
        if (text == null) return wrappedIndex;
        int textIndex = 0;
        int wrapped = 0;
        while (wrapped < wrappedIndex && textIndex < text.Length)
        {
            textIndex += text[textIndex] == '\r' && textIndex + 1 < text.Length && text[textIndex + 1] == '\n' ? 2 : 1;
            wrapped++;
        }
        return textIndex + System.Math.Max(0, wrappedIndex - wrapped);
    }

    // A "\r\n" and a surrogate pair (an emoji) are each one character stored as two chars. Every caret
    // step, delete and click lands on the edges of those pairs, never between the halves. Indexes stay
    // UTF-16 indexes. Grapheme clusters (flags, ZWJ sequences, combining marks) are not handled yet.
    internal static bool IsSurrogatePairAt(string text, int index) =>
        TextHitTesting.IsSurrogatePairAt(text, index);

    // True when index is between the two halves of a "\r\n" or of a surrogate pair.
    internal static bool IsInsideCharacter(string? text, int index) =>
        text != null && index > 0 && index < text.Length &&
        ((text[index - 1] == '\r' && text[index] == '\n') || IsSurrogatePairAt(text, index - 1));

    // One caret step left or right moves over a whole character.
    internal static int StepLeft(string? text, int index)
    {
        int result = index - 1;
        return IsInsideCharacter(text, result) ? result - 1 : result;
    }

    internal static int StepRight(string? text, int index)
    {
        int result = index + 1;
        return IsInsideCharacter(text, result) ? result + 1 : result;
    }

    // Where a backward delete (Backspace, Ctrl+Backspace) ends: the caret, or the end of the character it is inside.
    internal static int GetBackspaceEnd(string? text, int caretIndex) =>
        IsInsideCharacter(text, caretIndex) ? caretIndex + 1 : caretIndex;

    // A caret inside a character (set from code) moves to the start of it before an edit that inserts, so
    // typing and pasting never split the character. Navigation keys do the same.
    protected void SnapCaretToCharacterStart()
    {
        if (IsInsideCharacter(CaretStepText, caretIndex))
        {
            caretIndex--;
        }
    }

    // The part of the text Backspace removes with no selection: the whole character before the caret.
    // A caret between the halves of a character (a programmatic CaretIndex) removes that character.
    internal static (int Start, int Length) GetBackspaceRange(string? text, int caretIndex)
    {
        int end = GetBackspaceEnd(text, caretIndex);
        int start = StepLeft(text, end);
        return (start, end - start);
    }

    // The part of the text Delete removes with no selection: the whole character after the caret.
    internal static (int Start, int Length) GetDeleteRange(string? text, int caretIndex)
    {
        int start = IsInsideCharacter(text, caretIndex) ? caretIndex - 1 : caretIndex;
        return (start, StepRight(text, start) - start);
    }

    // Delete removes one character; Ctrl+Delete removes up to the start of the next word, the Ctrl+Right target.
    internal (int Start, int Length) GetDeleteRange(string? text, int caretIndex, bool isCtrlDown)
    {
        var (start, length) = GetDeleteRange(text, caretIndex);
        return isCtrlDown ? (start, GetNextWordStart(start) - start) : (start, length);
    }

    // Widens a selection so neither edge is between the halves of a character.
    private static void ExpandToWholeCharacters(string? text, ref int start, ref int length)
    {
        if (IsInsideCharacter(text, start))
        {
            start--;
            length++;
        }
        if (IsInsideCharacter(text, start + length))
        {
            length++;
        }
    }

    // The selected range of text with neither edge between the halves of a character. Selection delete,
    // Copy and Cut all read the selection through it, so what is copied is what is removed.
    internal static (int Start, int Length) GetWholeCharacterSelection(string? text, int selectionStart, int selectionLength)
    {
        int textLength = text?.Length ?? 0;
        // Intersect [selectionStart, selectionStart + selectionLength) with the text; never shift it.
        int end = System.Math.Min(textLength, selectionStart + selectionLength);
        int start = System.Math.Max(0, System.Math.Min(selectionStart, textLength));
        int length = System.Math.Max(0, end - start);
        ExpandToWholeCharacters(text, ref start, ref length);
        return (start, length);
    }

    // The length to keep when cutting text to maxLength: a surrogate pair is dropped whole, not halved.
    internal static int GetTruncatedLength(string text, int maxLength) =>
        maxLength > 0 && IsSurrogatePairAt(text, maxLength - 1) ? maxLength - 1 : maxLength;

    /// <summary>
    /// The text the caret steps over. It is the displayed text, except where that is a mask (PasswordBox)
    /// that does not show which characters are two chars.
    /// </summary>
    protected virtual string? CaretStepText => DisplayedText;

    /// <summary>
    /// Returns the line number, start of the line, and relative index into the line given an absolute character index
    /// </summary>
    /// <param name="absoluteCharacterIndex">The absolute character index, where 0 is the first character in the entire text box.</param>
    /// <param name="lineNumber">The line number containing the arugment character index.</param>
    /// <param name="absoluteStartOfLine">The index of the first character in the argument lineNumber.</param>
    /// <param name="relativeIndexOnLine">The relative index in the line, where 0 is the first character in the line.</param>
    public void GetLineNumber(int absoluteCharacterIndex, out int lineNumber, out int absoluteStartOfLine, out int relativeIndexOnLine)
    {
        GetWrappedLineNumber(absoluteCharacterIndex, out lineNumber, out int wrappedStartOfLine, out relativeIndexOnLine);
        absoluteStartOfLine = WrappedToTextIndex(DisplayedText, wrappedStartOfLine);
    }

    // As GetLineNumber, but absoluteStartOfLine is an index into the wrapped lines, which is what
    // relativeIndexOnLine and the line strings are measured in. A CRLF in Text is one character there.
    // isAtEndOfWrappedLine keeps an index at the end of a line on that line instead of moving it to the start
    // of the next one (see _isCaretAtEndOfWrappedLine).
    private void GetWrappedLineNumber(int absoluteCharacterIndex, out int lineNumber, out int absoluteStartOfLine, out int relativeIndexOnLine,
        bool isAtEndOfWrappedLine = false)
    {
        absoluteCharacterIndex = TextToWrappedIndex(DisplayedText, absoluteCharacterIndex);

        // This is a copy of the method in TextExtensions.cs, but since that
        // requires a Text and not an IText, that can't be referenced here.
        // Doing so would require a little more refactoring. If this method 
        // changes, make the change in TextExtensions, or clean it up.

        lineNumber = 0;
        relativeIndexOnLine = absoluteCharacterIndex;
        absoluteStartOfLine = 0;

        for (int i = 0; i < coreTextObject.WrappedText.Count; i++)
        {
            var currentLine = coreTextObject.WrappedText[i];
            var lineLength = currentLine.Length;
            if (relativeIndexOnLine <= lineLength)
            {
                var shouldShowFirstOfNextLine =
                    // If we're at the very end of the line,
                    relativeIndexOnLine == lineLength &&
                    // the last character is whitespace,
                    currentLine.Length > 0 &&
                    // we have another line
                    lineNumber < coreTextObject.WrappedText.Count - 1 &&
                    // and the first letter on the next line is not whitespace
                    coreTextObject.WrappedText[lineNumber + 1].Length > 0 && !char.IsWhiteSpace(coreTextObject.WrappedText[lineNumber + 1][0]);

                if (!shouldShowFirstOfNextLine && lineLength > 0 && relativeIndexOnLine == lineLength && global::RenderingLibrary.Graphics.MandatoryLineBreak.IsBreak(currentLine[lineLength - 1]))
                {
                    shouldShowFirstOfNextLine = true;
                }

                if (shouldShowFirstOfNextLine && !isAtEndOfWrappedLine)
                {
                    relativeIndexOnLine -= lineLength;
                    absoluteStartOfLine += lineLength;
                    lineNumber++;
                }
                break;
            }
            else
            {
                absoluteStartOfLine += lineLength;
                relativeIndexOnLine -= lineLength;
                lineNumber++;
            }
        }

        lineNumber = System.Math.Min(lineNumber, coreTextObject.WrappedText.Count - 1);
    }

    /// <summary>
    /// Recomputes the caret position from <see cref="caretIndex"/> and then shifts the
    /// text/caret pair to keep the caret inside the visible region. Call after any edit
    /// that changes the displayed text or caret position outside of the
    /// <see cref="CaretIndex"/> setter (which already does this internally).
    /// </summary>
    protected void RefreshCaretAfterEdit()
    {
        UpdateCaretPositionFromCaretIndex();
        OffsetTextToKeepCaretInView();
    }

    protected void UpdateCaretPositionFromCaretIndex()
    {
        UndoCaretTurnWithText();
        _placedTextAbsoluteRotation = textComponent.GetAbsoluteRotation();

        if (IsRenderedAsSingleLine)
        {
            // make sure we measure a valid string
            var stringToMeasure = DisplayedText ?? "";

            SetXCaretPositionForLine(stringToMeasure, caretIndex);
            // Only the multi-line placement writes the caret's Y; a box that was multi-line keeps that
            // Y unless it is put back, which floats the caret above the text (#7497).
            caretComponent.Y = _caretSingleLineY;
        }
        else
        {
            GetWrappedLineNumber(caretIndex, out int lineNumber, out int _, out int relativeIndexOnLine, _isCaretAtEndOfWrappedLine);

            // A wrapped line exists only once there is text on it, so in the moment after
            // typing the space that ends a line there is no next line for the caret to move
            // to: it stays at the end of the current one, which puts it just outside the
            // clipped text area until the next character arrives. Considered and left as-is
            // -- no user has reported it, and it isn't settled that moving the caret down
            // early is what a text box should do. Revisit if it ever comes up (issue #4399).

            if (lineNumber == -1)
            {
                SetXCaretPositionForLine(string.Empty, 0);
            }
            else
            {
                SetXCaretPositionForLine(coreTextObject.WrappedText[lineNumber], relativeIndexOnLine);
            }


            float caretY = GetCenterOfYForLinePixelsFromSmall(
                // lineNumber can be -1, so treat it as 0 if so:
                System.Math.Max(0, lineNumber));

            caretComponent.Y = ResolveLineYForComponent(caretY, caretComponent);
        }

        TurnCaretWithText();
    }

    private void UndoCaretTurnWithText()
    {
        if (!_isCaretTurnedWithText)
        {
            return;
        }
        _isCaretTurnedWithText = false;

        // A value changed since the turn (a state applied, multi-line placement) is new and is kept.
        if (caretComponent.Y == _caretTurnedY)
        {
            caretComponent.Y = _caretUnturnedY;
        }
        if (caretComponent.Rotation == _caretTurnedRotation)
        {
            caretComponent.Rotation = _caretUnturnedRotation;
        }
    }

    private void TurnCaretWithText()
    {
        if (textComponent.Rotation == 0)
        {
            return;
        }

        _caretUnturnedY = caretComponent.Y;
        _caretUnturnedRotation = caretComponent.Rotation;
        TurnWithText(caretComponent, _caretUnturnedRotation);
        _caretTurnedY = caretComponent.Y;
        _caretTurnedRotation = caretComponent.Rotation;
        _isCaretTurnedWithText = true;
    }

    /// <summary>
    /// Turns <paramref name="element"/>, placed as if the text were not rotated, about the text's
    /// origin by the text's own rotation, the way the renderer turns the glyphs. The turn is done in
    /// the text's parent, so an element parented elsewhere is carried into that frame and back.
    /// </summary>
    private void TurnWithText(GraphicalUiElement element, float unturnedRotation)
    {
        float rotation = textComponent.Rotation;
        var textParent = textComponent.EffectiveParentGue;
        var elementParent = element.EffectiveParentGue;
        float textParentWidth = textParent?.AbsoluteWidth ?? GraphicalUiElement.CanvasWidth;
        float textParentHeight = textParent?.AbsoluteHeight ?? GraphicalUiElement.CanvasHeight;
        float elementParentWidth = elementParent?.AbsoluteWidth ?? GraphicalUiElement.CanvasWidth;
        float elementParentHeight = elementParent?.AbsoluteHeight ?? GraphicalUiElement.CanvasHeight;
        (float shiftX, float shiftY) = GetParentOriginInTextParent(element);
        const global::Gum.Converters.GeneralUnitType pixels = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;

        float pivotX = ConvertPositionOrKeep(textComponent.X, textComponent.XUnits, pixels, textParentWidth, isX: true);
        float pivotY = ConvertPositionOrKeep(textComponent.Y, textComponent.YUnits, pixels, textParentHeight, isX: false);
        float elementX = ConvertPositionOrKeep(element.X, element.XUnits, pixels, elementParentWidth, isX: true) + shiftX;
        float elementY = ConvertPositionOrKeep(element.Y, element.YUnits, pixels, elementParentHeight, isX: false) + shiftY;
        float offsetX = elementX - pivotX;
        float offsetY = elementY - pivotY;

        // Counterclockwise on screen (y down), as GraphicalUiElement rotates.
        double radians = rotation * System.Math.PI / 180;
        float cos = (float)System.Math.Cos(radians);
        float sin = (float)System.Math.Sin(radians);
        float turnedX = pivotX + offsetX * cos + offsetY * sin;
        float turnedY = pivotY - offsetX * sin + offsetY * cos;

        element.X = ConvertPositionOrKeep(turnedX - shiftX, pixels, element.XUnits, elementParentWidth, isX: true);
        element.Y = ConvertPositionOrKeep(turnedY - shiftY, pixels, element.YUnits, elementParentHeight, isX: false);
        element.Rotation = unturnedRotation + rotation;
    }

    private void UpdateToIsFocused() => UpdateToIsFocused(wasFocused: isFocused);

    private void UpdateToIsFocused(bool wasFocused, bool refusedFocus = false)
    {
        UpdateCaretVisibility();

        if(caretComponent.Visible)
        {
            UpdateCaretPositionFromCaretIndex();
        }

        UpdateState();

        if (isFocused)
        {
            QueuePushOff();

            if (InteractiveGue.CurrentInputReceiver != this)
            {
                InteractiveGue.CurrentInputReceiver = this;
            }
            TryShowNativeKeyboard();

            // FRB1 (FlatRedBall) ships its own Android keyboard helper and uses these calls
            // to drive it. The MonoGameGum Android path is handled inside TryShowNativeKeyboard /
            // TryHideNativeKeyboard via our own Keyboard.Android.cs partial (ported from FRB),
            // so this FRB-only block is kept but not used by the MonoGameGum build.
#if ANDROID && FRB
            FlatRedBall.Input.InputManager.Keyboard.ShowKeyboard();
#endif
        }
        else
        {
            _pushOffAction?.Cancel();

            if (InteractiveGue.CurrentInputReceiver == this)
            {
                InteractiveGue.CurrentInputReceiver = null;
            }

            // wasFocused (captured before base.IsFocused mutated the field) distinguishes a
            // real focus-loss transition from a same-value "IsFocused = false" no-op — e.g.
            // the one the constructor issues to establish the initial visual state. Without
            // this, every new TextBox spuriously dismissed whatever keyboard some other
            // already-focused control had open. It also sidesteps the base FrameworkElement.
            // IsFocused setter already having cleared CurrentInputReceiver by this point, which
            // is why this used to be (incorrectly) gated on "CurrentInputReceiver == this".
            if (wasFocused || refusedFocus)
            {
                TryHideNativeKeyboard();
#if ANDROID && FRB
                FlatRedBall.Input.InputManager.Keyboard.HideKeyboard();
#endif
            }

            // Vic says - why do we need to deselect when it loses focus? It could stay selected
            //SelectionLength = 0;
        }
    }

    /// <summary>
    /// Applies text that came back from the native on-screen keyboard dialog. Called on the
    /// game loop thread (marshaled through <c>GumService.Default.DeferredQueue</c>), so
    /// overrides may safely mutate control state. Overridden by <see cref="TextBox"/> to
    /// write to <c>Text</c>, and by <see cref="PasswordBox"/> to write to <c>Password</c>.
    /// The default implementation does nothing, so subclasses that do not collect text
    /// (conceptually none at the moment) are unaffected.
    /// </summary>
    /// <param name="value">The string the user entered, as returned by the native dialog. Never null.</param>
    protected virtual void SetTextFromNativeKeyboardInput(string value) { }

    /// <summary>
    /// Whether the native keyboard dialog should mask entered characters (password mode).
    /// Overridden by <see cref="PasswordBox"/> to return <c>true</c>. Defaults to <c>false</c>
    /// for regular <see cref="TextBox"/> input.
    /// </summary>
    protected virtual bool UseNativeKeyboardPasswordMode => false;

    // The text the native keyboard dialog opens with.
    private protected virtual string NativeKeyboardInitialText => DisplayedText ?? string.Empty;

    /// <summary>
    /// Brings up the platform's native text-input UI on behalf of this control, if one is
    /// available. Keyboards reporting <see cref="IInputReceiverKeyboard.SupportsInlineKeyboard"/>
    /// (Android) show the inline soft keyboard; everywhere else the call is delegated to the
    /// <see cref="INativeTextInput"/> registered on <c>IGumService.Default.NativeTextInput</c>
    /// — runtimes without a native dialog leave that property null and the call no-ops.
    /// Internal so tests can drive the focus-show flow directly.
    /// </summary>
    internal void TryShowNativeKeyboard()
    {
#if !FRB
        var keyboard = global::Gum.Forms.Controls.FrameworkElement.MainKeyboard;
        if (keyboard?.RequiresShowKeyboardToType == true)
        {
            keyboard.ShowKeyboard();
            return;
        }

        // Accepting the dialog replaces the text, which a read-only control must not allow.
        if (!ShowNativeKeyboardOnFocus || IsReadOnly)
        {
            return;
        }

        // Platforms with an inline soft keyboard (Android) surface it through MainKeyboard.
        // Typed characters then flow through the normal InputReceiver pipeline via
        // GetStringTyped / KeysTyped — no modal dialog, and no deferred-queue marshaling
        // because the input already arrives on the game loop thread.
        if (keyboard?.SupportsInlineKeyboard == true)
        {
            keyboard.ShowKeyboard();
            return;
        }

        // iOS (and any platform without an inline implementation) falls back to the
        // runtime's INativeTextInput. Runtimes that don't register one (e.g. Raylib, FNA)
        // leave NativeTextInput null and we no-op here.
        ShowNativeTextInput();
#endif
    }

    // When a TextChanged handler took characters out of what was just typed, the caret stays in front of the same text.
    private protected void KeepCaretAfterFilteredEdit(string editedText, int editedCaret)
    {
        string text = NativeKeyboardInitialText;
        int removed = editedText.Length - text.Length;
        // Another caret position means the handler placed the caret itself.
        if (removed > 0 && removed <= editedCaret &&
            caretIndex == System.Math.Min(editedCaret, text.Length) &&
            text.EndsWith(editedText.Substring(editedCaret), StringComparison.Ordinal))
        {
            caretIndex = editedCaret - removed;
        }
    }

#if !FRB
    /// <summary>Whether a tap may open an <see cref="InlineTextInput"/> field for this control.</summary>
    internal bool CanOpenInlineTextInput => _showNativeKeyboardOnFocus != false && !IsReadOnly && IsEnabled;

    internal bool IsInlineTextMultiLine => !EnterEndsEdit;

    internal bool IsInlineTextPassword => UseNativeKeyboardPasswordMode;

    private static InlineTextInput? InlineTextInput =>
        global::RenderingLibrary.IGumService.Default?.NativeTextInput as InlineTextInput;

    /// <summary>
    /// This control's real text (not a password's mask), selection and caret. Every line break is a "\n", as in the
    /// platform's field.
    /// </summary>
    internal InlineTextState InlineText
    {
        get
        {
            string text = NativeKeyboardInitialText;
            string fieldText = ToInlineLineBreaks(text);
            int caret = TextToWrappedIndex(text, caretIndex);
            return selectionLength > 0
                ? new InlineTextState(fieldText, TextToWrappedIndex(text, selectionStart),
                    TextToWrappedIndex(text, selectionStart + selectionLength), IsBackward: caretIndex == selectionStart)
                : new InlineTextState(fieldText, caret, caret, IsBackward: false);
        }
    }

    private static string ToInlineLineBreaks(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');

    /// <summary>Takes over what the player typed or selected in the platform's field.</summary>
    internal void ApplyInlineText(InlineTextState state)
    {
        string text = NativeKeyboardInitialText;
        string oldFieldText = ToInlineLineBreaks(text);
        if (state.Text != oldFieldText)
        {
            (int start, int oldEnd, string inserted) = GetInlineChange(oldFieldText, state.Text);
            if (inserted.Length > 0 && !AcceptsInlineInsertion(inserted))
            {
                return;
            }

            // Only the changed part is replaced, so the "\r\n" line breaks around it stay.
            text = text.Substring(0, WrappedToTextIndex(text, start)) + inserted +
                text.Substring(WrappedToTextIndex(text, oldEnd));
            if (MaxLength is int maxLength && text.Length > maxLength)
            {
                text = text.Substring(0, GetTruncatedLength(text, maxLength));
            }
            int caretBefore = caretIndex;
            // Set before the text, as typing does, so the text events are raised with the new caret.
            int caret = System.Math.Min(WrappedToTextIndex(text, state.IsBackward ? state.Start : state.End), text.Length);
            caretIndex = caret;
            SetTextFromNativeKeyboardInput(text);
            KeepCaretAfterFilteredEdit(text, caret);
            RefreshCaretAfterEdit();
            if (caretIndex != caretBefore)
            {
                RaiseCaretIndexChanged();
            }
            if (ToInlineLineBreaks(NativeKeyboardInitialText) != state.Text)
            {
                // MaxLength or the game changed the text, so the field's positions are not this text's.
                return;
            }
        }

        int selectionStartInText = WrappedToTextIndex(text, state.Start);
        int selectionEndInText = WrappedToTextIndex(text, state.End);
        CaretIndex = state.IsBackward ? selectionStartInText : selectionEndInText;
        SetSelectionRange(selectionStartInText, selectionEndInText - selectionStartInText);
    }

    // Whether PreviewTextInput lets this text in.
    private protected virtual bool AcceptsInlineInsertion(string inserted) => true;

    // The part of the old text that was replaced, and what replaced it.
    internal static (int Start, int OldEnd, string Inserted) GetInlineChange(string oldText, string newText)
    {
        int shorter = System.Math.Min(oldText.Length, newText.Length);
        int start = 0;
        while (start < shorter && oldText[start] == newText[start])
        {
            start++;
        }
        int end = 0;
        while (end < shorter - start && oldText[oldText.Length - 1 - end] == newText[newText.Length - 1 - end])
        {
            end++;
        }
        return (start, oldText.Length - end, newText.Substring(start, newText.Length - end - start));
    }

    private void ShowNativeTextInput()
    {
        if (InlineTextInput is { } inlineTextInput)
        {
            inlineTextInput.HandleGotFocus(this);
            return;
        }

        var service = global::RenderingLibrary.IGumService.Default;
        var nativeInput = service?.NativeTextInput;
        if (nativeInput == null || _isNativeKeyboardShowing)
        {
            return;
        }

        _isNativeKeyboardShowing = true;

        System.Threading.Tasks.Task<string?> task;
        try
        {
            task = nativeInput.ShowAsync(NativeKeyboardTitle, NativeKeyboardDescription,
                NativeKeyboardInitialText, UseNativeKeyboardPasswordMode);
        }
        catch (Exception exception)
        {
            _isNativeKeyboardShowing = false;
            global::GumRuntime.ElementSaveExtensions.ReportDiagnostic($"The native text input could not be shown: {exception}");
            return;
        }

        task.ContinueWith(t =>
        {
            // The continuation runs on whichever thread the native dialog completes on,
            // which is not guaranteed to be the game loop thread. UI/layout mutation must
            // happen on the game loop thread, so route the result through the runtime's
            // DeferredQueue — it is thread-safe and drains on the next Update.
            service!.DeferredQueue.Enqueue(() =>
            {
                _isNativeKeyboardShowing = false;
                if (t.Status == System.Threading.Tasks.TaskStatus.RanToCompletion && t.Result != null)
                {
                    SetTextFromNativeKeyboardInput(t.Result);
                    CaretIndex = DisplayedText?.Length ?? 0;
                }
            });
        });
    }
#endif

    /// <summary>
    /// Dismisses the inline soft keyboard or the browser's text field when this control loses focus, which
    /// removing or hiding it also does, so users aren't left typing into un-focused UI. Any other
    /// <see cref="INativeTextInput"/> dialog dismisses itself.
    /// Internal so tests can drive the focus-loss flow directly.
    /// </summary>
    internal void TryHideNativeKeyboard()
    {
#if !FRB
        global::Gum.Forms.Controls.FrameworkElement.MainKeyboard?.HideKeyboard();
        InlineTextInput?.HandleLostFocus(this);
#endif
    }

    private void UpdateCaretVisibility()
    {
        var isCaretVisible = (isFocused || IsCaretVisibleWhenNotFocused)
         // Visual Studio and VSCode show the caret when you have a selection
         // Apps like Discord and (it seems) WPF TextBoxes do not.
         // We are going to mimic WPF for now, but we may want to make this
         // editable.
         && selectionLength == 0;

        if(IsReadOnly && isCaretVisible)
        {
            isCaretVisible = IsCaretVisibleWhenReadOnly;
        }

        caretComponent.Visible = isCaretVisible;
    }

    bool _acceptsReturn;
    /// <summary>
    /// Controls whether pressing the Enter / Return key inserts a newline (<c>'\n'</c>) into the
    /// text. When <c>false</c> (the default), Enter is treated as a commit gesture (binding sources
    /// with <c>UpdateSourceTrigger.LostFocus</c> are pushed) and no newline is added.
    /// </summary>
    /// <remarks>
    /// This property only governs the keyboard behavior. It does NOT control visual layout
    /// directly, and it does NOT prevent the underlying text from containing <c>'\n'</c>
    /// characters — code that assigns <see cref="TextBox.Text"/> programmatically, paste,
    /// and so on can introduce newlines regardless of this setting.
    /// <para>
    /// The Visual's "Multi" / "MultiNoWrap" <c>LineModeCategory</c> state is selected when
    /// <em>either</em> <see cref="AcceptsReturn"/> is <c>true</c> <em>or</em>
    /// <see cref="TextWrapping"/> is <see cref="Gum.Forms.TextWrapping.Wrap"/>; setting
    /// this property alone to <c>true</c> with wrapping off produces the "MultiNoWrap" state
    /// (top-aligned, lines may overflow horizontally). See <see cref="TextWrapping"/> for the
    /// full mode matrix.
    /// </para>
    /// </remarks>
    public bool AcceptsReturn
    {
        get => _acceptsReturn;
        set
        {
            if(_acceptsReturn != value)
            {
                _acceptsReturn = value;
                ReportFormsPropertyChanged();
                UpdateStateForSingleOrMultiLine();
                // Refresh the selection template after the state has been applied so the
                // clone picks up the new "Multi" / "MultiNoWrap" / "Single" variable values.
                RefreshTemplateFromSelectionInstance();
                ResetScrollForLineModeChange();
            }
        }
    }

    /// <summary>
    /// True when the text box is configured as single-line — neither
    /// <see cref="TextWrapping"/> is set to <see cref="Gum.Forms.TextWrapping.Wrap"/>
    /// nor <see cref="AcceptsReturn"/> is enabled. This is the inverse of the
    /// condition that drives the Visual into its "Multi" / "MultiNoWrap" state.
    /// <para>
    /// "Single-line" here refers to <em>configuration intent</em>, not the actual content:
    /// the underlying text can still contain <c>'\n'</c> characters (assigned programmatically
    /// or via paste) and render across multiple visual lines, but the layout uses the "Single"
    /// state and vertical scrolling is disabled. This intentional asymmetry matches the
    /// invariant that single-line text boxes never shift the text vertically, even in
    /// pathological cases.
    /// </para>
    /// </summary>
    private bool IsSingleLineMode =>
        TextWrapping == TextWrapping.NoWrap && !AcceptsReturn;

    /// <summary>
    /// True when the displayed text actually occupies one visual line, so caret, selection and
    /// hit-test positions can be measured against the whole string instead of per wrapped line.
    /// <para>
    /// Unlike <see cref="IsSingleLineMode"/> this reflects layout rather than configuration. A
    /// single-line-configured box still renders multiple lines when the assigned text contains
    /// <c>'\n'</c>, or when the visual's text instance is sized relative to its parent and wraps.
    /// Measuring those as one line puts the caret hundreds of pixels right of the glyph it
    /// belongs to, and the horizontal scroll then drags the text left to chase it (issue #4393).
    /// </para>
    /// </summary>
    private bool IsRenderedAsSingleLine =>
        IsSingleLineMode && (coreTextObject?.WrappedText?.Count ?? 1) <= 1;

    /// <summary>
    /// True when the text component is sized against its parent, which makes it wrap. Every
    /// visual line then fits the container by construction, so horizontal scrolling would only
    /// push characters out of the clipped region — most visibly on the keystroke that wraps a
    /// line, where the caret sits past the right edge by the width of the trailing space.
    /// </summary>
    private bool DoesTextComponentWrap =>
        textComponent?.WidthUnits == global::Gum.DataTypes.DimensionUnitType.RelativeToParent ||
        textComponent?.WidthUnits == global::Gum.DataTypes.DimensionUnitType.PercentageOfParent;

    /// <summary>
    /// Applies the appropriate <c>LineModeCategory</c> state on the Visual based on the
    /// current <see cref="TextWrapping"/> and <see cref="AcceptsReturn"/> values:
    /// <list type="bullet">
    ///   <item><description><c>"Single"</c> — neither wrapping nor Enter-to-newline; the visual is laid out for a single line.</description></item>
    ///   <item><description><c>"Multi"</c> — wrapping is enabled (with or without AcceptsReturn).</description></item>
    ///   <item><description><c>"MultiNoWrap"</c> — AcceptsReturn is enabled but wrapping is not. Falls back to <c>"Multi"</c> if the visual doesn't define a separate state for this case.</description></item>
    /// </list>
    /// Called whenever either property changes.
    /// </summary>
    /// <summary>
    /// Puts the box back in the line-mode state its wrapping and AcceptsReturn derive, for a hot reload that
    /// removed the file's explicit state.
    /// </summary>
    internal void ReapplyDerivedLineMode()
    {
        UpdateStateForSingleOrMultiLine();
        RefreshTemplateFromSelectionInstance();
        ResetScrollForLineModeChange();
    }

    private protected override (string Category, string State)? StateOfOwnValue
    {
        get
        {
            const string categoryName = "LineModeCategory";
            const string multiNoWrap = "MultiNoWrap";
            if (!Visual.TryGetCategory(categoryName, out StateSaveCategory? category))
            {
                return null;
            }
            if (IsSingleLineMode)
            {
                return (categoryName, "Single");
            }
            return (categoryName, textWrapping == TextWrapping.NoWrap && category.States.Any(item => item.Name == multiNoWrap)
                ? multiNoWrap
                : "Multi");
        }
    }

    private void UpdateStateForSingleOrMultiLine() => ApplyStateOfOwnValue();

    /// <summary>
    /// After TextWrapping or AcceptsReturn changes the text is laid out differently, so the scroll
    /// offset left by the previous mode (a no-wrap line scrolled left to follow the caret, a
    /// multi-line box scrolled down) no longer applies. The text goes back to its resting place and
    /// the caret and selection are placed again, scrolling only if the new mode needs it.
    /// </summary>
    private void ResetScrollForLineModeChange()
    {
        if (textComponent == null || caretComponent == null || coreTextObject == null)
        {
            return;
        }

        textComponent.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
        textComponent.X = _textRestingX;
        textComponent.Y = _textRestingY;
        Visual.UpdateLayout();

        UpdateCaretPositionFromCaretIndex();
        OffsetTextToKeepCaretInView();
        UpdateToSelection();
    }

    List<SelectionPosition> selectionStartEnds = new List<SelectionPosition>();

    /// <summary>
    /// Raised each time the selection visuals are recomputed, with the name of the member that asked for it.
    /// A diagnostic hook (Preview's log); nothing in the control listens to it.
    /// </summary>
    public event Action<string>? SelectionVisualsUpdated;

    /// <summary>
    /// One compact line per piece of selection geometry, for diagnostics (Preview's log): each selection
    /// instance, the wrapped text lines, the caret, the clip container and text scroll, and the cached
    /// selection Y offset next to the template's current Y.
    /// </summary>
    public IReadOnlyList<string> DescribeSelectionGeometry()
    {
        List<string> lines = new List<string>();
        if (selectionInstance == null || textComponent == null)
        {
            return lines;
        }

        for (int i = 0; i < _selectionInstances.Count; i++)
        {
            GraphicalUiElement r = _selectionInstances[i];
            lines.Add($"sel[{i}] vis={r.Visible} x={r.X:0.##} y={r.Y:0.##} w={r.Width:0.##} h={r.Height:0.##} "
                + $"xu={r.XUnits} yu={r.YUnits} wu={r.WidthUnits} hu={r.HeightUnits} parent={r.Parent?.Name}");
            // What layout computed, then what the renderable that is actually drawn holds: a mismatch
            // means the layout results never reached the renderable.
            string renderable = r.RenderableComponent is global::RenderingLibrary.Graphics.IRenderableIpso ipso
                ? $"x={ipso.X:0.##} y={ipso.Y:0.##} w={ipso.Width:0.##} h={ipso.Height:0.##} vis={ipso.Visible} alpha={ipso.Alpha} z={ipso.Z:0.##} clips={ipso.ClipsChildren}"
                : "(none)";
            lines.Add($"sel[{i}] abs left={r.AbsoluteLeft:0.##} top={r.AbsoluteTop:0.##} w={r.GetAbsoluteWidth():0.##} h={r.GetAbsoluteHeight():0.##} "
                + $"renderable {renderable} suspended={r.IsLayoutSuspended}");
        }

        int start = 0;
        for (int i = 0; i < coreTextObject.WrappedText.Count; i++)
        {
            int length = coreTextObject.WrappedText[i].Length;
            lines.Add($"line[{i}] start={start} len={length} centerY={GetCenterOfYForLinePixelsFromSmall(i):0.##}");
            start += length;
        }

        lines.Add($"caret x={caretComponent.X:0.##} y={caretComponent.Y:0.##} h={caretComponent.Height:0.##}");
        GraphicalUiElement? clip = textComponent.Parent as GraphicalUiElement;
        lines.Add($"clip w={clip?.GetAbsoluteWidth():0.##} h={clip?.GetAbsoluteHeight():0.##} "
            + $"textScroll x={textComponent.X - _textRestingX:0.##} y={textComponent.Y - _textRestingY:0.##}");
        lines.Add($"selectionYOffset cached={_selectionInstanceYOffset:0.##} templateY={selectionTemplate?.Y:0.##}");
        return lines;
    }

    /// <summary>
    /// Updates the Selection visuals to match the current selection values.
    /// </summary>
    protected void UpdateToSelection([System.Runtime.CompilerServices.CallerMemberName] string? caller = null)
    {
        SelectionVisualsUpdated?.Invoke(caller ?? "?");
        _placedTextAbsoluteRotation = textComponent.GetAbsoluteRotation();

        var displayedText = DisplayedText;
        if (selectionInstance != null && selectionLength > 0 && displayedText?.Length > 0)
        {
            UpdateSelectionStartEnds(displayedText, selectionInstance);

            // Without a template (the selection's renderable can't be cloned) only the
            // original instance is available, so only the first line shows a selection.
            while (selectionTemplate != null && selectionInstance.Parent != null &&
                _selectionInstances.Count < selectionStartEnds.Count)
            {
                var newSelection = selectionTemplate.Clone();
                _selectionInstances.Add(newSelection);
                var parentToAddTo = selectionInstance.Parent;
                var indexToAddTo = parentToAddTo.Children.IndexOf(selectionInstance) + 1;
                parentToAddTo.Children.Insert(indexToAddTo, newSelection);
                // The template can be cloned while the original is suspended (a hot reload applies a
                // state with its instances suspended), and a clone inherits that: its X/Y/Width are
                // then stored but never laid out, so the highlight is drawn with stale geometry (#7497).
                if (newSelection.IsLayoutSuspended)
                {
                    newSelection.ResumeLayout();
                }
            }

            foreach (var item in _selectionInstances)
            {
                item.Visible = false;
            }

            var selectionCount = System.Math.Min(selectionStartEnds.Count, _selectionInstances.Count);
            for (int i = 0; i < selectionCount; i++)
            {
                var selection = _selectionInstances[i];

                selection.X = ResolveLineXForComponent(selectionStartEnds[i].XStart, selection);
                // Use the stored offset rather than reading selectionInstance.Y at runtime.
                // selectionInstance IS _selectionInstances[0], so writing selection.Y at i==0
                // would mutate the value we'd read back, causing the offset to accumulate
                // (selection drifts down by _selectionInstanceYOffset pixels per update).
                selection.Y = selectionStartEnds[i].Y + _selectionInstanceYOffset;
                selection.Width = selectionStartEnds[i].Width;
                // A multi-line highlight covers one line, so an absolute height (the default visual's
                // 20 fits only the default font) follows the font. A relative height is left alone.
                if (!IsSingleLineMode && selection.HeightUnits == global::Gum.DataTypes.DimensionUnitType.Absolute)
                {
                    selection.Height = ScaledLineHeightInPixels;
                }
                selection.Visible = true;
                if (textComponent.Rotation != 0)
                {
                    TurnWithText(selection, _selectionAuthoredRotation);
                }
                else if (_isSelectionTurnedWithText)
                {
                    selection.Rotation = _selectionAuthoredRotation;
                }
            }
            _isSelectionTurnedWithText = textComponent.Rotation != 0;
        }
        else if (selectionInstance != null)
        {
            for (int i = 0; i < _selectionInstances.Count; i++)
            {
                _selectionInstances[i].Visible = false;
            }
        }
    }

    private void UpdateSelectionStartEnds(string displayedText, GraphicalUiElement selectionInstance)
    {
        selectionStartEnds.Clear();

        if (!IsRenderedAsSingleLine)
        {
            GetWrappedLineNumber(selectionStart, out int startLineNumber, out int absoluteStartOfFirstLine, out int startRelativeIndexInLine);

            GetWrappedLineNumber(selectionStart + selectionLength, out int endLineNumber, out int absoluteStartOfLastLine, out int endRelativeIndexInLine);

            int absoluteStartOfCurrentLine = absoluteStartOfFirstLine;

            for (int i = startLineNumber; i < endLineNumber + 1; i++)
            {
                // A selection that ends exactly at the start of a line does not touch that line.
                if (i == endLineNumber && i > startLineNumber && endRelativeIndexInLine == 0)
                {
                    break;
                }

                var lineOfText = this.coreTextObject.WrappedText[i];

                int startOfSelectionInThisLineAbsolute = 0;

                if (i == startLineNumber)
                {
                    startOfSelectionInThisLineAbsolute = absoluteStartOfFirstLine + startRelativeIndexInLine;
                }
                else
                {
                    startOfSelectionInThisLineAbsolute = absoluteStartOfCurrentLine;
                }

                var startOfSelectionInThisLineRelative = startOfSelectionInThisLineAbsolute - absoluteStartOfCurrentLine;

                var startXForSelection = GetXCaretPositionForLineRelativeToTextParent(lineOfText, startOfSelectionInThisLineRelative);

                var endRelative = 0;
                if (i == endLineNumber)
                {
                    endRelative = endRelativeIndexInLine;
                }
                else
                {
                    endRelative = lineOfText.Length;
                }

                var endXForSelection = GetXCaretPositionForLineRelativeToTextParent(lineOfText, endRelative);

                var selectionPosition = new SelectionPosition();
                selectionPosition.XStart = startXForSelection;
                var offsetPixelsFromSmall = GetCenterOfYForLinePixelsFromSmall(i);
                selectionPosition.Y = ResolveLineYForComponent(offsetPixelsFromSmall, selectionInstance);

                selectionPosition.Width = endXForSelection - startXForSelection;

                selectionStartEnds.Add(selectionPosition);
                absoluteStartOfCurrentLine += lineOfText.Length;
            }
        }
        else
        {
            // The same placement the caret uses, so both ends honor the horizontal alignment.
            var selectionPosition = new SelectionPosition();
            float startX = GetXCaretPositionForLineRelativeToTextParent(displayedText, selectionStart);
            float endX = GetXCaretPositionForLineRelativeToTextParent(displayedText, selectionStart + selectionLength);

            selectionPosition.XStart = startX;
            selectionPosition.Y = this.textComponent.Y;
            selectionPosition.Width = endX - startX;

            selectionStartEnds.Add(selectionPosition);
        }
    }

    /// <summary>
    /// The maximum distance between the edge of the control and the text.
    /// Either we will want to make this customizable at some point, or remove
    /// this value and base it on some value of a parent, like we do for the scroll
    /// bar. This would require the Text to have a custom parent specifically defining
    /// the range of the text object.
    /// </summary>
    const float edgeToTextPadding = 5;

    private enum LayoutAxis { Horizontal, Vertical }

    protected void OffsetTextToKeepCaretInView()
    {
        float oldX = textComponent.X;
        float oldY = textComponent.Y;
        ScrollTextToKeepCaretInView();

        // The highlight is placed from the text's position, so a scroll leaves it behind (#7686).
        if ((textComponent.X != oldX || textComponent.Y != oldY) && selectionLength > 0)
        {
            UpdateToSelection();
        }
    }

    private void ScrollTextToKeepCaretInView()
    {
        // Horizontal scrolling fires whenever wrapping is off — that covers both
        // single-line (NoWrap + !AcceptsReturn) and "MultiNoWrap" (NoWrap + AcceptsReturn),
        // since in both cases each visual line can extend past the right edge. It must also
        // check the layout, not just the property: a visual whose LineModeCategory has no
        // "MultiNoWrap" state falls back to "Multi", which sizes the text relative to its
        // parent and therefore wraps even though TextWrapping says otherwise.
        if (this.TextWrapping == TextWrapping.NoWrap && !DoesTextComponentWrap)
        {
            KeepCaretEdgeInsideParent(LayoutAxis.Horizontal);
        }

        // Vertical scrolling fires only when the configuration permits multi-line layout
        // (Wrap and/or AcceptsReturn). Single-line mode opts out entirely — even if the
        // displayed text contains '\n' characters via programmatic assignment, or the text
        // instance has been positioned out of bounds vertically by external code, we never
        // shift Y. See IsSingleLineMode docs for the rationale.
        if (!IsSingleLineMode)
        {
            KeepCaretEdgeInsideParent(LayoutAxis.Vertical);
            ClampVerticalScrollToContent();
        }
    }

    /// <summary>
    /// Keeps the vertical scroll between the text's resting place (scrolled all the way up) and the
    /// point where the last line's bottom meets the container's bottom, so neither the post-delete
    /// shorter text leaves an empty band at the bottom nor a caret near the top leaves the text
    /// shifted down from where it rests. Mirrors how the single-line horizontal branch self-corrects.
    /// </summary>
    private void ClampVerticalScrollToContent()
    {
        float scroll = this.textComponent.Y - _textRestingY;

        // textComponent.AbsoluteHeight reflects layout-computed size, which
        // in Multi state is bounded by the parent (HeightUnits=RelativeToParent).
        // For the clamp we want the actual content height (line count x line
        // height) so we don't over-clamp and undo a legitimate scroll.
        var lineCount = coreTextObject.WrappedText?.Count ?? 0;
        float contentHeight = coreTextObject.GetDrawnLineTop(lineCount);
        float containerHeight = caretComponent.EffectiveParentGue?.AbsoluteHeight ?? 0;
        // The text rests below the container's top by the visual's inset (the V3 text sits 2 units
        // down), and that inset is part of how far the content reaches into the container.
        float containerTop = caretComponent.EffectiveParentGue?.GetAbsoluteTop() ?? 0;
        float restingInset = this.textComponent.GetAbsoluteTop() - scroll - containerTop;
        float maxScrollUp = System.Math.Max(0f, contentHeight + restingInset - containerHeight);
        float clamped = System.Math.Clamp(scroll, -maxScrollUp, 0f);
        float delta = clamped - scroll;

        if (delta != 0f)
        {
            this.textComponent.Y += delta;
            this.caretComponent.Y += delta;
        }
    }
    /// <summary>
    /// Shifts <see cref="textComponent"/> and <see cref="caretComponent"/> along
    /// <paramref name="axis"/> so the caret stays just inside the parent's bounds
    /// on that axis, padded by <see cref="edgeToTextPadding"/>. Only shifts when
    /// the caret would otherwise exit the visible region, and shifts by the
    /// minimum amount; no-op when the caret is already inside the band.
    /// </summary>
    private void KeepCaretEdgeInsideParent(LayoutAxis axis)
    {
        if (caretComponent.EffectiveParentGue is not { } caretParent)
        {
            return;
        }

        if (axis == LayoutAxis.Horizontal)
        {
            this.textComponent.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;

            // Skip the shift entirely when the parent's geometry is invalid
            // (zero or negative absolute width). This happens transiently
            // during init when Width and WidthUnits are applied in sequence
            // and the relative-to-parent math hasn't settled. Shifting based
            // on a backwards parent (farOfParent < nearOfParent) would push
            // the text by hundreds of pixels and the asymmetric branches
            // below would never undo it once the parent reached a sane size.
            // See issue #2680.
            float parentWidth = caretParent.AbsoluteWidth;
            if (parentWidth <= 0)
            {
                return;
            }

            float nearOfCaret = caretComponent.GetAbsoluteLeft();
            float farOfCaret = nearOfCaret + caretComponent.AbsoluteWidth;
            float nearOfParent = caretParent.GetAbsoluteLeft();
            float farOfParent = nearOfParent + parentWidth;

            float shiftAmount = 0;
            if (farOfCaret > farOfParent)
            {
                shiftAmount = farOfParent - farOfCaret - edgeToTextPadding;
            }
            if (nearOfCaret < nearOfParent)
            {
                shiftAmount = nearOfParent - nearOfCaret + edgeToTextPadding;
            }

            if (shiftAmount != 0)
            {
                this.textComponent.X += shiftAmount;
                ShiftCaretXByPixels(shiftAmount);
            }

            // Snap-back: the shifts above only bring the caret into view and never undo a scroll the text
            // no longer needs, such as one left after deleting most of a long line. Without this the text
            // could also drift right past its resting position (set by the visual template). See #2683.
            float textX = textComponent.X < _textRestingX
                ? System.Math.Max(textComponent.X, GetMinimumTextX())
                : _textRestingX;
            float clampShift = textX - this.textComponent.X;
            if (clampShift != 0)
            {
                this.textComponent.X += clampShift;
                ShiftCaretXByPixels(clampShift);
            }
        }
        else
        {
            // Intentionally don't touch YUnits here — unlike the horizontal
            // branch, the multi-line LineModeCategory state does not set
            // YUnits to PixelsFromSmall (TextInstance and CaretInstance
            // remain PixelsFromMiddle in Multi/MultiNoWrap states). Shifting
            // by a delta works correctly in any unit (it's a pixel offset
            // regardless of origin), and reassigning units would change the
            // meaning of the existing Y value.

            // Same invalid-geometry guard as the horizontal branch (see #2680).
            float parentHeight = caretParent.AbsoluteHeight;
            if (parentHeight <= 0)
            {
                return;
            }

            float nearOfCaret = caretComponent.GetAbsoluteTop();
            float farOfCaret = nearOfCaret + caretComponent.AbsoluteHeight;
            float nearOfParent = caretParent.GetAbsoluteTop();
            float farOfParent = nearOfParent + parentHeight;

            float shiftAmount = 0;
            if (farOfCaret > farOfParent)
            {
                shiftAmount = farOfParent - farOfCaret - edgeToTextPadding;
            }
            if (nearOfCaret < nearOfParent)
            {
                shiftAmount = nearOfParent - nearOfCaret + edgeToTextPadding;
            }

            if (shiftAmount != 0)
            {
                this.textComponent.Y += shiftAmount;
                this.caretComponent.Y += shiftAmount;
            }
        }
    }

    /// <summary>
    /// The furthest left the text scrolls: its resting place when the longest line and the caret after it
    /// fit in the container, otherwise the X that puts the end of that line just inside the right edge.
    /// </summary>
    private float GetMinimumTextX()
    {
        float scroll = textComponent.X - _textRestingX;
        if (caretComponent.EffectiveParentGue is not { } container)
        {
            return _textRestingX;
        }

        float contentWidth = 0;
        foreach (string line in coreTextObject.WrappedText)
        {
            contentWidth = System.Math.Max(contentWidth, GetDrawnWidth(line));
        }

        float restingInset = textComponent.GetAbsoluteLeft() - scroll - container.GetAbsoluteLeft();
        float overflow = restingInset + contentWidth + caretComponent.AbsoluteWidth - container.AbsoluteWidth;
        return overflow > 0 ? _textRestingX - overflow - edgeToTextPadding : _textRestingX;
    }

    protected void UpdatePlaceholderVisibility()
    {
        if (placeholderTextObject != null && placeholderComponent != null)
        {
            placeholderComponent.Visible = string.IsNullOrEmpty(coreTextObject.RawText);
        }
    }

#endregion

    #region Get Positions

    struct SelectionPosition
    {
        public float Y;
        public float XStart;
        public float Width;
    }

    private void SetXCaretPositionForLine(string stringToMeasure, int indexIntoLine)
    {
        var newPosition = GetXCaretPositionForLineRelativeToTextParent(stringToMeasure, indexIntoLine);

        this.caretComponent.X = ResolveLineXForComponent(newPosition, caretComponent);
    }

    private float GetXCaretPositionRelativeToTextParent(int absoluteIndex)
    {
        int charactersLeft = absoluteIndex;
        foreach (var line in coreTextObject.WrappedText)
        {
            if (charactersLeft <= line.Length)
            {
                return GetXCaretPositionForLineRelativeToTextParent(line, charactersLeft);
            }
            else
            {
                charactersLeft -= line.Length;
            }
        }

        return 0;
    }

    private float GetXCaretPositionForLineRelativeToTextParent(string stringToMeasure, int indexIntoLine)
    {
        return GetDrawnCaretOffsetInLine(stringToMeasure, indexIntoLine) + this.textComponent.X + GetLineXOffsetForHorizontalAlignment(stringToMeasure);
    }

    // Where a caret before line[index] is drawn, from the line's start: the drawn width of the characters
    // before it plus the kerning pair it shares with the previous character, which is where that glyph's pen
    // starts and where hit testing puts the boundary (#8208).
    private float GetDrawnCaretOffsetInLine(string line, int index)
    {
        index = System.Math.Min(index, line.Length);
        // MeasureDrawnString handles the no-font case (falling back to
        // DefaultBitmapFont, or zero under TEST).
        float offset = GetDrawnWidth(line.Substring(0, index));
        if (index > 0 && index < line.Length)
        {
            offset += coreTextObject.GetDrawnKerning(line[index - 1], line[index]);
        }
        return offset;
    }

    public float GetLineXOffsetForHorizontalAlignment(string stringToMeasure)
    {
        // A left-aligned line starts at the left edge whatever its width, so it is not measured (#7863).
        if (!TextHitTesting.PlacesLineByWidth(coreTextObject.HorizontalAlignment))
        {
            return 0;
        }

        return TextHitTesting.GetHorizontalAlignmentOffset(coreTextObject.HorizontalAlignment, textComponent.AbsoluteWidth,
            coreTextObject.MeasureDrawnString(stringToMeasure, global::RenderingLibrary.Graphics.HorizontalMeasurementStyle.TrimRight));
    }

    float CoreTextObjectHeight =>
        coreTextObject.GetAbsoluteBottom() - coreTextObject.GetAbsoluteTop();

    // The distance from the top of the text's box to the top of its first drawn line.
    float VerticalAlignmentOffset => TextHitTesting.GetVerticalAlignmentOffset(
        coreTextObject.VerticalAlignment, CoreTextObjectHeight, coreTextObject.WrappedTextHeight);

    /// <summary>
    /// Adjusts a center-of-line Y (in PixelsFromSmall of the text's parent, as produced by
    /// <see cref="GetCenterOfYForLinePixelsFromSmall"/>) into the value to assign
    /// to <paramref name="target"/>'s Y, honoring the target's parent, YOrigin and YUnits.
    /// Used for both caret placement and selection-rectangle placement so the two
    /// stay in sync.
    /// </summary>
    private float ResolveLineYForComponent(float centerOfLineY, GraphicalUiElement target)
    {
        var adjusted = centerOfLineY;
        // Half the *rendered glyph row* height, not the full inter-line step. The multiplier only
        // inflates the spacing between lines, so using the drawn line step here would push
        // the edge a multiplier-worth away from the actual glyph row. The target is taken to be
        // about one glyph row tall, so its top (or bottom) edge sits on the row's edge.
        if (target.YOrigin == global::RenderingLibrary.Graphics.VerticalAlignment.Top)
        {
            adjusted -= ScaledLineHeightInPixels / 2.0f;
        }
        // TextBaseline on a target that is not text is its bottom edge (see GraphicalUiElement), so it
        // lands on the row's bottom like Bottom.
        else if (target.YOrigin == global::RenderingLibrary.Graphics.VerticalAlignment.Bottom ||
            target.YOrigin == global::RenderingLibrary.Graphics.VerticalAlignment.TextBaseline)
        {
            adjusted += ScaledLineHeightInPixels / 2.0f;
        }

        adjusted -= GetParentOriginInTextParent(target).y;

        var targetParent = target.EffectiveParentGue;
        float parentHeight = targetParent?.AbsoluteHeight ?? GraphicalUiElement.CanvasHeight;
        return ConvertPositionOrKeep(adjusted,
            global::Gum.Converters.GeneralUnitType.PixelsFromSmall, target.YUnits, parentHeight, isX: false);
    }

    /// <summary>
    /// Converts a line X (in PixelsFromSmall of the text's parent, as produced by
    /// <see cref="GetXCaretPositionForLineRelativeToTextParent"/>) into the value to assign to
    /// <paramref name="target"/>'s X, honoring the target's parent and XUnits. A unit that cannot hold
    /// a pixel position (or a Percentage of a parent with no width) is replaced by PixelsFromSmall so
    /// the target still lands on the line.
    /// </summary>
    private float ResolveLineXForComponent(float xInTextParent, GraphicalUiElement target)
    {
        float x = xInTextParent - GetParentOriginInTextParent(target).x;

        var targetParent = target.EffectiveParentGue;
        float parentWidth = targetParent?.AbsoluteWidth ?? GraphicalUiElement.CanvasWidth;
        if (TryConvertPosition(x, global::Gum.Converters.GeneralUnitType.PixelsFromSmall, target.XUnits,
            parentWidth, isX: true, out float converted))
        {
            return converted;
        }

        target.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
        return x;
    }

    /// <summary>
    /// Moves the caret along X by a pixel amount, in whatever X units it uses.
    /// </summary>
    private void ShiftCaretXByPixels(float pixels)
    {
        var parent = caretComponent.EffectiveParentGue;
        float parentWidth = parent?.AbsoluteWidth ?? GraphicalUiElement.CanvasWidth;
        bool isPercentage = caretComponent.XUnits == global::Gum.Converters.GeneralUnitType.Percentage;
        if (!IsConvertiblePositionUnit(caretComponent.XUnits) || (isPercentage && !(parentWidth > 0)))
        {
            caretComponent.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
            isPercentage = false;
        }

        caretComponent.X += isPercentage ? pixels * 100.0f / parentWidth : pixels;
    }

    /// <summary>
    /// Where the origin of <paramref name="target"/>'s parent sits in the text's parent, in pixels.
    /// Zero when they share a parent. A value measured from the text's parent becomes one measured
    /// from the target's parent by subtracting this.
    /// </summary>
    private (float x, float y) GetParentOriginInTextParent(GraphicalUiElement target)
    {
        var targetParent = target.EffectiveParentGue;
        var textParent = textComponent.EffectiveParentGue;
        if (targetParent == textParent)
        {
            return (0, 0);
        }

        return ((targetParent?.AbsoluteLeft ?? 0) - (textParent?.AbsoluteLeft ?? 0),
            (targetParent?.AbsoluteTop ?? 0) - (textParent?.AbsoluteTop ?? 0));
    }

    /// <summary>
    /// Converts a position between units. A Forms control must never throw during layout, so a unit
    /// the converter does not support, or a Percentage of a parent with no size (which has no finite
    /// pixel equivalent), returns <paramref name="value"/> unconverted rather than throwing or
    /// producing infinity or NaN.
    /// </summary>
    private static float ConvertPositionOrKeep(float value, global::Gum.Converters.GeneralUnitType fromUnit,
        global::Gum.Converters.GeneralUnitType toUnit, float parentSize, bool isX) =>
        TryConvertPosition(value, fromUnit, toUnit, parentSize, isX, out float converted) ? converted : value;

    private static bool TryConvertPosition(float value, global::Gum.Converters.GeneralUnitType fromUnit,
        global::Gum.Converters.GeneralUnitType toUnit, float parentSize, bool isX, out float converted)
    {
        converted = value;
        if (!IsConvertiblePositionUnit(fromUnit) || !IsConvertiblePositionUnit(toUnit))
        {
            return false;
        }
        if (fromUnit == toUnit)
        {
            return true;
        }

        bool usesPercentage = fromUnit == global::Gum.Converters.GeneralUnitType.Percentage
            || toUnit == global::Gum.Converters.GeneralUnitType.Percentage;
        if (usesPercentage && !(parentSize > 0))
        {
            return false;
        }

        var converter = global::Gum.Converters.UnitConverter.Self;
        float result = isX
            ? converter.ConvertXPosition(value, fromUnit, toUnit, parentSize)
            : converter.ConvertYPosition(value, fromUnit, toUnit, parentSize);
        if (!float.IsFinite(result))
        {
            return false;
        }

        converted = result;
        return true;
    }

    private static bool IsConvertiblePositionUnit(global::Gum.Converters.GeneralUnitType unit) =>
        unit == global::Gum.Converters.GeneralUnitType.PixelsFromSmall
        || unit == global::Gum.Converters.GeneralUnitType.PixelsFromMiddle
        || unit == global::Gum.Converters.GeneralUnitType.PixelsFromLarge
        || unit == global::Gum.Converters.GeneralUnitType.Percentage;

    // The scale from the font's own pixels (LineHeightInPixels, DescenderHeight) to drawn units:
    // IWrappedText.WordWrapFontScale, the effective FontScale except while oversampling pins a separate
    // measurement font, whose line height the drawn lines step by (#6814). Positions within a line come
    // from IFormsText.MeasureDrawnString and GetDrawnCharacterAdvance instead (#7675).
    private float MeasurementFontScale => coreTextObject.WordWrapFontScale;

    // The height of one rendered glyph row, with no LineHeightMultiplier. This is the right value for
    // "half a line" offsets that map to the actual ink, e.g. the caret on line 0, whose position must
    // NOT change when only the multiplier changes.
    private float ScaledLineHeightInPixels => coreTextObject.DrawnGlyphRowHeight;

    // The drawn width of value through its last character's advance: where a caret after it is drawn.
    private float GetDrawnWidth(string value) =>
        coreTextObject.MeasureDrawnString(value, global::RenderingLibrary.Graphics.HorizontalMeasurementStyle.Full);

    private float GetCenterOfYForLinePixelsFromSmall(int lineNumber)
    {
        var glyphHalfHeight = ScaledLineHeightInPixels / 2.0f;

        // The glyph top of line N is the drawn block's top plus the drawn top of line N (#7705); its
        // center is that plus glyphHalfHeight.
        float offset = VerticalAlignmentOffset + coreTextObject.GetDrawnLineTop(lineNumber) + glyphHalfHeight;
        var caretY = UnrotatedTextTop + offset;
        return caretY;
    }

    /// <summary>
    /// The top of the text's box in its parent, as if neither the text nor its parent were rotated.
    /// The renderable's Y is turned by both rotations, so for rotated text it is turned back: by the
    /// parent's rotation about the parent, then by the text's own rotation about its origin.
    /// </summary>
    float UnrotatedTextTop
    {
        get
        {
            var ipso = (IPositionedSizedObject)textComponent;
            if (textComponent.GetAbsoluteRotation() == 0)
            {
                return ipso.Y;
            }

            float parentRotation = textComponent.Parent?.GetAbsoluteRotation() ?? 0;
            double parentRadians = parentRotation * System.Math.PI / 180;
            // The inverse of the counterclockwise turn maps (x, y) to (x cos - y sin, x sin + y cos).
            float originTopInParent = ipso.X * (float)System.Math.Sin(parentRadians) + ipso.Y * (float)System.Math.Cos(parentRadians);

            float originOffsetX = textComponent.XOrigin switch
            {
                global::RenderingLibrary.Graphics.HorizontalAlignment.Center => -ipso.Width / 2.0f,
                global::RenderingLibrary.Graphics.HorizontalAlignment.Right => -ipso.Width,
                _ => 0
            };
            float originOffsetY = textComponent.YOrigin switch
            {
                global::RenderingLibrary.Graphics.VerticalAlignment.Center => -ipso.Height / 2.0f,
                global::RenderingLibrary.Graphics.VerticalAlignment.Bottom => -ipso.Height,
                global::RenderingLibrary.Graphics.VerticalAlignment.TextBaseline =>
                    -ipso.Height + coreTextObject.DescenderHeight * MeasurementFontScale,
                _ => 0
            };

            // The renderable sits at origin + R(originOffset); the unrotated top is origin + originOffset.
            double radians = textComponent.Rotation * System.Math.PI / 180;
            float turnedOriginOffsetY = -originOffsetX * (float)System.Math.Sin(radians) + originOffsetY * (float)System.Math.Cos(radians);
            return originTopInParent - turnedOriginOffsetY + originOffsetY;
        }
    }


#endregion


    public abstract void SelectAll();

    protected abstract void TruncateTextToMaxLength();

    #region Utilities

    // Ctrl+Right target: skip the rest of the current word, then the whole run of whitespace, so the
    // caret lands on the start of the next word (or the end of the text).
    private int GetNextWordStart(int index)
    {
        string text = DisplayedText ?? string.Empty;
        int next = System.Math.Min(index, text.Length);
        while (next < text.Length && !char.IsWhiteSpace(text[next]))
        {
            next++;
        }
        while (next < text.Length && char.IsWhiteSpace(text[next]))
        {
            next++;
        }
        return next;
    }

    // Ctrl+Left and Ctrl+Backspace target: skip the whitespace before index, then the word before it,
    // so the caret lands on the start of the word (or the start of the text).
    protected int GetPreviousWordStart(int index)
    {
        string text = DisplayedText ?? string.Empty;
        int previous = System.Math.Min(index, text.Length);
        while (previous > 0 && char.IsWhiteSpace(text[previous - 1]))
        {
            previous--;
        }
        while (previous > 0 && !char.IsWhiteSpace(text[previous - 1]))
        {
            previous--;
        }
        return previous;
    }


    #endregion
}
