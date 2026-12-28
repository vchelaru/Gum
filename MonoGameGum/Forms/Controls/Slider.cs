using System;
using System.Collections.Generic;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Math;




#if FRB
using Microsoft.Xna.Framework.Input;
using MonoGameGum.Forms.Controls;
using FlatRedBall.Gui;
using FlatRedBall.Input;
using FlatRedBall.Forms.Controls.Primitives;
using InteractiveGue = global::Gum.Wireframe.GraphicalUiElement;
using static FlatRedBall.Input.Xbox360GamePad;
using GamepadButton = FlatRedBall.Input.Xbox360GamePad.Button;
namespace FlatRedBall.Forms.Controls;
#else
using Gum.Input;
using GamepadButton = Gum.Input.GamepadButton;
using Keys = Gum.Forms.Input.Keys;
#endif


#if !FRB
using Gum.Forms.Controls.Primitives;
namespace Gum.Forms.Controls;
#endif

/// <summary>
/// A control enabling changing a value between the specified Minimum and Maximum
/// </summary>
public class Slider : ThumbRangeBase, IInputReceiver
{
    #region Fields/Properties


    /// <summary>
    /// The frequency to snap the Slider value when IsSnapToTickEnabled is true. If IsSnapToTickEnabled
    /// is false, then this value is ignored.
    /// </summary>
    public double TicksFrequency
    {
        get => _ticksFrequency;
        set
        {
            if (_ticksFrequency != value)
            {
                _ticksFrequency = value;
                ReportFormsPropertyChanged();
            }
        }
    }

    double _ticksFrequency = 1;

    /// <summary>
    /// Controls whether the TickFrequency is applied when the slider is moved throuh the UI. If false, then any
    /// value between Minimum and Maximum is possible. If true, then values snap to the TickFrequency.
    /// </summary>
    public bool IsSnapToTickEnabled
    {
        get => _isSnapToTickEnabled;
        set
        {
            if (_isSnapToTickEnabled != value)
            {
                _isSnapToTickEnabled = value;
                ReportFormsPropertyChanged();
            }
        }
    }

    bool _isSnapToTickEnabled;

    public bool IsThumbGrabbed => MainCursor.WindowPushed == this.thumb?.Visual;

    /// <summary>
    /// A list of keys that should be ignored by this control. Empty by default.
    /// </summary>
    public List<Keys> IgnoredKeys => _ignoredKeys ??= new List<Keys>();
    List<Keys>? _ignoredKeys;

    /// <summary>
    /// Whether this control is currently capable of receiving input. Always true.
    /// </summary>
    public bool TakingInput => true;

    /// <summary>
    /// The next control to receive focus when the user presses the tab key.
    /// </summary>
#if FRB
    // FRB's IInputReceiver declares this non-nullable.
    public IInputReceiver NextInTabSequence { get; set; } = null!;
#else
    public IInputReceiver? NextInTabSequence { get; set; }
#endif

    /// <summary>
    /// The direction the thumb moves. A horizontal slider has Minimum at the left, a vertical one at the bottom.
    /// </summary>
    /// <remarks>
    /// Left and right change the Value of a horizontal slider, up and down that of a vertical one. Changing the
    /// Orientation sets <see cref="FrameworkElement.IsUsingLeftAndRightGamepadDirectionsForNavigation"/> to match,
    /// unless it was set to something else.
    /// </remarks>
    public override Orientation Orientation
    {
        get => base.Orientation;
        set
        {
            if (value != Orientation)
            {
                _isNavigationSetByGame |= IsUsingLeftAndRightGamepadDirectionsForNavigation != IsNavigatingLeftAndRightByDefault;
                base.Orientation = value;
                if (!_isNavigationSetByGame)
                {
                    IsUsingLeftAndRightGamepadDirectionsForNavigation = IsNavigatingLeftAndRightByDefault;
                }
            }
        }
    }

    private protected override bool IsMaximumAtTrackStart => Orientation == Orientation.Vertical;

    private protected override bool IsUsingUpAndDownForNavigation => Orientation == Orientation.Horizontal;

    double ValueOnThumbOrTrackPush;

    public const string SliderCategoryName = "SliderCategory";

    #endregion

    #region Events

