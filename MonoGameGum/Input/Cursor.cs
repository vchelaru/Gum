#if MONOGAME || KNI || XNA4 || FNA
#define XNALIKE
#endif

using Gum.Wireframe;
using System;

#if XNALIKE
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;
using RenderingLibrary;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics;
#else
using System.Numerics;
using Matrix = System.Numerics.Matrix3x2;
#endif

namespace Gum.Input;

/// <summary>
/// A cursor implementation providing mouse and touch input functionality.
/// This class includes properties necessary for interacting with Gum UI elements, such 
/// as push, click, and position tracking.
/// </summary>
public partial class Cursor : ICursor
{
    Cursors? _customCursor;

    partial void ApplyHostCustomCursor(Cursors? value);

    /// <summary>
    /// Gets or sets the custom mouse cursor to display within the application window.
    /// </summary>
    /// <remarks>Setting this property changes the mouse cursor to the specified value. If set to <see
    /// langword="null"/>, the default arrow cursor is used. The available cursor options may vary depending on platform
    /// support.</remarks>
    public Cursors? CustomCursor 
    {
        get => _customCursor;
        set
        {
            _customCursor = value;

#if MONOGAME || KNI
            switch (value)
            {
                case Cursors.Arrow:
                case null:
                    Microsoft.Xna.Framework.Input.Mouse.SetCursor(MouseCursor.Arrow);
                    break;
                case Cursors.SizeNS:
                    Microsoft.Xna.Framework.Input.Mouse.SetCursor(MouseCursor.SizeNS);

                    break;
                case Cursors.SizeWE:
                    Microsoft.Xna.Framework.Input.Mouse.SetCursor(MouseCursor.SizeWE);

                    break;

                case Cursors.SizeNWSE:
                    Microsoft.Xna.Framework.Input.Mouse.SetCursor(MouseCursor.SizeNWSE);

                    break;
                case Cursors.SizeNESW:
                    Microsoft.Xna.Framework.Input.Mouse.SetCursor(MouseCursor.SizeNESW);

                    break;
            }
#endif

#if RAYLIB
            switch (value)
            {
                case Cursors.Arrow:
                case null:
                    // Horizontal resize

                    Raylib.SetMouseCursor(MouseCursor.Arrow);
                    break;
                case Cursors.SizeNS:
                    Raylib.SetMouseCursor(MouseCursor.ResizeNs);

                    break;
                case Cursors.SizeWE:
                    Raylib.SetMouseCursor(MouseCursor.ResizeEw);

                    break;

                case Cursors.SizeNWSE:
                    Raylib.SetMouseCursor(MouseCursor.ResizeNwse);

                    break;
                case Cursors.SizeNESW:
                    Raylib.SetMouseCursor(MouseCursor.ResizeNesw);

                    break;
            }
#endif

            // Hosts with their own cursor API (Silk) implement this in their Cursor.<Host>.cs.
            ApplyHostCustomCursor(value);

#if SOKOL
            switch (value)
            {
                case Cursors.Arrow:
                case null:
                    Sokol.SApp.sapp_set_mouse_cursor(Sokol.SApp.sapp_mouse_cursor.SAPP_MOUSECURSOR_ARROW);
                    break;
                case Cursors.SizeNS:
                    Sokol.SApp.sapp_set_mouse_cursor(Sokol.SApp.sapp_mouse_cursor.SAPP_MOUSECURSOR_RESIZE_NS);
                    break;
                case Cursors.SizeWE:
                    Sokol.SApp.sapp_set_mouse_cursor(Sokol.SApp.sapp_mouse_cursor.SAPP_MOUSECURSOR_RESIZE_EW);
                    break;
                case Cursors.SizeNWSE:
                    Sokol.SApp.sapp_set_mouse_cursor(Sokol.SApp.sapp_mouse_cursor.SAPP_MOUSECURSOR_RESIZE_NWSE);
                    break;
                case Cursors.SizeNESW:
                    Sokol.SApp.sapp_set_mouse_cursor(Sokol.SApp.sapp_mouse_cursor.SAPP_MOUSECURSOR_RESIZE_NESW);
                    break;
            }
#endif
        }
    }

    /// <summary>
    /// Gets or sets the transformation matrix applied to the object, used to determine the cursor's position
    /// when interacting with Gum UI elements.
    /// </summary>
    /// <remarks>The transformation matrix defines how the object's coordinates are mapped, including
    /// translation, rotation, scaling, or skewing. This is often used when Gum is rendered
    /// on a render target, or in a modified viewport.</remarks>
    public Matrix TransformMatrix { get; set; } = Matrix.Identity;

