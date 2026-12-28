using Gum.Wireframe;
using System;
using System.Collections.Generic;
using RenderingLibrary;

#if FRB
using FlatRedBall.Gui;
using InteractiveGue = global::Gum.Wireframe.GraphicalUiElement;
namespace FlatRedBall.Forms.Controls.Primitives;
#endif

#if !FRB
using Gum.Forms.Controls;
namespace Gum.Forms.Controls.Primitives;
#endif

/// <summary>
/// Base class for range controls the user changes by dragging a thumb along a track or by
/// clicking the track. This is the base class for ScrollBar and Slider.
/// </summary>
public abstract class ThumbRangeBase : RangeBase
{
    #region Fields/Properties

    static TimeSpan InitialRepeatRate = TimeSpan.FromSeconds(.33);
    static TimeSpan SubsequentRepeatRate = TimeSpan.FromSeconds(.12);

    protected Button? thumb;

    // version 1 of this would use the thumb's parent. But this is problematic if the thumb
    // parent is re-assigned after the Slider is created. Instead we should look for an explicit
    // track:
    InteractiveGue? explicitTrack;
    public InteractiveGue? Track => explicitTrack ??
        // tolerate this so users can create and assign Visual later
        thumb?.Visual.EffectiveParentGue as InteractiveGue;

    /// <summary>
    /// Represents the X or Y offset of the cursor relative to the thumb when the thumb was grabbed.
    /// If the element is horizontal, this is an X value. If the element is vertical, this is a Y value.
    /// </summary>
    protected float cursorGrabOffsetRelativeToThumb = 0;

    /// <summary>
    /// The amount to change Value when the user clicks on the track.
    /// Only applies if IsMoveToPointEnabled is false.
    /// </summary>
    public double LargeChange
    {
        get => _largeChange;
        set
        {
            double previous = _largeChange;
            _largeChange = value;
            IsLargeChangeSet = true;
            if (previous != value)
            {
                ReportFormsPropertyChanged();
            }
        }
    }

    double _largeChange;

    /// <summary>
    /// Whether <see cref="LargeChange"/> was assigned (in code, or authored on the Visual in the
    /// Gum tool). A subclass that derives LargeChange from its layout skips that computation
    /// while this is true.
    /// </summary>
    protected bool IsLargeChangeSet { get; private set; }

    /// <summary>
    /// Assigns a layout-derived <see cref="LargeChange"/> without marking it as set, so a later
    /// computation can replace it. Does nothing once <see cref="LargeChange"/> has been assigned.
    /// </summary>
    protected internal void SetComputedLargeChange(double value)
    {
        if (!IsLargeChangeSet && _largeChange != value)
        {
            _largeChange = value;
            ReportFormsPropertyChanged(nameof(LargeChange));
            ComputedChangeReported?.Invoke(this, nameof(LargeChange));
        }
    }

    /// <summary>
    /// Raised after a layout-derived SmallChange or LargeChange changed, for the owner (a ScrollViewer) that
    /// exposes the value of this bar as its own and reports it to the references that read it.
    /// </summary>
    internal Action<ThumbRangeBase, string>? ComputedChangeReported;

    /// <summary>
    /// The amount to change Value when the user presses the up or down buttons on a scrollbar,
    /// per mouse wheel tick on a scrollbar, or the amount to change the value in response
    /// to gamepad or keyboard presses on a Slider: left/right, or up/down when it is vertical.
    /// </summary>
    public double SmallChange
    {
        get => _smallChange;
        set
        {
            double previous = _smallChange;
            _smallChange = value;
            IsSmallChangeSet = true;
            if (previous != value)
            {
                ReportFormsPropertyChanged();
            }
        }
    }

    double _smallChange;

    /// <summary>
    /// Whether <see cref="SmallChange"/> was assigned (in code, or authored on the Visual in the
    /// Gum tool). A subclass that derives SmallChange from its layout skips that computation
    /// while this is true.
    /// </summary>
    protected bool IsSmallChangeSet { get; private set; }