    /// <summary>
    /// Raised every frame while this control has input focus. Can be used
    /// to perform custom per-frame logic while the control is focused.
    /// </summary>
    public event Action<IInputReceiver>? FocusUpdate;

    public event Action<GamepadButton>? ControllerButtonPushed;
#if FRB
    public event Action<int>? GenericGamepadButtonPushed;
#endif

#endregion

    #region Initialize

    public Slider() : base()
    {
        Initialize();
    }

    public Slider(InteractiveGue visual) : base(visual)
    {
        Initialize();
    }

    private void Initialize()
    {
        // The Visual is assigned in the base constructor, so a derived control's ReactToVisualChanged
        // (where generated code runs CustomInitialize) has already run. Keep what it set. With a
        // Visual, RangeBase.ReactToVisualChanged has already defaulted the Maximum.
        if (Visual == null)
        {
            Maximum = 100;
        }

        if (!IsLargeChangeSet)
        {
            LargeChange = 25;
        }

        if (!IsSmallChangeSet)
        {
            SmallChange = 5;
        }

        IsUsingLeftAndRightGamepadDirectionsForNavigation = IsNavigatingLeftAndRightByDefault;
        _isNavigationSetByGame = false;
    }

    // The directions along the slider change its Value, so left and right only navigate from a vertical one.
    private bool IsNavigatingLeftAndRightByDefault => Orientation == Orientation.Vertical;

    private bool _isNavigationSetByGame;

    protected override void ReactToVisualChanged()
    {
        // A new Visual is laid out horizontally, so only a vertical slider has a state to apply.
        if (Orientation == Orientation.Vertical)
        {
            ApplyStateOfOwnValue();
        }

        base.ReactToVisualChanged();

        UpdateState();

        RaiseValueChangeCompleted();
    }

    private protected override void HookParts(Button? thumb, InteractiveGue? track)
    {
        base.HookParts(thumb, track);

        if (track != null)
        {
            track.Push += HandleTrackPush;
#if FRB
            track.RemovedAsPushedWindow += _ => HandleTrackRemovedAsPushedWindow(this, EventArgs.Empty);
#else
            track.RemovedAsPushed += HandleTrackRemovedAsPushedWindow;
#endif
        }

        if (thumb != null)
        {
#if FRB
            thumb.Visual.RemovedAsPushedWindow += _ => HandleThumbRemovedAsPushedWindow(this, EventArgs.Empty);
#else
            thumb.Visual.RemovedAsPushed += HandleThumbRemovedAsPushedWindow;
#endif
        }
    }

    private protected override void UnhookParts(Button? thumb, InteractiveGue? track)
    {
        base.UnhookParts(thumb, track);

        if (track != null)
        {
            track.Push -= HandleTrackPush;
#if !FRB
            track.RemovedAsPushed -= HandleTrackRemovedAsPushedWindow;
#endif
        }

#if !FRB
        if (thumb != null)
        {
            thumb.Visual.RemovedAsPushed -= HandleThumbRemovedAsPushedWindow;
        }
#endif
    }

#endregion

    #region Event Handlers
    protected override void HandleThumbPush(object? sender, EventArgs e)
    {
        // Raised by the thumb, so it is set.
        if (thumb == null)
        {
            return;
        }

        if (Orientation == Orientation.Vertical)
        {
            var topOfThumb = this.thumb.AbsoluteTop;

            if (this.thumb.Visual.YOrigin == global::RenderingLibrary.Graphics.VerticalAlignment.Center)
            {
                topOfThumb += this.thumb.ActualHeight / 2.0f;
            }
            else if (this.thumb.Visual.YOrigin == global::RenderingLibrary.Graphics.VerticalAlignment.Bottom)
            {
                topOfThumb += this.thumb.ActualHeight;
            }
            var cursorScreen = MainCursor.YRespectingGumZoomAndBounds();

            cursorGrabOffsetRelativeToThumb = cursorScreen - topOfThumb;
        }
        else
        {
            var leftOfThumb = this.thumb.AbsoluteLeft;

            if (this.thumb.Visual.XOrigin == global::RenderingLibrary.Graphics.HorizontalAlignment.Center)
            {
                leftOfThumb += this.thumb.ActualWidth / 2.0f;
            }
            else if (this.thumb.Visual.XOrigin == global::RenderingLibrary.Graphics.HorizontalAlignment.Right)
            {
                leftOfThumb += this.thumb.ActualWidth;
            }
            var cursorScreen = MainCursor.XRespectingGumZoomAndBounds();

            cursorGrabOffsetRelativeToThumb = cursorScreen - leftOfThumb;
        }

        ValueOnThumbOrTrackPush = Value;
    }

