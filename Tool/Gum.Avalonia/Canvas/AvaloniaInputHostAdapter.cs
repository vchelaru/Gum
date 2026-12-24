using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Gum.Avalonia.Services;
using Gum.Diagnostics;
using Gum.Services;
using InputLibrary;
using Microsoft.Xna.Framework.Input;
using AvaloniaCursor = Avalonia.Input.Cursor;
using XnaKeys = Microsoft.Xna.Framework.Input.Keys;

namespace Gum.Avalonia.Canvas;

/// <summary>
/// Adapts an Avalonia <see cref="Control"/> to <see cref="IInputHostControl"/>. Avalonia has no
/// polled input, so this records pointer and key events on the control (handled ones included)
/// and hands them to <see cref="InputLibrary.Cursor"/> and <see cref="InputLibrary.Keyboard"/> when
/// they sample it each frame: the keys and the pointer's position as they are then, and every button
/// press and release in order, each with the position and modifier keys it was made with.
/// Positions and bounds are converted from the control's own device-independent units (DIU) to physical pixels, matching
/// <see cref="IInputHostControl"/>'s contract and the render target's physical-pixel sizing
/// (#4811, parity with the WPF head's #4681/#4682 fix) - otherwise hit-testing/dragging would
/// desync from the rendered content by the display's scale factor.
/// </summary>
public sealed class AvaloniaInputHostAdapter : IInputHostControl
{
    private readonly Control _control;
    private readonly SecondaryClickTracker _secondaryClick;
    private readonly AvaloniaModifierKeyState? _modifierKeyState;
    private readonly HashSet<XnaKeys> _keysDown = new HashSet<XnaKeys>();
    private readonly Queue<WaitingSample> _waiting = new Queue<WaitingSample>();
    // Where the newest waiting or handled sample has the pointer.
    private Point _sampledPosition;
    // When the newest pointer event happened, in seconds.
    private double _newestTime;
    // The state being handled; null between samples.
    private HostPointerState? _handled;
    private bool _isHandlingSamples;
    private bool _isInterrupted;
    private Action? _handleSample;
    private Point _pointerPosition;
    private bool _isLeftDown;
    private bool _isRightDown;
    private bool _isMiddleDown;
    private bool _isIgnoringHeldButtons;
    private CursorKind _cursorKind;
    private WindowBase? _window;

    /// <summary>
    /// Starts tracking input on <paramref name="control"/>. A macOS Ctrl+left press reads as the right
    /// button until it is released (#5555); <paramref name="operatingSystem"/> defaults to the one running.
    /// <paramref name="modifierKeyState"/> reports each press's and release's own modifiers while it is handled.
    /// </summary>
    public AvaloniaInputHostAdapter(Control control, AvaloniaModifierKeyState? modifierKeyState = null, IOperatingSystemInfo? operatingSystem = null)
    {
        _modifierKeyState = modifierKeyState;
        _control = control ?? throw new ArgumentNullException(nameof(control));
        _secondaryClick = new SecondaryClickTracker(operatingSystem ?? new OperatingSystemInfo());
        _pointerPosition = new Point(-1, -1);
        _sampledPosition = _pointerPosition;
        _cursorKind = CursorKind.Arrow;

        const RoutingStrategies routes = RoutingStrategies.Tunnel | RoutingStrategies.Bubble;
        control.AddHandler(InputElement.PointerMovedEvent, HandlePointer, routes, handledEventsToo: true);
        control.AddHandler(InputElement.PointerPressedEvent, HandlePointer, routes, handledEventsToo: true);
        control.AddHandler(InputElement.PointerReleasedEvent, HandlePointer, routes, handledEventsToo: true);
        // Exited and capture lost are routed directly to the control, not tunneled or bubbled.
        control.AddHandler(InputElement.PointerExitedEvent, HandlePointerExited, RoutingStrategies.Direct, handledEventsToo: true);
        control.AddHandler(InputElement.PointerCaptureLostEvent, HandleCaptureLost, RoutingStrategies.Direct, handledEventsToo: true);
        control.AddHandler(InputElement.KeyDownEvent, HandleKeyDown, routes, handledEventsToo: true);
        control.AddHandler(InputElement.KeyUpEvent, HandleKeyUp, routes, handledEventsToo: true);
        // A key released after either of these lands elsewhere, so nothing is held any more.
        control.LostFocus += (_, _) => HandleKeyboardInputLost();
        control.AttachedToVisualTree += (_, _) => TrackWindow();
        control.DetachedFromVisualTree += (_, _) => UntrackWindow();
        TrackWindow();
        if (modifierKeyState != null)
        {
            modifierKeyState.CommandStarting += HandleWaitingPointerSamples;
        }

        // A native OS drag-and-drop (dragging a tree item or a file from Explorer onto the
        // canvas) does not raise PointerMoved on the control it's hovering, so without this the
        // tracked position freezes at wherever the pointer was before the drag started and a
        // drop places the new instance there instead of under the cursor (#4704).
        control.AddHandler(DragDrop.DragEnterEvent, HandleDrag, routes, handledEventsToo: true);
        control.AddHandler(DragDrop.DragOverEvent, HandleDrag, routes, handledEventsToo: true);
        control.AddHandler(DragDrop.DropEvent, HandleDrag, routes, handledEventsToo: true);
    }