    /// <summary>
    /// Assigns a layout-derived <see cref="SmallChange"/> without marking it as set, so a later
    /// computation can replace it. Does nothing once <see cref="SmallChange"/> has been assigned.
    /// </summary>
    protected internal void SetComputedSmallChange(double value)
    {
        if (!IsSmallChangeSet && _smallChange != value)
        {
            _smallChange = value;
            ReportFormsPropertyChanged(nameof(SmallChange));
            ComputedChangeReported?.Invoke(this, nameof(SmallChange));
        }
    }

    private double TrackPushedTime;
    private float TrackPushedSignRelativeToValue;
    private double LastRepeatRate;

    public override bool IsEnabled
    {
        get => base.IsEnabled;
        set
        {
            base.IsEnabled = value;
            if (thumb != null)
            {
                thumb.IsEnabled = value;
            }
        }
    }

    /// <summary>
    /// Controls whether clicking on the track sets the value to the clicked position.
    /// If true, the value moves to the clicked position. If false, the value increases or decreases
    /// according to the LargeChange value.
    /// </summary>
    public bool IsMoveToPointEnabled { get; set; }

    /// <inheritdoc/>
    public override Orientation Orientation
    {
        get => base.Orientation;
        set
        {
            if (value != Orientation)
            {
                base.Orientation = value;

                // Without a Visual, the state is applied when one is assigned.
                if (Visual != null)
                {
                    UpdateVisualToOrientation();
                }
            }
        }
    }

    // Whether Maximum is at the left or top end of the track rather than at the right or bottom.
    private protected virtual bool IsMaximumAtTrackStart => false;

    #endregion

    #region Events

    /// <summary>
    /// Event raised whenever a Value change has completed. This event is raised for discrete
    /// changes such as pressing left/right on a keyboard, or pushes on the track when
    /// IsMoveToPointEnabled is set to false.
    /// </summary>
    /// <remarks>
    /// This event can be used to prevent responding to changes every frame as a user
    /// is dragging a thumb or clicking on a track with IsMoveToPointEnabled set to true.
    /// Examples of when to use ValueChangeCompleted would be to play an audio cue when changing
    /// volume, or committing changes which are too expensive to perform every frame such as saving
    /// settings to disk.
    /// </remarks>
    public event EventHandler? ValueChangeCompleted;

    /// <summary>
    /// Event raised whenever a Value change is initiated by the UI. This event is not raised
    /// when Value changes are performed in code, such as by assigning the Value property.
    /// </summary>
    public event EventHandler? ValueChangedByUi;

    #endregion

    #region Initialize

    public ThumbRangeBase() : base() { }

    public ThumbRangeBase(InteractiveGue visual) : base(visual) { }

    private protected override void ReactToVisualChangedBeforeRangeDefaults()
    {
        RefreshNamedChildren();
#if FRB
        Visual.RollOver += HandleThisRollOverFrb;
#else
        Visual.RollOver += HandleThisRollOver;
#endif

        SetComputedSmallChange(10);
    }

    // The thumb and track HookParts last subscribed to. Track can fall back to the thumb's parent, which a
    // detached thumb no longer has, so the property cannot be used to unsubscribe.
    private Button? _hookedThumb;
    private InteractiveGue? _hookedTrack;

    internal override void RefreshNamedChildren()
    {
        var thumbInstanceUncasted =
            this.Visual.GetGraphicalUiElementByName("ThumbInstance");
        var thumbVisual = thumbInstanceUncasted as InteractiveGue;

#if FULL_DIAGNOSTICS
        if (thumbInstanceUncasted != null && thumbVisual == null)
        {
            throw new InvalidOperationException(
                $"The {this.GetType()} contains a visual {thumbInstanceUncasted} which is not an InteractiveGue. " +
                "The type of the thumb should be an InteractiveGue");
        }
#endif

        RefreshInternalVisualReferences();

        if (thumbVisual == null)
        {
            thumb = null;
        }
        else if (thumbVisual.FormsControlAsObject == null)
        {
            thumb = new Button(thumbVisual);
        }
        else
        {
            thumb = thumbVisual.FormsControlAsObject as Button;
        }
        RememberThumbAxisLayout();

        if (thumb != null && thumb != _hookedThumb)
        {
            thumb.IsDragHandle = true;
            // An internal part of this control, never a tab stop of its own (#7422).
            thumb.GamepadTabbingFocusBehavior = TabbingFocusBehavior.SkipOnTab;

            // A visual assigned (or reassigned) while this control is disabled
            // must start out disabled too. Only disable here: an enabled control
            // must not re-enable a thumb the Visual authored as disabled.
            if (!IsEnabled)
            {
                thumb.IsEnabled = false;
            }
        }

        UnhookParts(_hookedThumb, _hookedTrack);
        _hookedThumb = thumb;
        _hookedTrack = Track;
        HookParts(_hookedThumb, _hookedTrack);
    }