    private void HandleThumbRemovedAsPushedWindow(object? sender, EventArgs args)
    {
        if (ValueOnThumbOrTrackPush != Value)
        {
            RaiseValueChangeCompleted();
        }
    }

    private void HandleTrackRemovedAsPushedWindow(object? sender, EventArgs args)
    {
        if (ValueOnThumbOrTrackPush != Value && IsMoveToPointEnabled)
        {
            RaiseValueChangeCompleted();
        }
    }

    // Normally we'd just make this use the standard EventHandler signature
    // and handle it with a lambda wherever this is used. But for this case we
    // need to -= the event, so we can't wrap the call in a lambda to fix for the
    // different signatures in FRB vs MonoGame Gum. therefore, we have to #if the signature
    // here on the method:
#if FRB
    private void HandleTrackPush(IWindow window)
#else
    private void HandleTrackPush(object? sender, EventArgs args)
#endif
    {
        //////////////////////////Early Out//////////////////////////
        if(!IsEnabled)
        {
            return;
        }
        /////////////////////////////////////////////////////////////

        var valueBefore = Value;

        ValueOnThumbOrTrackPush = Value;

        // Raised by the track, so it is set.
        if (IsMoveToPointEnabled && Track is { } track)
        {
            ApplyValueConsideringSnapping(GetValueAtCursor(track));
        }
        else
        {
            double newValue;

            var sign = GetCurrentSignRelativeToValue();

            if (sign < 0)
            {
                newValue = Value - LargeChange;
                ApplyValueConsideringSnapping(newValue);
            }
            else if (sign > 0)
            {
                newValue = Value + LargeChange;

                ApplyValueConsideringSnapping(newValue);
            }
        }

        if (valueBefore != Value)
        {
            RaiseValueChangedByUi();
        }
    }

    private protected override void UpdateVisualToValue()
    {
        if (Visual != null)
        {
            UpdateThumbPositionAccordingToValue();
        }
    }

    #endregion

    protected override double ApplyValueConsideringSnapping(double newValue)
    {
        var originalValue = newValue;

        if (IsSnapToTickEnabled)
        {
            newValue = MathFunctions.RoundDouble(newValue, TicksFrequency, Minimum);

            var range = Maximum - Minimum;
            var lastTick = ((int)((Maximum - Minimum) / TicksFrequency)) * TicksFrequency;

            if (originalValue > lastTick)
            {
                // see if we snap to end or not...
                var distanceFromLastTick = System.Math.Abs(originalValue - lastTick);
                var distanceFromMax = System.Math.Abs(Maximum - originalValue);

                if (distanceFromMax < distanceFromLastTick)
                {
                    newValue = Maximum;
                }
            }

        }

        if (Value != newValue)
        {
            SetValueInRange(newValue);
        }
        else
        {
            // cursor drag will set the position to the cursor, we may need to snap it back
            UpdateThumbPositionAccordingToValue();
        }
        return newValue;
    }

    #region UpdateTo Methods

    public override void UpdateState()
    {
        if (Visual == null) //don't try to update the UI when the UI is not set yet, mmmmkay?
            return;

        var state = GetDesiredState();
        ApplyInteractionState(SliderCategoryName, SliderCategoryName + "State", state);
    }

    private void UpdateThumbPositionAccordingToValue()
    {
        var ratioOver = (Value - Minimum) / (Maximum - Minimum);
        if (Maximum <= Minimum)
        {
            ratioOver = 0;
        }

        PlaceThumb(100 * (float)(IsMaximumAtTrackStart ? 1 - ratioOver : ratioOver));
    }