    /// <summary>
    /// Maps the device position (the mouse, or the first touch, in window pixels) to the position Gum
    /// hit-tests against. It runs every frame before <see cref="TransformMatrix"/>, on every host, except
    /// while something of the host's own, such as a Godot control, covers the UI.
    /// Return null when the pointer is not over the UI (for example a ray that misses a 3D quad showing
    /// the UI); <see cref="X"/> and <see cref="Y"/> then move off the canvas so nothing is hovered or pushed.
    /// <see cref="XChange"/> and <see cref="YChange"/> are 0 on the frame the pointer enters or leaves the UI.
    /// <see cref="PrimaryPush"/> and <see cref="PrimaryDown"/> already hold this frame's values when it
    /// runs, so a mapper can clamp a drag that started on the UI instead of returning null.
    /// </summary>
    public Func<Vector2, Vector2?>? PositionMapper { get; set; }

    // Where X and Y go when PositionMapper or the host reports the pointer is not over the UI.
    const int OffUiCoordinate = -1_000_000;
    bool _isOffUi;

#if XNALIKE
    // ICursor is platform-neutral, so it exposes the 2D part of the XNA matrix.
    System.Numerics.Matrix3x2 ICursor.TransformMatrix => new System.Numerics.Matrix3x2(
        TransformMatrix.M11, TransformMatrix.M12,
        TransformMatrix.M21, TransformMatrix.M22,
        TransformMatrix.M41, TransformMatrix.M42);
#endif

    /// <summary>
    /// Gets the most recent input device used to interact with the application. This is used
    /// to modify how behavior is interpreted, such as whether to consider cursor hover states.
    /// </summary>
    public InputDevice LastInputDevice
    {
        get;
        private set;
    } = InputDevice.Mouse;

    /// <summary>
    /// The cursor's Y position in screen space (pixels from left of the window).
    /// This is measured in screen pixels, and does not consider camera zoom.
    /// For zoom, see <see cref="XRespectingGumZoomAndBounds"/>.
    /// </summary>
    public int X { get; private set; }

    /// <summary>
    /// Returns the cursor's horizontal position considering camera zoom and the graphics device viewport bounds.
    /// </summary>
    /// <returns>The cursor's position</returns>
    public float XRespectingGumZoomAndBounds()
    {
        var renderer = global::RenderingLibrary.SystemManagers.Default.Renderer;
        var zoom = renderer.Camera.Zoom;
        // No viewport (no GraphicsDevice, as in headless tests) means no offset.
        return ((X - (GetViewportLeft() ?? 0)) / zoom) + renderer.Camera.X;
    }

    /// <summary>
    /// The cursor's Y position in screen space (pixels from top of the window).
    /// This is measured in screen pixels, and does not consider camera zoom.
    /// For zoom, see <see cref="YRespectingGumZoomAndBounds"/>.
    /// </summary>
    public int Y { get; private set; }

    /// <summary>
    /// Returns the cursor's vertical position considering the camera zoom and the graphics device viewport bounds.
    /// </summary>
    /// <returns>The cursor's position</returns>
    public float YRespectingGumZoomAndBounds()
    {
        var renderer = global::RenderingLibrary.SystemManagers.Default.Renderer;
        var zoom = renderer.Camera.Zoom;
        // No viewport (no GraphicsDevice, as in headless tests) means no offset.
        return ((Y - (GetViewportTop() ?? 0)) / zoom) + renderer.Camera.Y;
    }

    /// <summary>
    /// Gets the value of the X value last frame, used to calculate changes.
    /// </summary>
    public int LastX { get; private set; }

    /// <summary>
    /// Gets the value of the Y value last frame, used to calculate changes.
    /// </summary>
    public int LastY { get; private set; }

    /// <summary>
    /// Returns the screen space (in pixels) change on the X axis since the last frame.
    /// </summary>
    public int XChange => X - LastX;

    /// <summary>
    /// Returns the screen space (in pixel) change on the Y axis since the last frame.
    /// </summary>
    public int YChange => Y - LastY;

    /// <summary>
    /// Gets the amount of scroll wheel movement since the last frame, measured in detents.
    /// </summary>
    /// <remarks>A detent represents a single notch or click of the scroll wheel, typically corresponding to a
    /// value of 120 units. This property is useful for detecting discrete scroll actions in input handling
    /// scenarios. Movement below a detent, as trackpads and high-resolution wheels report, adds up over frames
    /// until it makes one.</remarks>
    public int ScrollWheelChange { get; private set; }

    const int ScrollUnitsPerDetent = 120;