    /// <summary>Subscribes to the thumb and track. Every subscription is undone in <see cref="UnhookParts"/>.</summary>
    private protected virtual void HookParts(Button? thumb, InteractiveGue? track)
    {
        if (thumb != null)
        {
            thumb.Push += HandleThumbPush;
#if FRB
            thumb.Visual.DragOver += HandleThumbDragFrb;
#else
            thumb.Visual.Dragging += HandleDragOver;
#endif
        }
        if (track != null)
        {
#if FRB
            track.Push += HandleTrackPushFrb;
            track.RollOver += HandleTrackHoverFrb;
            track.DragOver += HandleTrackDraggingFrb;
#else
            track.Push += HandleTrackPush;
            track.HoverOver += HandleTrackHover;
            track.Dragging += HandleTrackDragging;
#endif
        }
    }

    private protected virtual void UnhookParts(Button? thumb, InteractiveGue? track)
    {
        if (thumb != null)
        {
            thumb.Push -= HandleThumbPush;
#if FRB
            thumb.Visual.DragOver -= HandleThumbDragFrb;
#else
            thumb.Visual.Dragging -= HandleDragOver;
#endif
        }
        if (track != null)
        {
#if FRB
            track.Push -= HandleTrackPushFrb;
            track.RollOver -= HandleTrackHoverFrb;
            track.DragOver -= HandleTrackDraggingFrb;
#else
            track.Push -= HandleTrackPush;
            track.HoverOver -= HandleTrackHover;
            track.Dragging -= HandleTrackDragging;
#endif
        }
    }

    // WARNING: This intentionally uses `virtual` (hiding FrameworkElement.RefreshInternalVisualReferences)
    // rather than `override`. Changing to `override` causes AssignExplicitTrack to run for ScrollBar
    // (it currently never does — ScrollBar.Track uses a fallback path instead). That behavioral change
    // cascades into the ScrollBar visuals (TrackInstance.HasEvents must be true) and could break
    // user-authored Gum visuals. Fixing this properly requires auditing the Track semantics across
    // ScrollBar vs Slider and all visual versions. See also: ScrollBar.RefreshInternalVisualReferences.
    protected new virtual void RefreshInternalVisualReferences()
    {
        // assign explicit track before adding events
        AssignExplicitTrack();
    }

    private void AssignExplicitTrack()
    {
        var trackLocal = this.Visual.GetGraphicalUiElementByName("TrackInstance");

#if FULL_DIAGNOSTICS
        if (trackLocal == null)
        {
            throw new InvalidOperationException(
                $"Could not find a child named TrackInstance when creating a {this.GetType()}");
        }
        else if (trackLocal is not InteractiveGue)
        {
            throw new InvalidOperationException(
                $"Found a TrackInstance in {this.GetType()}, but it is not an InteractiveGue");
        }
#endif

        explicitTrack = trackLocal as InteractiveGue;
        LetThumbTakeEventsOutsideTrack();
    }

    private void LetThumbTakeEventsOutsideTrack()
    {
        if (explicitTrack != null)
        {
            explicitTrack.RaiseChildrenEventsOutsideOfBounds = true;
        }
    }