    // The place is a percentage of the track from its left or top end rather than pixels, so the thumb stays at its
    // Value when the track changes size.
    private void PlaceThumb(float percentage)
    {
        if (thumb == null)
        {
            return;
        }

        RememberThumbAxisLayout();

        if (Orientation == Orientation.Vertical)
        {
            // A visual without a vertical state can have its thumb's X laid out for a horizontal slider, which says
            // nothing about where the thumb belongs across a vertical track.
            if (thumb.Visual.XUnits == global::Gum.Converters.GeneralUnitType.Percentage)
            {
                thumb.Visual.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
                SetThumbXOrigin(global::RenderingLibrary.Graphics.HorizontalAlignment.Center);
                thumb.X = 0;
            }

            thumb.Visual.YUnits = global::Gum.Converters.GeneralUnitType.Percentage;
            thumb.Y = percentage;
        }
        else
        {
            thumb.Visual.XUnits = global::Gum.Converters.GeneralUnitType.Percentage;
            thumb.X = percentage;
        }
    }

#if FRB
    protected override void UpdateThumbPositionToCursorDrag(Cursor cursor)
#else
    protected override void UpdateThumbPositionToCursorDrag(ICursor cursor)
#endif
    {
        // Only called while the thumb is being dragged.
        if (thumb == null || Track is not { } track)
        {
            return;
        }

        var valueBefore = Value;

        var isVertical = Orientation == Orientation.Vertical;
        var cursorRelativeToTrack = isVertical
            ? cursor.YRespectingGumZoomAndBounds() - track.AbsoluteTop
            : cursor.XRespectingGumZoomAndBounds() - track.AbsoluteLeft;
        var pixelOffset = cursorRelativeToTrack - cursorGrabOffsetRelativeToThumb;
        var trackLength = isVertical ? track.AbsoluteHeight : track.AbsoluteWidth;

        // prevent divide by 0's
        var percentage = 100 * pixelOffset / (trackLength == 0 ? 1 : trackLength);
        PlaceThumb(percentage);

        if (trackLength != 0)
        {
            var ratio = percentage / 100;
            ratio = System.Math.Max(0, ratio);
            ratio = System.Math.Min(1, ratio);
            if (IsMaximumAtTrackStart)
            {
                ratio = 1 - ratio;
            }

            var valueToSet = Minimum + (Maximum - Minimum) * ratio;

            ApplyValueConsideringSnapping(valueToSet);
        }
        else
        {
            Value = Minimum;
        }
        if (valueBefore != Value)
        {
            RaiseValueChangedByUi();
        }
    }

    #endregion

    #region IInputReceiver Methods

    public IInputReceiver? ParentInputReceiver =>
    this.GetParentInputReceiver();
    public void OnFocusUpdatePreview(RoutedEventArgs args)
    {
    }

