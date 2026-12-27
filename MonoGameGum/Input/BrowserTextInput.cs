#if MONOGAME || KNI
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Wireframe;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;
using RenderingLibrary;
using System;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace Gum.Input;

/// <summary>Opens an <see cref="InlineTextInput"/> field when a touch taps a text control, in web builds (#9991).</summary>
/// <remarks>
/// iPhones open the keyboard only for a field focused inside the tap's own browser event, before the frame in which
/// Gum sees the tap, so this does its own hit test.
/// </remarks>
internal sealed class BrowserTextTap
{
    private readonly InlineTextInput _textInput;
    private readonly Cursor _hitTestCursor;
    private TextBoxBase? _touched;
    private int _touchedX;
    private int _touchedY;

    public BrowserTextTap(InlineTextInput textInput)
    {
        _textInput = textInput;
        _hitTestCursor = new Cursor(null);
    }

    /// <summary>The first touch went down, in the units of the engine's touch panel.</summary>
    public void HandleTouchDown(Cursor cursor, int x, int y)
    {
        _touched = FindTextControl(cursor, x, y);
        _touchedX = _hitTestCursor.X;
        _touchedY = _hitTestCursor.Y;
    }

    /// <summary>
    /// The last touch went up. Opens the field if that was a tap on a text control, not a drag that scrolled its text
    /// or a ScrollViewer around it.
    /// </summary>
    public void HandleTouchUp(Cursor cursor, int x, int y)
    {
        TextBoxBase? touched = _touched;
        _touched = null;
        if (touched is { CanOpenInlineTextInput: true } && FindTextControl(cursor, x, y) == touched && !IsDrag(cursor))
        {
            _textInput.Open(touched);
            // The tap does the same a frame later. If the control refuses focus, the field closes again.
            touched.IsFocused = true;
        }
    }

    // The cursor sees a drag that came back to where it started; the distance, one that ended before its next frame.
    private bool IsDrag(Cursor cursor) =>
        cursor.IsPrimaryDragging ||
        Math.Abs(_hitTestCursor.X - _touchedX) > cursor.TouchDragThreshold ||
        Math.Abs(_hitTestCursor.Y - _touchedY) > cursor.TouchDragThreshold;

    private TextBoxBase? FindTextControl(Cursor cursor, int x, int y)
    {
        _hitTestCursor.PositionMapper = cursor.PositionMapper;
        _hitTestCursor.TransformMatrix = cursor.TransformMatrix;
        MouseState position = new MouseState(x, y, 0, ButtonState.Released, ButtonState.Released, ButtonState.Released,
            ButtonState.Released, ButtonState.Released);
        _hitTestCursor.Activity(0, position, new TouchCollection());
        return FormsUtilities.FindVisualOver(_hitTestCursor)?.FormsControlAsObject as TextBoxBase;
    }
}

/// <summary>The invisible HTML field web builds type into (KNI and MonoGame, #9991).</summary>
[SupportedOSPlatform("browser")]
internal sealed partial class BrowserTextField : IInlineTextField
{
    const int EnterKeyCode = 13;
    const int TabKeyCode = 9;
    const int ShiftKeyCode = 16;
    const int EscapeKeyCode = 27;
    const int UpKeyCode = 38;
    const int DownKeyCode = 40;

    // The field whose selectionchange events count. The document raises them for whatever field has focus.
    static BrowserTextField? _open;
    static bool _isListeningToSelection;

    readonly InlineTextInput _owner;
    readonly JSObject _field;
    readonly JSObject _style;
    readonly TextBoxBase _control;
    readonly bool _isMultiLine;
    bool _isChanged;
    bool _isRemoved;
    (double Left, double Top, double Width, double Height) _place;

    public bool IsComposing { get; private set; }

    /// <summary>Creates a text input that types through fields of this type.</summary>
    public static InlineTextInput CreateTextInput()
    {
        InlineTextInput? textInput = null;
        textInput = new InlineTextInput((control, state) => new BrowserTextField(textInput!, control, state));
        return textInput;
    }