    private protected override void PutBackOwnPartValues()
    {
        base.PutBackOwnPartValues();
        LetThumbTakeEventsOutsideTrack();
    }

#if FRB
    // these wrappers exist at class level rather than lambdas so they can be unsubscribed
    void HandleThumbDragFrb(IWindow _) => HandleDragOver(this, EventArgs.Empty);
    void HandleThisRollOverFrb(IWindow _) => HandleThisRollOver(this, EventArgs.Empty);
    void HandleTrackPushFrb(IWindow _) => HandleTrackPush(this, EventArgs.Empty);
    void HandleTrackHoverFrb(IWindow _) => HandleTrackHover(this, EventArgs.Empty);
    void HandleTrackDraggingFrb(IWindow _) => HandleTrackDragging(this, EventArgs.Empty);
#endif

    /// <inheritdoc/>
    protected override void ReactToVisualRemoved()
    {
        base.ReactToVisualRemoved();

        UnhookParts(_hookedThumb, _hookedTrack);
        _hookedThumb = null;
        _hookedTrack = null;
#if FRB
        Visual.RollOver -= HandleThisRollOverFrb;
#else
        Visual.RollOver -= HandleThisRollOver;
#endif
    }


    #endregion

    #region Track Events

    private void HandleTrackPush(object? sender, EventArgs e)
    {
        TrackPushedTime = MainCursor.LastPrimaryPushTime;

        TrackPushedSignRelativeToValue = GetCurrentSignRelativeToValue();
    }

    /// <summary>
    /// Handles the user pushing and holding the mouse button
    /// on the track. If IsMoveToPointEnabled is true, this
    /// moves the position immediately. Otherwise, it only does
    /// so using the track's repeat rate values.
    /// </summary>
    /// <remarks>
    /// If IsMoveToPointEnabled is set to true, then
    /// Value is also updated immediately in HandleTrackDragging;
    /// </remarks>
    /// <param name="sender">The sender of the event.</param>
    /// <param name="e">Args for the event.</param>
    private void HandleTrackHover(object? sender, EventArgs e)
    {
        var cursor = MainCursor;
        if (cursor.WindowPushed == Track && cursor.VisualOver != thumb?.Visual)
        {
            // Should we be respecting MoveToPoint?

            if(IsMoveToPointEnabled)
            {
                // do this immediately!
                // Update June 21, 2025:
                // This is handled in HandleTrackDragging
                //ApplyTrackDownRepeatRate();
            }
            else
            {
                var shouldRepeat = InteractiveGue.CurrentGameTime - TrackPushedTime > InitialRepeatRate.TotalSeconds &&
                    InteractiveGue.CurrentGameTime - LastRepeatRate > SubsequentRepeatRate.TotalSeconds;

                if (shouldRepeat)
                {
                    ApplyTrackDownRepeatRate();
                    // act as if the thumb was pushed:
                    LastRepeatRate = InteractiveGue.CurrentGameTime;
                }
            }
        }
    }

    private void HandleTrackDragging(object? sender, EventArgs e)
    {
        if (IsMoveToPointEnabled)
        {
            // do this immediately!
            // Update June 21, 2025:
            // This is handled in HandleTrackDragging
            ApplyTrackDownRepeatRate();
        }
    }

    private void ApplyTrackDownRepeatRate()
    {
        var valueBefore = Value;
        double newValue;
        int currentSignRelativeToThumb = GetCurrentSignRelativeToValue();


        // Only reached while the track is pushed, so Track is set.
        if (IsMoveToPointEnabled && Track is { } track)
        {
            ApplyValueConsideringSnapping(GetValueAtCursor(track));
        }
        else
        {
            // This prevents the Thumb from hopping back and forth around the cursor's position
            if(currentSignRelativeToThumb == TrackPushedSignRelativeToValue)
            {
                if (currentSignRelativeToThumb == -1)
                {
                    newValue = Value - LargeChange;
                    ApplyValueConsideringSnapping(newValue);
                }
                else if (currentSignRelativeToThumb == 1)
                {
                    newValue = Value + LargeChange;

                    ApplyValueConsideringSnapping(newValue);
                }
            }
        }

        if (valueBefore != Value)
        {
            RaiseValueChangedByUi();
        }
    }