    public void OnFocusUpdate()
    {
        var gamepads = FrameworkElement.GamePadsForUiControl;

        var isVertical = Orientation == Orientation.Vertical;
        var decreaseButton = isVertical ? GamepadButton.DPadDown : GamepadButton.DPadLeft;
        var increaseButton = isVertical ? GamepadButton.DPadUp : GamepadButton.DPadRight;
        var decreaseDirection = isVertical ? DPadDirection.Down : DPadDirection.Left;
        var increaseDirection = isVertical ? DPadDirection.Up : DPadDirection.Right;

        for (int i = 0; i < gamepads.Count; i++)
        {
            var gamepad = gamepads[i];

#if !FRB
            // An explicit SpatialNavigation override wins over changing the Value (issue #6937).
            bool isOverridePressed = IsSpatialNavigationOverridePressed(gamepad);
#else
            const bool isOverridePressed = false;
#endif
            HandleGamepadNavigation(gamepad);

            var valueBeforeGamepad = Value;

            // A disabled control can hold focus (AllowFocusWhenDisabled) but does not change its value.
            if (IsEnabled && !isOverridePressed && (gamepad.ButtonRepeatRate(decreaseButton) ||
                gamepad.LeftStick.AsDPadPushedRepeatRate(decreaseDirection)))
            {
                SetValueInRange(Value - SmallChange);
            }
            else if (IsEnabled && !isOverridePressed && (gamepad.ButtonRepeatRate(increaseButton) ||
                gamepad.LeftStick.AsDPadPushedRepeatRate(increaseDirection)))
            {
                SetValueInRange(Value + SmallChange);
            }

            if (valueBeforeGamepad != Value)
            {
                RaiseValueChangedByUi();
            }

            void RaiseIfPushedAndEnabled(GamepadButton button)
            {
                if (IsEnabled && gamepad.ButtonPushed(button))
                {
                    ControllerButtonPushed?.Invoke(button);
                }
            }

            RaiseIfPushedAndEnabled(GamepadButton.B);
            RaiseIfPushedAndEnabled(GamepadButton.X);
            RaiseIfPushedAndEnabled(GamepadButton.Y);
            RaiseIfPushedAndEnabled(GamepadButton.Start);
            RaiseIfPushedAndEnabled(GamepadButton.Back);
        }

#if FRB
        var genericGamepads = GuiManager.GenericGamePadsForUiControl;
        for (int i = 0; i < genericGamepads.Count; i++)
        {
            var gamepad = genericGamepads[i];

            HandleGamepadNavigation(gamepad);

            var leftStick = gamepad.AnalogSticks.Length > 0
                ? gamepad.AnalogSticks[0]
                : null;

            var valueBeforeGamepad = Value;

            if (gamepad.DPadRepeatRate(decreaseDirection) ||
                leftStick?.AsDPadPushedRepeatRate(decreaseDirection) == true)
            {
                SetValueInRange(Value - SmallChange);
            }
            else if (gamepad.DPadRepeatRate(increaseDirection) ||
                leftStick?.AsDPadPushedRepeatRate(increaseDirection) == true)
            {
                SetValueInRange(Value + SmallChange);
            }

            if (valueBeforeGamepad != Value)
            {
                RaiseValueChangedByUi();
            }

            if (IsEnabled)
            {
                for (int buttonIndex = 0; buttonIndex < gamepad.NumberOfButtons; i++)
                {
                    if (gamepad.ButtonPushed(buttonIndex))
                    {
                        GenericGamepadButtonPushed?.Invoke(buttonIndex);
                    }
                }
            }
        }
#endif

#if !FRB

        bool isKeyboardOverridePressed = IsSpatialNavigationOverridePressedByKeyboard();

        // Fully qualified so this compiles regardless of the file-level `using Keys = ...` alias.
        var decreaseKey = isVertical ? Gum.Forms.Input.Keys.Down : Gum.Forms.Input.Keys.Left;
        var increaseKey = isVertical ? Gum.Forms.Input.Keys.Up : Gum.Forms.Input.Keys.Right;

        foreach (var keyboard in KeyboardsForUiControl)
        {
            var valueBeforeKeyboard = Value;

            if(!isKeyboardOverridePressed && keyboard.KeyTyped(increaseKey) == true)
            {
                SetValueInRange(Value + SmallChange);
            }
            if(!isKeyboardOverridePressed && keyboard.KeyTyped(decreaseKey) == true)
            {
                SetValueInRange(Value - SmallChange);
            }

            if (valueBeforeKeyboard != Value)
            {
                RaiseValueChangedByUi();
            }
        }

        base.HandleKeyboardFocusUpdate();
#endif

        FocusUpdate?.Invoke(this);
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

    public void ReceiveInput()
    {
    }

#if !FRB
    public void DoKeyboardAction(IInputReceiverKeyboard keyboard)
    {
        ReceiveInput();

        var shift = keyboard.IsShiftDown;
        var ctrl = keyboard.IsCtrlDown;
        var alt = keyboard.IsAltDown;




        // This allocates. We could potentially make this return 
        // an IList or List. That's a breaking change for a tiny amount
        // of allocation....what to do....

        // KeysTyped on the shared interface yields Gum.Forms.Input.Keys values. The
        // file-level `Keys` alias resolves to Gum.Forms.Input.Keys here, so no cast
        // is needed.
        foreach (Keys key in keyboard.KeysTyped)
        {
            HandleKeyDown(key, shift, alt, ctrl);
        }

        var stringTyped = keyboard.GetStringTyped();

        if (stringTyped != null)
        {
            for (int i = 0; i < stringTyped.Length; i++)
            {
                // receiver could get nulled out by itself when something like enter is pressed
                HandleCharEntered(stringTyped[i]);
            }
        }
    }
#endif

    public void HandleKeyDown(Keys key, bool isShiftDown, bool isAltDown, bool isCtrlDown)
    {
#if !FRB
        base.RaiseKeyDown((Gum.Forms.Input.Keys)(int)key);
#endif
    }

    public void HandleCharEntered(char character)
    {
    }


    #endregion
}