    BrowserTextField(InlineTextInput owner, TextBoxBase control, InlineTextState state)
    {
        _owner = owner;
        _control = control;
        _isMultiLine = control.IsInlineTextMultiLine;
        // An input element drops line breaks, which a single-line control can still hold.
        bool isTextArea = !control.IsInlineTextPassword && (_isMultiLine || state.Text.Contains('\n'));
        _field = CreateElement(isTextArea ? "textarea" : "input");
        if (!isTextArea)
        {
            _field.SetProperty("type", control.IsInlineTextPassword ? "password" : "text");
        }
        _field.SetProperty("autocomplete", "off");
        _field.SetProperty("ariaLabel", control.NativeKeyboardTitle);
        if (!_isMultiLine)
        {
            _field.SetProperty("enterKeyHint", "done");
        }
        _style = _field.GetPropertyAsJSObject("style")!;
        // iOS zooms the page in on a field whose text is smaller than 16px. The pointer goes through to the game.
        _style.SetProperty("cssText", "position:fixed; margin:0; padding:0; border:0; outline:none; resize:none; " +
            "opacity:0; pointer-events:none; font:16px sans-serif");

        // Not disposed: see SharedProxyNote in BrowserInputEvents.
        JSObject document = JSHost.GlobalThis.GetPropertyAsJSObject("document")!;
        AppendChild(document.GetPropertyAsJSObject("body")!, _field);

        AddEventListener(_field, "input", Listener(_ => _isChanged = true));
        AddEventListener(_field, "compositionstart", Listener(_ => IsComposing = true));
        AddEventListener(_field, "compositionend", Listener(_ =>
        {
            IsComposing = false;
            _isChanged = true;
        }));
        AddEventListener(_field, "blur", Listener(_ => HandleBlur()));
        AddEventListener(_field, "keydown", Listener(HandleKeyDown));
        // The engine and the page listen on the window. Key releases do reach them: one may end a press made in the game.
        AddEventListener(_field, "keypress", Listener(StopPropagation));
        ListenToSelectionOnce(document);

        _open = this;
        Write(state);
        Focus(_field);
    }

    public InlineTextState? ReadChange()
    {
        if (!_isChanged)
        {
            return null;
        }

        _isChanged = false;
        return new InlineTextState(
            _field.GetPropertyAsString("value") ?? string.Empty,
            _field.GetPropertyAsInt32("selectionStart"),
            _field.GetPropertyAsInt32("selectionEnd"),
            _field.GetPropertyAsString("selectionDirection") == "backward");
    }

    public void Write(InlineTextState state)
    {
        // Assigning even the same value drops the field's undo history.
        if (_field.GetPropertyAsString("value") != state.Text)
        {
            _field.SetProperty("value", state.Text);
        }
        SetSelectionRange(_field, state.Start, state.End, state.IsBackward ? "backward" : "forward");
    }

    public void PlaceOver(GraphicalUiElement visual)
    {
        // Not disposed: see SharedProxyNote in BrowserInputEvents.
        JSObject? canvas = BrowserInputEvents.FindGameCanvas();
        if (canvas == null || visual.EffectiveManagers is not { } managers || FrameworkElement.MainCursor is not { } cursor)
        {
            return;
        }

        using JSObject rect = GetBoundingClientRect(canvas);
        // Canvas pixels to CSS pixels.
        double scaleX = rect.GetPropertyAsDouble("width") / Math.Max(1, canvas.GetPropertyAsInt32("width"));
        double scaleY = rect.GetPropertyAsDouble("height") / Math.Max(1, canvas.GetPropertyAsInt32("height"));
        (float Left, float Top, float Width, float Height) bounds =
            InlineTextInput.GetPointerBounds(visual, managers.Renderer.Camera, cursor.TransformMatrix);
        (double Left, double Top, double Width, double Height) place = (
            rect.GetPropertyAsDouble("left") + bounds.Left * scaleX,
            rect.GetPropertyAsDouble("top") + bounds.Top * scaleY,
            bounds.Width * scaleX,
            bounds.Height * scaleY);
        if (place != _place)
        {
            _place = place;
            SetPixels("left", place.Left);
            SetPixels("top", place.Top);
            SetPixels("width", place.Width);
            SetPixels("height", place.Height);
        }
    }

    public void Remove()
    {
        if (_isRemoved)
        {
            return;
        }

        _isRemoved = true;
        if (_open == this)
        {
            _open = null;
        }
        Remove(_field);
        _style.Dispose();
        _field.Dispose();
    }

    void SetPixels(string property, double value) =>
        _style.SetProperty(property, value.ToString(System.Globalization.CultureInfo.InvariantCulture) + "px");

    void HandleBlur()
    {
        // Leaving the browser tab or window also raises blur, but the field gets focus back by itself.
        // Not disposed: see SharedProxyNote in BrowserInputEvents.
        JSObject? focused = JSHost.GlobalThis.GetPropertyAsJSObject("document")!.GetPropertyAsJSObject("activeElement");
        if (focused == null || !IsSameObject(focused, _field))
        {
            _owner.HandleFieldLostFocus(this);
        }
    }