    protected int GetCurrentSignRelativeToValue()
    {

        //var currentSignRelativeToThumb = cursorX < thumb.AbsoluteLeft
        //    ? -1
        //    : cursorX > thumb.AbsoluteLeft + thumb.ActualWidth ? 1 : 0;
        //return currentSignRelativeToThumb;

        var track = Track;
        if (track == null)
        {
            return 0;
        }

        var currentPercentageOver = (Value - Minimum) / (Maximum - Minimum);
        var clickedPercentageOver = GetCursorRatioFromMinimum(track);

        if(clickedPercentageOver < currentPercentageOver)
        {
            return -1;
        }
        else if (clickedPercentageOver > currentPercentageOver)
        {
            return 1;
        }
        else
        {
            return 0;
        }
    }

    // 0 at the Minimum end of the track and 1 at the Maximum end. Beyond the track it is below 0 or above 1.
    private float GetCursorRatioFromMinimum(InteractiveGue track)
    {
        var ratioFromStart = Orientation == Orientation.Vertical
            ? (MainCursor.YRespectingGumZoomAndBounds() - track.AbsoluteTop) / track.AbsoluteHeight
            : (MainCursor.XRespectingGumZoomAndBounds() - track.AbsoluteLeft) / track.AbsoluteWidth;

        return IsMaximumAtTrackStart ? 1 - ratioFromStart : ratioFromStart;
    }

    private protected double GetValueAtCursor(InteractiveGue track)
    {
        var ratio = GetCursorRatioFromMinimum(track);
        ratio = System.Math.Max(0, ratio);
        ratio = System.Math.Min(1, ratio);

        return Minimum + (Maximum - Minimum) * ratio;
    }

    #endregion

    #region Orientation

    // Placing the thumb rewrites its position and units on the axis the control runs along. After an orientation change
    // that axis is the cross axis, so what it had before is put back (a thumb centered across the track would sit at
    // its edge otherwise). It is read again at each change, so a value the game sets on the cross axis is kept.
    private GraphicalUiElement? _thumbLayoutOwner;
    private float _thumbX;
    private float _thumbY;
    private global::Gum.Converters.GeneralUnitType _thumbXUnits;
    private global::Gum.Converters.GeneralUnitType _thumbYUnits;
    private OriginOfOrientation<global::RenderingLibrary.Graphics.HorizontalAlignment> _thumbXOrigin;
    private OriginOfOrientation<global::RenderingLibrary.Graphics.VerticalAlignment> _thumbYOrigin;

    private protected void RememberThumbAxisLayout()
    {
        InteractiveGue? visual = thumb?.Visual;
        if (ReferenceEquals(_thumbLayoutOwner, visual))
        {
            return;
        }

        _thumbLayoutOwner = visual;
        _thumbXOrigin = default;
        _thumbYOrigin = default;
        if (visual != null)
        {
            ReadThumbAxisLayout(visual);
        }
    }

    private void ReadThumbAxisLayout(GraphicalUiElement visual)
    {
        _thumbX = visual.X;
        _thumbY = visual.Y;
        _thumbXUnits = visual.XUnits;
        _thumbYUnits = visual.YUnits;
    }

    private void SwitchThumbAxisLayout()
    {
        if (thumb?.Visual is not { } visual || !ReferenceEquals(_thumbLayoutOwner, visual))
        {
            return;
        }

        if (Orientation == Orientation.Vertical)
        {
            visual.X = _thumbX;
            visual.XUnits = _thumbXUnits;
        }
        else
        {
            visual.Y = _thumbY;
            visual.YUnits = _thumbYUnits;
        }
        visual.XOrigin = _thumbXOrigin.Switch(visual.XOrigin);
        visual.YOrigin = _thumbYOrigin.Switch(visual.YOrigin);

        ReadThumbAxisLayout(visual);
    }