    // Scrolled units that do not make a detent yet.
    int _partialDetentUnits;

    void UpdateScrollWheelChange()
    {
        int units = _mouseState.ScrollWheelValue - mLastFrameMouseState.ScrollWheelValue;
        // Scrolling back starts over, so a leftover never takes away from a whole detent the other way.
        if (Math.Sign(units) == -Math.Sign(_partialDetentUnits))
        {
            _partialDetentUnits = 0;
        }
        _partialDetentUnits += units;
        ScrollWheelChange = _partialDetentUnits / ScrollUnitsPerDetent;
        _partialDetentUnits %= ScrollUnitsPerDetent;
    }

    /// <summary>
    /// The movement rate of the controlling input (usually mouse) on the z axis. 
    /// For the mouse this refers to the scroll wheel.
    /// </summary>
    public float ZVelocity => ScrollWheelChange;

    /// <summary>
    /// Gets a value indicating whether a primary input action, such as a mouse left button press or a new touch, was
    /// initiated during the current frame.
    /// </summary>
    /// <remarks>This property detects the start of a primary input event, which may originate from either a
    /// mouse or a touch device depending on the last input used. It is typically used to determine when the user begins
    /// an interaction, such as clicking or tapping, in real-time input scenarios.</remarks>
    public bool PrimaryPush
    {
        get
        {
            if(LastInputDevice == InputDevice.Mouse)
            {
                return this.mLastFrameMouseState.LeftButton == ButtonState.Released &&
                    this._mouseState.LeftButton == ButtonState.Pressed;
            }
            else
            {
                return _touchCollection.Count > 0 && _lastFrameTouchCollection.Count == 0;
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether the primary input action is currently active, such as a mouse left button press
    /// or a touch contact.
    /// </summary>
    /// <remarks>This property reflects the state of the primary input based on the last input device used. If
    /// the mouse is the last input device, it returns <see langword="true"/> when the left mouse button is pressed. If
    /// touch is the last input device, it returns <see langword="true"/> when there is at least one active touch
    /// contact.</remarks>
    public bool PrimaryDown
    {
        get
        {
            if(LastInputDevice == InputDevice.Mouse)
            {
                return this._mouseState.LeftButton == ButtonState.Pressed;
            }
            else
            {
                return _touchCollection.Count > 0;
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether a primary click input was detected in the current frame, either from a mouse or
    /// a touch device.
    /// </summary>
    /// <remarks>A primary click is considered to have occurred when the left mouse button is released after
    /// being pressed, or when all touch points are released after being present in the previous frame. This property is
    /// typically used to detect user selection or activation actions in input handling scenarios.</remarks>
    public bool PrimaryClick
    {
        get
        {
            if (LastInputDevice == InputDevice.Mouse)
            {
                return this.mLastFrameMouseState.LeftButton == ButtonState.Pressed &&
                    this._mouseState.LeftButton == ButtonState.Released;
            }
            else
            {
                return _touchCollection.Count == 0 && _lastFrameTouchCollection.Count > 0;
            }
        }
    }

    /// <summary>
    /// Whether this frame's primary click completes a double click: it came within
    /// <see cref="MaximumSecondsBetweenClickForDoubleClick"/> of the previous click, near it (see
    /// <see cref="MouseDoubleClickTolerance"/> and <see cref="TouchDoubleClickTolerance"/>), and
    /// neither release ended a drag.
    /// </summary>
    public bool PrimaryDoubleClick => _primaryClicks.DoubleClick;

    /// <summary>
    /// Whether this frame's primary push came soon after, and near, the previous push.
    /// </summary>
    public bool PrimaryDoublePush => _primaryClicks.DoublePush;

    /// <summary>
    /// Whether the primary button was clicked without the pointer leaving the drag dead zone around the push
    /// (see <see cref="MouseDragThreshold"/> and <see cref="TouchDragThreshold"/>).
    /// </summary>
    public bool PrimaryClickNoSlide => PrimaryClick && !_primaryClicks.HasDraggedSincePush;

    public bool SecondaryPush
    {
        get
        {
            if (LastInputDevice == InputDevice.Mouse)
            {
                return this.mLastFrameMouseState.RightButton == ButtonState.Released &&
                    this._mouseState.RightButton == ButtonState.Pressed;
            }
            else
            {
                return false;
            }
        }
    }

    public bool SecondaryDown
    {
        get
        {
            if (LastInputDevice == InputDevice.Mouse)
            {
                return this._mouseState.RightButton == ButtonState.Pressed;
            }
            else
            {
                return false;
            }
        }
    }

    public bool SecondaryClick
    {
        get
        {
            if (LastInputDevice == InputDevice.Mouse)
            {
                return this.mLastFrameMouseState.RightButton == ButtonState.Pressed &&
                    this._mouseState.RightButton == ButtonState.Released;
            }
            else
            {
                return false;
            }
        }
    }

    public bool SecondaryDoubleClick => _secondaryClicks.DoubleClick;

    public bool MiddlePush
    {
        get
        {
            return this.mLastFrameMouseState.MiddleButton == ButtonState.Released &&
                this._mouseState.MiddleButton == ButtonState.Pressed;
        }
    }

    public bool MiddleDown
    {
        get
        {
            return this._mouseState.MiddleButton == ButtonState.Pressed;
        }
    }

    public bool MiddleClick
    {
        get
        {
            return this.mLastFrameMouseState.MiddleButton == ButtonState.Pressed &&
                this._mouseState.MiddleButton == ButtonState.Released;
        }
    }

    public bool MiddleDoubleClick => _middleClicks.DoubleClick;

    // This property follows the FRB naming conventions.
    // This is confusing for a number of reasons:
    // 1. What is a "window"? We have a Window class in forms, but property is not necessarily
    //    a Window. It could be anything.
    // 2. This actually represents a "runtime" or "visual", so we probably should have this be VisualPushed
    //    to follow the more modern naming conventions.
    // 3. Users may want to know which FrameworkElement was pushed without having to do casting. This should
    //    change in .NET 10 with extension properties.
    [Obsolete("Use VisualPushed instead")]
    public InteractiveGue? WindowPushed 
    { 
        get => VisualPushed;
        set => VisualPushed = value;
    }

    /// <summary>
    /// Gets or sets the Visual that was under the cursor when the cursor (left button)
    /// was pushed.
    /// </summary>
    public InteractiveGue? VisualPushed { get; set; }

    /// <summary>
    /// Gets or sets the Visual that was under the cursor when the cursor right button
    /// was pushed.
    /// </summary>
    public InteractiveGue? VisualRightPushed { get; set; }

    [Obsolete("Use VisualOver instead")]
    public InteractiveGue? WindowOver
    {
        get => VisualOver;
        set => VisualOver = value;
    }

    /// <summary>
    /// Gets or sets the Visual that was under the cursor the last time it was updated.
    /// </summary>
    public InteractiveGue? VisualOver { get; set; }

    MouseState _mouseState;
    MouseState mLastFrameMouseState = new MouseState();

    TouchCollection _touchCollection = new TouchCollection();
    TouchCollection _lastFrameTouchCollection = new TouchCollection();

    public const float MaximumSecondsBetweenClickForDoubleClick = .25f;

    /// <summary>
    /// How far, in <see cref="X"/>/<see cref="Y"/> units on either axis, the second click of a mouse
    /// double click may land from the first. Defaults to 4, the width of Windows' double-click rectangle.
    /// </summary>
    public float MouseDoubleClickTolerance { get; set; } = 4;

    /// <summary>
    /// How far, in <see cref="X"/>/<see cref="Y"/> units on either axis, the second tap of a touch
    /// double tap may land from the first. Defaults to 250, roughly Android's 100dp double-tap slop
    /// on a typical phone. Gum does not read the display density, so a game that knows it can set
    /// this to 100 * density for an exact match.
    /// </summary>
    public float TouchDoubleClickTolerance { get; set; } = 250;

    /// <summary>
    /// How far, in <see cref="X"/>/<see cref="Y"/> units on either axis, the mouse may move while a
    /// button is held before the press counts as a drag. A release that ends a drag is still a click
    /// but cannot start or complete a double click. Defaults to 6.
    /// </summary>
    public float MouseDragThreshold { get; set; } = 6;

    /// <summary>
    /// How far, in <see cref="X"/>/<see cref="Y"/> units on either axis, a touch may move before it
    /// counts as a drag. A release that ends a drag cannot start or complete a double tap.
    /// Defaults to 20, roughly Android's 8dp touch slop on a typical phone.
    /// </summary>
    public float TouchDragThreshold { get; set; } = 20;

    /// <summary>
    /// Whether this cursor runs on a mobile device. When true, <see cref="Activity(double)"/> reads
    /// only touch input and ignores the mouse. Defaults to true on Android and iOS. A host whose runtime
    /// can't report the platform (netstandard2.1, such as Unity) sets this itself.
    /// </summary>
    public bool IsMobile { get; set; }
#if NET5_0_OR_GREATER
        = System.OperatingSystem.IsAndroid() || System.OperatingSystem.IsIOS();
#endif
#if XNALIKE
    private readonly GameWindow? _gameWindow;
#endif
    readonly ButtonClickTracker _primaryClicks = new ButtonClickTracker();
    readonly ButtonClickTracker _secondaryClicks = new ButtonClickTracker();
    readonly ButtonClickTracker _middleClicks = new ButtonClickTracker();

    public double LastPrimaryClickTime => _primaryClicks.LastClickTime;
    public double LastPrimaryPushTime => _primaryClicks.LastPushTime;

#if XNALIKE
public Cursor(Microsoft.Xna.Framework.GameWindow? gameWindow)
    {
        _gameWindow = gameWindow;

    }
#else
    public Cursor()
    {

    }
#endif


    /// <summary>Mouse buttons as bits, with the values of the DOM <c>MouseEvent.buttons</c> mask.</summary>
    [Flags]
    public enum MouseButtonFlags
    {
        None = 0,
        Left = 1,
        Right = 2,
        Middle = 4,
    }

    // Button transitions reported by a platform that raises button events (a KNI or MonoGame browser build, #9129),
    // oldest first. Polling once per frame misses presses and releases that land between two frames,
    // so Activity plays these out one per frame instead; with none queued it uses the polled state.
    readonly struct ButtonTransition
    {
        public ButtonTransition(MouseButtonFlags buttons, bool isDown, int? x, int? y, (int Width, int Height)? surfaceSize, double time)
        {
            Buttons = buttons;
            IsDown = isDown;
            X = x;
            Y = y;
            SurfaceSize = surfaceSize;
            Time = time;
        }

        public MouseButtonFlags Buttons { get; }
        public bool IsDown { get; }
        // Where the pointer was when the event happened, in the same units as the polled mouse; null if unknown.
        public int? X { get; }
        public int? Y { get; }
        // The size of the surface X and Y were measured on when the event happened; null if unknown.
        public (int Width, int Height)? SurfaceSize { get; }
        // TransitionClock when the event happened.
        public double Time { get; }
    }

    readonly System.Collections.Generic.Queue<ButtonTransition> _buttonTransitions =
        new System.Collections.Generic.Queue<ButtonTransition>();
    // The buttons held once every queued transition has played. Meaningful only while the queue is not empty.
    MouseButtonFlags _buttonsDownAfterQueue;

    /// <summary>
    /// Seconds on a steady clock. A recorded transition notes this time, so a transition that plays
    /// frames later still counts toward double clicks by when it happened, not when it played.
    /// </summary>
    internal Func<double> TransitionClock { get; set; } =
        () => System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;

    // How long ago, in seconds, the transition played this frame happened. 0 when none played.
    double _playedTransitionAge;

    /// <summary>
    /// The current pixel size of the surface that recorded event positions are measured on (the game canvas in
    /// a MonoGame web build), or null if unknown. A transition recorded at another size plays at the same spot
    /// scaled to this size, because the engine can resize the canvas between the event and the frame that plays
    /// it, such as on its first frames (#9373).
    /// </summary>
    internal Func<(int Width, int Height)?>? ReadEventSurfaceSize { get; set; }

    // A recorded position moved to the same spot on the surface at its current size.
    (int X, int Y) ToCurrentSurface(int x, int y, (int Width, int Height)? recordedSize)
    {
        (int Width, int Height)? currentSize = recordedSize == null ? null : ReadEventSurfaceSize?.Invoke();
        if (recordedSize is not { Width: > 0, Height: > 0 } recorded || currentSize is not { } current || current == recorded)
        {
            return (x, y);
        }
        return ((int)((long)x * current.Width / recorded.Width), (int)((long)y * current.Height / recorded.Height));
    }

    /// <summary>
    /// Records that buttons are down, from a platform that raises button events. Buttons already down
    /// are ignored. Each change plays out on its own frame, so presses and releases that land between
    /// two frames still push and click, in order. <paramref name="surfaceSize"/> is the size of the surface
    /// <paramref name="x"/> and <paramref name="y"/> were measured on (see <see cref="ReadEventSurfaceSize"/>).
    /// </summary>
    internal void RecordMouseButtonsDown(MouseButtonFlags buttons, int? x = null, int? y = null,
        (int Width, int Height)? surfaceSize = null)
    {
        MouseButtonFlags held = ButtonsDownAfterQueue();
        MouseButtonFlags pressed = buttons & ~held;
        if (pressed != MouseButtonFlags.None)
        {
            _buttonTransitions.Enqueue(new ButtonTransition(pressed, isDown: true, x, y, surfaceSize, TransitionClock()));
            _buttonsDownAfterQueue = held | pressed;
        }
    }

    /// <summary>Records that buttons are up. Buttons already up are ignored. See <see cref="RecordMouseButtonsDown"/>.</summary>
    internal void RecordMouseButtonsUp(MouseButtonFlags buttons, int? x = null, int? y = null,
        (int Width, int Height)? surfaceSize = null)
    {
        MouseButtonFlags held = ButtonsDownAfterQueue();
        MouseButtonFlags released = buttons & held;
        if (released != MouseButtonFlags.None)
        {
            _buttonTransitions.Enqueue(new ButtonTransition(released, isDown: false, x, y, surfaceSize, TransitionClock()));
            _buttonsDownAfterQueue = held & ~released;
        }
    }

    MouseButtonFlags ButtonsDownAfterQueue()
    {
        if (_buttonTransitions.Count > 0)
        {
            return _buttonsDownAfterQueue;
        }
        MouseButtonFlags held = MouseButtonFlags.None;
        if (_mouseState.LeftButton == ButtonState.Pressed) held |= MouseButtonFlags.Left;
        if (_mouseState.RightButton == ButtonState.Pressed) held |= MouseButtonFlags.Right;
        if (_mouseState.MiddleButton == ButtonState.Pressed) held |= MouseButtonFlags.Middle;
        return held;
    }

    // Plays the oldest queued transition. A button it does not touch keeps last frame's state while
    // later transitions for it are still queued, and otherwise takes the polled state.
    MouseState ApplyButtonTransitions(MouseState polled)
    {
        _playedTransitionAge = 0;
        if (_buttonTransitions.Count == 0)
        {
            return polled;
        }

        ButtonTransition transition = _buttonTransitions.Dequeue();
        _playedTransitionAge = Math.Max(0, TransitionClock() - transition.Time);
        MouseButtonFlags stillQueued = MouseButtonFlags.None;
        foreach (ButtonTransition later in _buttonTransitions)
        {
            stillQueued |= later.Buttons;
        }

        ButtonState left = ResolveButton(MouseButtonFlags.Left, transition, stillQueued, _mouseState.LeftButton, polled.LeftButton);
        ButtonState middle = ResolveButton(MouseButtonFlags.Middle, transition, stillQueued, _mouseState.MiddleButton, polled.MiddleButton);
        ButtonState right = ResolveButton(MouseButtonFlags.Right, transition, stillQueued, _mouseState.RightButton, polled.RightButton);

        // A push or click is hit-tested where it happened, not where the pointer has moved since.
        int x = polled.X;
        int y = polled.Y;
        if (transition.X != null && transition.Y != null)
        {
            (x, y) = ToCurrentSurface(transition.X.Value, transition.Y.Value, transition.SurfaceSize);
        }
#if XNALIKE
        return new MouseState(x, y, polled.ScrollWheelValue, left, middle, right,
            polled.XButton1, polled.XButton2);
#else
        polled.X = x;
        polled.Y = y;
        polled.LeftButton = left;
        polled.MiddleButton = middle;
        polled.RightButton = right;
        return polled;
#endif
    }

    static ButtonState ResolveButton(MouseButtonFlags button, ButtonTransition transition,
        MouseButtonFlags stillQueued, ButtonState lastFrame, ButtonState polled)
    {
        if ((transition.Buttons & button) != 0)
        {
            return transition.IsDown ? ButtonState.Pressed : ButtonState.Released;
        }
        return (stillQueued & button) != 0 ? lastFrame : polled;
    }

#if XNALIKE
    // The touch counterpart of the button transitions (#9240): whether the first touch went down or up,
    // and where, as a browser reported it. Activity plays these one per frame, so a tap that starts and
    // ends between two frames, which the polled touch panel never sees, still pushes and clicks.
    readonly struct TouchTransition
    {
        public TouchTransition(bool isDown, int x, int y, (int Width, int Height)? surfaceSize)
        {
            IsDown = isDown;
            X = x;
            Y = y;
            SurfaceSize = surfaceSize;
        }

        public bool IsDown { get; }
        public int X { get; }
        public int Y { get; }
        // The size of the surface X and Y were measured on; null if unknown.
        public (int Width, int Height)? SurfaceSize { get; }
    }

    readonly System.Collections.Generic.Queue<TouchTransition> _touchTransitions =
        new System.Collections.Generic.Queue<TouchTransition>();
    // Whether a touch is down once every queued transition has played. Meaningful only while the queue is not empty.
    bool _isTouchDownAfterQueue;

    /// <summary>
    /// Records that a touch went down at a position in touch-panel units, from a platform that raises
    /// touch events. Ignored while a touch is already down. See <see cref="RecordMouseButtonsDown"/>.
    /// </summary>
    internal void RecordTouchDown(int x, int y, (int Width, int Height)? surfaceSize = null)
    {
        if (!IsTouchDownAfterQueue())
        {
            _touchTransitions.Enqueue(new TouchTransition(isDown: true, x, y, surfaceSize));
            _isTouchDownAfterQueue = true;
        }
    }

    /// <summary>Records that the last touch went up. Ignored while no touch is down. See <see cref="RecordTouchDown"/>.</summary>
    internal void RecordTouchUp(int x, int y, (int Width, int Height)? surfaceSize = null)
    {
        if (IsTouchDownAfterQueue())
        {
            _touchTransitions.Enqueue(new TouchTransition(isDown: false, x, y, surfaceSize));
            _isTouchDownAfterQueue = false;
        }
    }

    bool IsTouchDownAfterQueue() =>
        _touchTransitions.Count > 0 ? _isTouchDownAfterQueue : _touchCollection.Count > 0;

    // Plays the oldest queued touch transition. A down keeps the polled touches when the panel has
    // them, and otherwise is one touch where the event happened; an up is no touches.
    TouchCollection ApplyTouchTransitions(TouchCollection polled)
    {
        if (_touchTransitions.Count == 0)
        {
            return polled;
        }

        TouchTransition transition = _touchTransitions.Dequeue();
        if (!transition.IsDown)
        {
            return new TouchCollection();
        }
        if (polled.Count > 0)
        {
            return polled;
        }
        (int x, int y) = ToCurrentSurface(transition.X, transition.Y, transition.SurfaceSize);
        return new TouchCollection(new[] { new TouchLocation(0, TouchLocationState.Pressed, new Vector2(x, y)) });
    }
#endif

    public void ClearInputValues()
    {
        _buttonTransitions.Clear();
#if XNALIKE
        _touchTransitions.Clear();
#endif

        _lastFrameTouchCollection = new TouchCollection();
        _touchCollection = new TouchCollection();

        mLastFrameMouseState = new MouseState();
        _mouseState = new MouseState();
        ScrollWheelChange = 0;
        _partialDetentUnits = 0;

        // do we want to change X and Y?
    }

    public void Activity(double gameTime)
    {
        bool isMobile = IsMobile;

        MouseState? mouseState = isMobile ? null : GetMouseState();

        var shouldDoTouchPanel = true;

#if KNI
        shouldDoTouchPanel = TouchPanel.Current != null;
#endif

        var touchCollection = shouldDoTouchPanel ? GetTouchCollection() : _touchCollection;

        Activity(gameTime, mouseState, touchCollection, isMobile);
    }

    /// <summary>
    /// Advances the cursor one frame from already-read input. <paramref name="mouseState"/> is
    /// null on platforms without a mouse.
    /// </summary>
    internal void Activity(double gameTime, MouseState? mouseState, TouchCollection touchCollection, bool isMobile = false)
    {
        mLastFrameMouseState = _mouseState;
        _lastFrameTouchCollection = _touchCollection;

        LastX = X;
        LastY = Y;

        int? x = null;
        int? y = null;

        if(mouseState != null)
        {
            LastInputDevice = InputDevice.Mouse;

            _mouseState = ApplyButtonTransitions(mouseState.Value);
            x = _mouseState.X;
            y = _mouseState.Y;
        }
        else
        {
            LastInputDevice = InputDevice.TouchScreen;
        }
        UpdateScrollWheelChange();

#if XNALIKE
        _touchCollection = ApplyTouchTransitions(touchCollection);
#else
        _touchCollection = touchCollection;
#endif

        var lastFrameTouchCollectionCount = 0;
        try
        {
            lastFrameTouchCollectionCount = _lastFrameTouchCollection.Count;
        }
        // FNA crashes here (maybe because XNA did?) if lastFrameTouchCollectionCount.GetState has never been called
        catch { }

        if (_touchCollection.Count > 0 || lastFrameTouchCollectionCount > 0)
        {
            LastInputDevice = InputDevice.TouchScreen;

            // In MonoGame, the mouse is returned relative to screen space. Top left
            // is top left. On mobile, touch collection sare relative to the client bounds
            // which adjust on mobile to account for different aspect ratios. We need to consider
            // this to address problems with offsets which were reported when working on the Dungeon
            // Slime MonoGame mobile tutorial.
#if XNALIKE || KNISKIA
            int xOffset = isMobile && _gameWindow != null ? _gameWindow.ClientBounds.X : 0;
            int yOffset = isMobile && _gameWindow != null ? _gameWindow.ClientBounds.Y : 0;
#else
            int xOffset = 0;
            int yOffset = 0;
#endif
            if (_touchCollection.Count > 0)
            {
                x = (int)_touchCollection[0].Position.X + xOffset;
                y = (int)_touchCollection[0].Position.Y + yOffset;
            }
            else if(_lastFrameTouchCollection.Count > 0)
            {
                x = (int)_lastFrameTouchCollection[0].Position.X + xOffset;
                y = (int)_lastFrameTouchCollection[0].Position.Y + yOffset;
            }
        }

        if(x != null && y != null)
        {
            // A host passes OffUiCoordinate where something of its own is in front of the UI.
            Vector2? mapped = x.Value == OffUiCoordinate ? null : new Vector2(x.Value, y.Value);
            if (PositionMapper != null && mapped != null)
            {
                mapped = PositionMapper(mapped.Value);
            }

            if (mapped != null)
            {
                var vector = Vector2.Transform(mapped.Value, TransformMatrix);
                X = (int)vector.X;
                Y = (int)vector.Y;
                if (_isOffUi)
                {
                    // The pointer did not travel from the off-UI position, so entering reports no movement.
                    LastX = X;
                    LastY = Y;
                    _isOffUi = false;
                }
            }
            else
            {
                X = OffUiCoordinate;
                Y = OffUiCoordinate;
                if (!_isOffUi)
                {
                    LastX = X;
                    LastY = Y;
                    _isOffUi = true;
                }
            }
        }
        else
        {
            // do nothing
        }

        var isTouch = LastInputDevice == InputDevice.TouchScreen;
        // A queued transition counts for double clicks at the time it happened.
        double clickTime = gameTime - _playedTransitionAge;
        _primaryClicks.Update(clickTime, PrimaryPush, PrimaryClick, X, Y,
            isTouch ? TouchDoubleClickTolerance : MouseDoubleClickTolerance,
            isTouch ? TouchDragThreshold : MouseDragThreshold);
        _secondaryClicks.Update(clickTime, SecondaryPush, SecondaryClick, X, Y,
            MouseDoubleClickTolerance, MouseDragThreshold);
        _middleClicks.Update(clickTime, MiddlePush, MiddleClick, X, Y,
            MouseDoubleClickTolerance, MouseDragThreshold);
    }

    /// <summary>Whether the primary button or touch that is down has moved farther than a click may.</summary>
    internal bool IsPrimaryDragging => PrimaryDown && _primaryClicks.HasDraggedSincePush;

    // Double push/click detection for one button (#5293).
    sealed class ButtonClickTracker
    {
        public double LastPushTime { get; private set; } = -999;
        public double LastClickTime { get; private set; } = -999;
        public bool DoublePush { get; private set; }
        public bool DoubleClick { get; private set; }

        int _pushX;
        int _pushY;
        int _clickX;
        int _clickY;
        // Also false after a drag's release, so that release can't pair with a later click.
        bool _canClickPair;
        // Set once the pointer leaves the drag dead zone around the push, and kept even if it
        // comes back, so the release that ends a drag is not a click for double-click purposes.
        public bool HasDraggedSincePush { get; private set; }

        public void Update(double time, bool push, bool click, int x, int y,
            float tolerance, float dragThreshold)
        {
            DoublePush = false;
            DoubleClick = false;

            if (push)
            {
                DoublePush = time - LastPushTime < MaximumSecondsBetweenClickForDoubleClick &&
                    IsWithin(x - _pushX, y - _pushY, tolerance);

                LastPushTime = time;
                _pushX = x;
                _pushY = y;
                HasDraggedSincePush = false;
            }
            else if (!IsWithin(x - _pushX, y - _pushY, dragThreshold))
            {
                HasDraggedSincePush = true;
            }

            if (click)
            {
                if (HasDraggedSincePush)
                {
                    _canClickPair = false;
                }
                else
                {
                    DoubleClick = _canClickPair &&
                        time - LastClickTime < MaximumSecondsBetweenClickForDoubleClick &&
                        IsWithin(x - _clickX, y - _clickY, tolerance);

                    _clickX = x;
                    _clickY = y;
                    _canClickPair = true;
                }
                LastClickTime = time;
            }
        }

        static bool IsWithin(int dx, int dy, float distance) =>
            Math.Abs(dx) <= distance && Math.Abs(dy) <= distance;
    }

    public override string ToString()
    {
        return $"Cursor at ({X}, {Y}) Push:{PrimaryPush} Down:{PrimaryDown} Click:{PrimaryClick}";
    }
}