    // The keys that are not typing go to the control as if typed in the game. A composition uses them itself.
    void HandleKeyDown(JSObject keyEvent)
    {
        StopPropagation(keyEvent);
        int keyCode = keyEvent.GetPropertyAsInt32("keyCode");
        bool isForGame = keyCode is TabKeyCode or EscapeKeyCode or UpKeyCode or DownKeyCode ||
            (keyCode == EnterKeyCode && !_isMultiLine);
        if (!isForGame || keyEvent.GetPropertyAsBoolean("isComposing"))
        {
            return;
        }

        PreventDefault(keyEvent);
        if (keyCode == TabKeyCode && _control.AcceptsTab)
        {
            Insert("\t");
            return;
        }

        bool isShiftDown = keyEvent.GetPropertyAsBoolean("shiftKey");
        if (isShiftDown)
        {
            RaiseKey(ShiftKeyCode, isDown: true);
        }
        // The engine does not see the key held while the field has focus, so every keydown, a repeat too, is a whole press.
        RaiseKey(keyCode, isDown: true);
        RaiseKey(keyCode, isDown: false);
        if (isShiftDown)
        {
            RaiseKey(ShiftKeyCode, isDown: false);
        }
    }

    Action<JSObject> Listener(Action<JSObject> handle) => browserEvent =>
    {
        using (browserEvent)
        {
            // Removing a focused field raises blur.
            if (!_isRemoved)
            {
                handle(browserEvent);
            }
        }
    };

    static void ListenToSelectionOnce(JSObject document)
    {
        if (!_isListeningToSelection)
        {
            _isListeningToSelection = true;
            AddEventListener(document, "selectionchange", selectionEvent =>
            {
                selectionEvent.Dispose();
                if (_open != null)
                {
                    _open._isChanged = true;
                }
            });
        }
    }

    [JSImport("globalThis.document.createElement")]
    private static partial JSObject CreateElement(string tagName);

    // JSObject has no way to call a method, so these go through Function.prototype.call.
    [JSImport("globalThis.Node.prototype.appendChild.call")]
    private static partial void AppendChild(JSObject parent, JSObject child);

    [JSImport("globalThis.Element.prototype.remove.call")]
    private static partial void Remove(JSObject element);

    [JSImport("globalThis.Element.prototype.getBoundingClientRect.call")]
    private static partial JSObject GetBoundingClientRect(JSObject element);

    [JSImport("globalThis.HTMLElement.prototype.focus.call")]
    private static partial void Focus(JSObject element);

    // An input and a textarea have separate versions of this method, so it is looked up on the element.
    [JSImport("globalThis.Reflect.apply")]
    private static partial void ReflectApply(JSObject function, JSObject thisArgument,
        [JSMarshalAs<JSType.Array<JSType.Any>>] object[] arguments);

    static void SetSelectionRange(JSObject field, int start, int end, string direction) =>
        ReflectApply(field.GetPropertyAsJSObject("setSelectionRange")!, field, new object[] { start, end, direction });

    static void RaiseKey(int keyCode, bool isDown)
    {
        const int standardLocation = 0;
        const string gameElement = "CANVAS";
        if (isDown)
        {
            BrowserInputEvents.Default.RaiseKeyDown(keyCode, standardLocation, gameElement);
        }
        else
        {
            BrowserInputEvents.Default.RaiseKeyUp(keyCode, standardLocation, gameElement);
        }
    }

    // Replaces the selection, with the caret after the text.
    void Insert(string text)
    {
        ReflectApply(_field.GetPropertyAsJSObject("setRangeText")!, _field, new object[]
        {
            text, _field.GetPropertyAsInt32("selectionStart"), _field.GetPropertyAsInt32("selectionEnd"), "end"
        });
        _isChanged = true;
    }

    [JSImport("globalThis.Object.is")]
    private static partial bool IsSameObject(JSObject first, JSObject second);

    [JSImport("globalThis.Event.prototype.stopPropagation.call")]
    private static partial void StopPropagation(JSObject browserEvent);

    [JSImport("globalThis.Event.prototype.preventDefault.call")]
    private static partial void PreventDefault(JSObject browserEvent);

    [JSImport("globalThis.EventTarget.prototype.addEventListener.call")]
    private static partial void AddEventListener(JSObject target, string type,
        [JSMarshalAs<JSType.Function<JSType.Object>>] Action<JSObject> listener);
}
#endif