    /// <summary>
    /// Raised when the control loses keyboard focus or its window deactivates, after the held keys
    /// are forgotten: a key released after that never reaches the control.
    /// </summary>
    public event Action? KeyboardInputLost;

    /// <summary>
    /// Raised with the exception a sample threw in <see cref="HandleWaitingPointerSamples"/>, which then returns,
    /// so the input that called it still acts. Without a handler the exception goes to the caller.
    /// </summary>
    public event Action<Exception>? WaitingSampleFailed;

    /// <summary>
    /// Replaces the events' own timestamps when set. Tests use it so the machine's speed does not decide
    /// whether two clicks are a double-click.
    /// </summary>
    internal TimeProvider? ClockOverride { get; set; }

    /// <inheritdoc/>
    public bool Focused
    {
        get
        {
            // A focused control in an inactive window must not register clicks, or another
            // window sitting on top would still drive the canvas.
            Window? window = TopLevel.GetTopLevel(_control) as Window;
            return _control.IsFocused && window?.IsActive != false;
        }
    }

    /// <inheritdoc/>
    public int Width => ToPhysicalPixels(_control.Bounds.Width, RenderScaling);

    /// <inheritdoc/>
    public int Height => ToPhysicalPixels(_control.Bounds.Height, RenderScaling);

    private double RenderScaling => TopLevel.GetTopLevel(_control)?.RenderScaling ?? 1.0;

    /// <summary>
    /// Converts a device-independent (DIU) value to its physical-pixel equivalent for the given
    /// render scale, rounding to the nearest pixel. No clamping - unlike a render target's size, a
    /// control dimension or point coordinate can legitimately be zero or negative (e.g. the cursor
    /// outside the control, to the left of or above its origin). Pure/static so it's unit-testable
    /// without a live Avalonia visual tree.
    /// </summary>
    public static int ToPhysicalPixels(double diuValue, double dpiScale) =>
        (int)Math.Round(diuValue * dpiScale);

    /// <inheritdoc/>
    public CursorKind Cursor
    {
        get => _cursorKind;
        set
        {
            _cursorKind = value;
            _control.Cursor = new AvaloniaCursor(ToStandardCursor(value));
        }
    }

    /// <inheritdoc/>
    public HostPointerState GetPointerState() => _handled ?? CurrentState();

    /// <inheritdoc/>
    /// <remarks>
    /// When handling a sample throws or opens a dialog, the samples after it are dropped and every button
    /// is let go of: they were made for a canvas that no longer looks the same.
    /// </remarks>
    public void HandlePointerSamples(Action handleSample)
    {
        if (_isHandlingSamples)
        {
            // Only a dialog's message loop draws a frame in here.
            Interrupt();
            return;
        }
        _handleSample = handleSample;
        _isHandlingSamples = true;
        _isInterrupted = false;
        bool isDone = false;
        try
        {
            bool handledAny = false;
            while (!_isInterrupted && _waiting.TryDequeue(out WaitingSample waiting))
            {
                Handle(waiting.State, waiting.Modifiers);
                handledAny = true;
            }
            if (!_isInterrupted && (!handledAny || _pointerPosition != _sampledPosition))
            {
                _sampledPosition = _pointerPosition;
                Handle(CurrentState(), modifiers: null);
            }
            isDone = true;
        }
        finally
        {
            _isHandlingSamples = false;
            if (!isDone)
            {
                DropSamples();
            }
        }

        void Handle(HostPointerState state, KeyModifiers? modifiers)
        {
            _handled = state;
            SetReplayedModifiers(modifiers);
            try
            {
                handleSample();
            }
            finally
            {
                _handled = null;
                SetReplayedModifiers(null);
            }
        }
    }

