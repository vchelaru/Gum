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

        // by default sliders use left/right to change the slider value
        this.IsUsingLeftAndRightGamepadDirectionsForNavigation = false;
    }

    protected override void ReactToVisualChanged()
    {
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

    protected override void OnMinimumChanged(double oldMinimum, double newMinimum)
    {
        base.OnMinimumChanged(oldMinimum, newMinimum);

        if (Visual != null)
        {
            UpdateThumbPositionAccordingToValue();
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
            var left = track.GetAbsoluteX();
            var right = track.GetAbsoluteX() + track.AbsoluteWidth;

            var screenX = MainCursor.XRespectingGumZoomAndBounds();

            var ratio = (screenX - left) / (right - left);

            ratio = System.Math.Max(0, ratio);
            ratio = System.Math.Min(1, ratio);

            var value = Minimum + (Maximum - Minimum) * ratio;

            ApplyValueConsideringSnapping(value);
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

    protected override void OnMaximumChanged(double oldMaximum, double newMaximum)
    {
        base.OnMaximumChanged(oldMaximum, newMaximum);

        if (Visual != null)
        {
            UpdateThumbPositionAccordingToValue();
        }
    }

    protected override void OnValueChanged(double oldValue, double newValue)
    {
        base.OnValueChanged(oldValue, newValue);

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

    /// <inheritdoc/>
    public override void ApplyRuntimeProperties()
    {
        UpdateThumbPositionAccordingToValue();
        base.ApplyRuntimeProperties();
    }

    private void UpdateThumbPositionAccordingToValue()
    {
        var ratioOver = (Value - Minimum) / (Maximum - Minimum);
        if (Maximum <= Minimum)
        {
            ratioOver = 0;
        }


        // Update December 26, 2022
        // If the thumb uses XUnits of
        // absolute, then if the slider
        // changes, the thumb will be in
        // the old position. By using an X
        // value of percentage, then changes
        // in width won't cause thumb positioning
        // problems:

        //thumb.Visual.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
        //thumb.X = Microsoft.Xna.Framework.MathHelper.Lerp(0, Track.AbsoluteWidth,
        //    (float)ratioOver);

        if(thumb != null)
        {
            thumb.Visual.XUnits = global::Gum.Converters.GeneralUnitType.Percentage;
            thumb.X = 100 * (float)ratioOver;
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

        var cursorScreenX = cursor.XRespectingGumZoomAndBounds();

        var cursorXRelativeToTrack = cursorScreenX - track.AbsoluteLeft;

        // See UpdateThumbPositionAccordingToValue for an explanation of why we use
        // Percentage rather than PixelsFromSmall:
        //thumb.Visual.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
        //thumb.X = cursorXRelativeToTrack - cursorGrabOffsetRelativeToThumb;

        thumb.Visual.XUnits = global::Gum.Converters.GeneralUnitType.Percentage;

        var pixelOffset = cursorXRelativeToTrack - cursorGrabOffsetRelativeToThumb;
        var width = track.AbsoluteWidth;
        if (width == 0)
        {
            // prevent divide by 0's
            width = 1;
        }

        thumb.X = 100 * pixelOffset / width;

        float range = track.AbsoluteWidth;


        if (range != 0)
        {
            var ratio = (thumb.X) / 100;
            ratio = System.Math.Max(0, ratio);
            ratio = System.Math.Min(1, ratio);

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
            if (IsEnabled && !isOverridePressed && (gamepad.ButtonRepeatRate(GamepadButton.DPadLeft) ||
                gamepad.LeftStick.AsDPadPushedRepeatRate(DPadDirection.Left)))
            {
                SetValueInRange(Value - SmallChange);
            }
            else if (IsEnabled && !isOverridePressed && (gamepad.ButtonRepeatRate(GamepadButton.DPadRight) ||
                gamepad.LeftStick.AsDPadPushedRepeatRate(DPadDirection.Right)))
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

            if (gamepad.DPadRepeatRate(FlatRedBall.Input.Xbox360GamePad.DPadDirection.Left) ||
                leftStick?.AsDPadPushedRepeatRate(FlatRedBall.Input.Xbox360GamePad.DPadDirection.Left) == true)
            {
                SetValueInRange(Value - SmallChange);
            }
            else if (gamepad.DPadRepeatRate(FlatRedBall.Input.Xbox360GamePad.DPadDirection.Right) ||
                leftStick?.AsDPadPushedRepeatRate(FlatRedBall.Input.Xbox360GamePad.DPadDirection.Right) == true)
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

        foreach (var keyboard in KeyboardsForUiControl)
        {
            var valueBeforeKeyboard = Value;

            // Fully qualified so this compiles regardless of the file-level `using Keys = ...` alias.
            if(!isKeyboardOverridePressed && keyboard.KeyTyped(Gum.Forms.Input.Keys.Right) == true)
            {
                SetValueInRange(Value + SmallChange);
            }
            if(!isKeyboardOverridePressed && keyboard.KeyTyped(Gum.Forms.Input.Keys.Left) == true)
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