    /// <summary>Sets the thumb's XOrigin for the current orientation only.</summary>
    private protected void SetThumbXOrigin(global::RenderingLibrary.Graphics.HorizontalAlignment origin)
    {
        if (thumb?.Visual is { } visual)
        {
            visual.XOrigin = _thumbXOrigin.Write(visual.XOrigin, origin);
        }
    }

    /// <summary>Sets the thumb's YOrigin for the current orientation only.</summary>
    private protected void SetThumbYOrigin(global::RenderingLibrary.Graphics.VerticalAlignment origin)
    {
        if (thumb?.Visual is { } visual)
        {
            visual.YOrigin = _thumbYOrigin.Write(visual.YOrigin, origin);
        }
    }

    // An origin the control wrote for one orientation. The other orientation has the origin that was there before. One
    // that the game set over the control's is left alone.
    private struct OriginOfOrientation<T> where T : struct
    {
        private T? _own;
        private T _replaced;
        private bool _isApplied;

        public T Write(T current, T own)
        {
            if (!_isApplied || !AreEqual(current, own))
            {
                _replaced = current;
            }
            _own = own;
            _isApplied = true;
            return own;
        }

        public T Switch(T current)
        {
            if (_own is not { } own)
            {
                return current;
            }
            if (!_isApplied)
            {
                return Write(current, own);
            }
            _isApplied = false;
            if (AreEqual(current, own))
            {
                return _replaced;
            }
            _own = null;
            return current;
        }

        // Equals on an enum boxes both values, and a ScrollBar compares them whenever it scrolls.
        private static bool AreEqual(T first, T second) => EqualityComparer<T>.Default.Equals(first, second);
    }

    private void UpdateVisualToOrientation()
    {
        SwitchThumbAxisLayout();
        ApplyStateOfOwnValue();
        UpdateVisualToRange();
    }

    private protected override (string Category, string State)? StateOfOwnValue =>
        ("OrientationCategory", Orientation == Orientation.Horizontal ? "Horizontal" : "Vertical");

    #endregion

    #region Thumb Events

    protected abstract void HandleThumbPush(object? sender, EventArgs e);

    private void HandleDragOver(object? sender, EventArgs args)
    {
        var cursor = MainCursor;

        if (thumb != null && cursor.WindowPushed == thumb.Visual && IsEnabled)
        {
            UpdateThumbPositionToCursorDrag(cursor);
        }
    }

    // This is handling ThisRollOver, but it only does anything if the user pushed on the thumb,
    // so moving it to the ThumbEvents region
    private void HandleThisRollOver(object? sender, EventArgs args)
    {
        var cursor = MainCursor;
        if (thumb != null && cursor.WindowPushed == thumb.Visual && IsEnabled)
        {
            UpdateThumbPositionToCursorDrag(cursor);
        }
    }
    #endregion

    #region Value Methods

    // True while the user drags the thumb, which sets Value from the cursor position each frame.
    internal bool IsThumbBeingDragged => thumb != null && MainCursor?.WindowPushed == thumb.Visual;

    protected virtual double ApplyValueConsideringSnapping(double newValue)
    {
        SetValueInRange(newValue);
        return newValue;
    }

    private protected override void OnValueChangeRaised()
    {
        var shouldRaiseChangeCompleted = true;

        if(thumb != null && MainCursor?.WindowPushed == thumb.Visual)
        {
            shouldRaiseChangeCompleted = false;
        }

        if(MainCursor?.WindowPushed == Track && IsMoveToPointEnabled)
        {
            shouldRaiseChangeCompleted = false;
        }

        if (shouldRaiseChangeCompleted)
        {
            // Make sure the user isn't currently grabbing the thumb
            ValueChangeCompleted?.Invoke(this, EventArgs.Empty);
        }
    }

    protected void RaiseValueChangeCompleted() => ValueChangeCompleted?.Invoke(this, EventArgs.Empty);

    protected void RaiseValueChangedByUi() => ValueChangedByUi?.Invoke(this, EventArgs.Empty);

    #endregion

#if FRB
    protected abstract void UpdateThumbPositionToCursorDrag(Cursor cursor);
#else
    protected abstract void UpdateThumbPositionToCursorDrag(ICursor cursor);
#endif
}