    /// <inheritdoc/>
    public void HandleWaitingPointerSamples()
    {
        if (_waiting.Count > 0 && !_isHandlingSamples && _handleSample != null)
        {
            try
            {
                HandlePointerSamples(_handleSample);
            }
            catch (Exception exception) when (WaitingSampleFailed != null)
            {
                WaitingSampleFailed(exception);
            }
        }
    }

    private void Interrupt()
    {
        _isInterrupted = true;
        DropSamples();
    }

    private void DropSamples()
    {
        _waiting.Clear();
        _handled = null;
        SetReplayedModifiers(null);
        LetGoOfButtons();
    }

    private void SetReplayedModifiers(KeyModifiers? modifiers)
    {
        if (_modifierKeyState != null)
        {
            _modifierKeyState.Replayed = modifiers;
        }
    }

    private HostPointerState CurrentState() =>
        new HostPointerState((float)_pointerPosition.X, (float)_pointerPosition.Y, _isLeftDown, _isRightDown, _isMiddleDown,
            time: _newestTime);

    private void AddSample(KeyModifiers modifiers)
    {
        _waiting.Enqueue(new WaitingSample(CurrentState(), modifiers));
        _sampledPosition = _pointerPosition;
    }

    /// <inheritdoc/>
    public KeyboardState GetKeyboardState()
    {
        XnaKeys[] keys = new XnaKeys[_keysDown.Count];
        _keysDown.CopyTo(keys);
        return new KeyboardState(keys);
    }

    /// <summary>Maps an Avalonia key to the XNA key the polled editor input speaks, or null.</summary>
    public static XnaKeys? ToXnaKey(Key key) => key switch
    {
        Key.Return => XnaKeys.Enter,
        Key.LeftCtrl => XnaKeys.LeftControl,
        Key.RightCtrl => XnaKeys.RightControl,
        // Cmd on macOS.
        Key.LWin => XnaKeys.LeftWindows,
        Key.RWin => XnaKeys.RightWindows,
        Key.OemPeriod => XnaKeys.OemPeriod,
        Key.OemComma => XnaKeys.OemComma,
        _ => Enum.TryParse(key.ToString(), ignoreCase: true, out XnaKeys parsed) ? parsed : null,
    };

    /// <summary>Maps a neutral cursor kind to the Avalonia standard cursor that draws it.</summary>
    public static StandardCursorType ToStandardCursor(CursorKind kind) => kind switch
    {
        CursorKind.Cross => StandardCursorType.Cross,
        CursorKind.Hand => StandardCursorType.Hand,
        CursorKind.SizeAll => StandardCursorType.SizeAll,
        CursorKind.SizeNS => StandardCursorType.SizeNorthSouth,
        CursorKind.SizeWE => StandardCursorType.SizeWestEast,
        CursorKind.SizeNESW => StandardCursorType.TopRightCorner,
        CursorKind.SizeNWSE => StandardCursorType.TopLeftCorner,
        _ => StandardCursorType.Arrow,
    };

    private void HandlePointer(object? sender, PointerEventArgs e)
    {
        _pointerPosition = ToPhysicalPixels(e.GetPosition(_control));
        _newestTime = ClockOverride is { } clock
            ? clock.GetTimestamp() / (double)clock.TimestampFrequency
            : e.Timestamp / 1000.0;
        PointerPointProperties properties = e.GetCurrentPoint(_control).Properties;
        // SecondaryClickHook raises a right press in place of a secondary click's left press, and this
        // control sees both, the left one as handled; the tracker makes both read as the right button.
        _secondaryClick.Track(properties.PointerUpdateKind, e.KeyModifiers);
        if (_isIgnoringHeldButtons)
        {
            bool isAnyDown = properties.IsLeftButtonPressed || properties.IsRightButtonPressed || properties.IsMiddleButtonPressed;
            if (isAnyDown && e is not PointerPressedEventArgs)
            {
                return;
            }
            _isIgnoringHeldButtons = false;
        }
        bool isSecondary = _secondaryClick.IsActive;
        bool isLeftDown = properties.IsLeftButtonPressed && !isSecondary;
        bool isRightDown = properties.IsRightButtonPressed || (properties.IsLeftButtonPressed && isSecondary);
        bool isMiddleDown = properties.IsMiddleButtonPressed;
        // The same event arrives on both routes, and is a change only the first time.
        if (isLeftDown == _isLeftDown && isRightDown == _isRightDown && isMiddleDown == _isMiddleDown)
        {
            return;
        }
        if (_pointerPosition != _sampledPosition)
        {
            // The pointer got here before the button changed: a hover before a press, a drag before a release.
            AddSample(e.KeyModifiers);
        }
        _isLeftDown = isLeftDown;
        _isRightDown = isRightDown;
        _isMiddleDown = isMiddleDown;
        AddSample(e.KeyModifiers);
    }

    private void HandleDrag(object? sender, DragEventArgs e)
    {
        _pointerPosition = ToPhysicalPixels(e.GetPosition(_control));
    }

    private Point ToPhysicalPixels(Point diuPosition)
    {
        double scale = RenderScaling;
        return new Point(ToPhysicalPixels(diuPosition.X, scale), ToPhysicalPixels(diuPosition.Y, scale));
    }

    // The last in-bounds position must not outlive the pointer's visit: Cursor.IsInWindow reads any
    // position inside the bounds as "over the canvas", and the canvas then clears a highlight the tree
    // set while the pointer is over the tree (#4694). A captured pointer raises no exit, so a drag
    // that leaves the canvas keeps its position.
    private void HandlePointerExited(object? sender, PointerEventArgs e)
    {
        _pointerPosition = new Point(-1, -1);
    }

    // Raised after a normal release too. A button that is still held stays let go until the next press, or the next
    // move over the canvas would read as a new press.
    private void HandleCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        bool wasHeld = _isLeftDown || _isRightDown || _isMiddleDown;
        if (ToolLog.IsEnabled && wasHeld)
        {
            ToolLog.Write("gesture.captureLost", detail: $"let go of held buttons: left {_isLeftDown}, right {_isRightDown}, middle {_isMiddleDown}");
        }
        LetGoOfButtons();
        if (wasHeld)
        {
            AddSample(_modifierKeyState?.Current ?? KeyModifiers.None);
        }
    }

    private void LetGoOfButtons()
    {
        _isIgnoringHeldButtons = true;
        _isLeftDown = false;
        _isRightDown = false;
        _isMiddleDown = false;
    }

    private void TrackWindow()
    {
        UntrackWindow();
        _window = TopLevel.GetTopLevel(_control) as WindowBase;
        if (_window != null)
        {
            _window.Deactivated += HandleWindowDeactivated;
            _window.AddHandler(InputElement.PointerPressedEvent, HandleWindowPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        }
    }

    private void UntrackWindow()
    {
        if (_window != null)
        {
            _window.Deactivated -= HandleWindowDeactivated;
            _window.RemoveHandler(InputElement.PointerPressedEvent, HandleWindowPressed);
            _window = null;
        }
    }

    // A press in another panel acts at once, and moves the focus the waiting clicks need.
    private void HandleWindowPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is not Visual source || (source != _control && !_control.IsVisualAncestorOf(source)))
        {
            HandleWaitingPointerSamples();
        }
    }

    private void HandleWindowDeactivated(object? sender, EventArgs e)
    {
        if (_isHandlingSamples)
        {
            // The sample being handled opened a dialog.
            Interrupt();
        }
        HandleKeyboardInputLost();
    }

    private void HandleKeyboardInputLost()
    {
        _keysDown.Clear();
        KeyboardInputLost?.Invoke();
    }

    private void HandleKeyDown(object? sender, KeyEventArgs e)
    {
        if (ToXnaKey(e.Key) is XnaKeys key)
        {
            _keysDown.Add(key);
        }
    }

    private void HandleKeyUp(object? sender, KeyEventArgs e)
    {
        if (ToXnaKey(e.Key) is XnaKeys key)
        {
            _keysDown.Remove(key);
        }
    }

    /// <summary>The pointer right after a press or release (or the move before one), until a frame handles it.</summary>
    private readonly record struct WaitingSample(HostPointerState State, KeyModifiers Modifiers);
}
