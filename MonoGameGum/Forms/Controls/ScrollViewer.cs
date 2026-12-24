using Gum.Wireframe;
using RenderingLibrary.Graphics;
using System;
using System.Collections.Generic;




#if FRB
using Microsoft.Xna.Framework.Input;
using FlatRedBall.Forms.Input;
using MonoGameGum.Forms.Controls;
using GamepadButton = FlatRedBall.Input.Xbox360GamePad.Button;

using FlatRedBall.Gui;
using FlatRedBall.Input;
using InteractiveGue = global::Gum.Wireframe.GraphicalUiElement;
using Buttons = FlatRedBall.Input.Xbox360GamePad.Button;
// Duck-typed alias (same trick as GamepadButton/Buttons above) so gamepad-handling method
// bodies can be written once instead of duplicated per platform under #if FRB.
using GamePadForNavigation = FlatRedBall.Input.Xbox360GamePad;
using AnalogStickForScroll = FlatRedBall.Input.AnalogStick;
namespace FlatRedBall.Forms.Controls;
#else
using Gum.Input;
using GamepadButton = Gum.Input.GamepadButton;
using Keys = Gum.Forms.Input.Keys;
using GamePadForNavigation = Gum.Input.IGamePad;
using AnalogStickForScroll = Gum.Input.IAnalogStick;
#endif

#if !FRB
namespace Gum.Forms.Controls;

#endif

#region ScrollChangedEventArgs

public class ScrollChangedEventArgs : EventArgs
{
    // todo - may expand this in the future, but creating this now
    // to future proof event handlers
}

#endregion

#region ScrollIntoViewStyle Enums
/// <summary>
/// Specifies the scrolling behavior to use when bringing an item into view within a scrollable container.
/// </summary>
public enum ScrollIntoViewStyle
{
    /// <summary>
    /// Scrolls only if the item is not in view. Scrolls the minimum amount necessary to bring the item into view.
    /// In other words, if the item is above the visible area, then the scrolling brings the item to the top.
    /// If the item is below the visible area, then the scrolling brings the item to the bottom.
    /// If the item is already into view, no scrolling is performed.
    /// </summary>
    BringIntoView,

    /// <summary>
    /// Scrolls the item to the top of the visible area.
    /// </summary>
    Top,
    /// <summary>
    /// Scrolls the item to the center of the visible area.
    /// </summary>
    Center,
    /// <summary>
    /// Scrolls the item to the bottom of the visible area.
    /// </summary>
    Bottom
}
#endregion

/// <summary>
/// A control for displaying stacked items with a scroll bar. Items can be
/// FrameworkElements (Forms) or regular visuals (GraphicalUiElements).
/// </summary>
public class ScrollViewer :
#if FRB
    FrameworkElement,
#else
    Gum.Forms.Controls.FrameworkElement, 
#endif

    IInputReceiver
{
    public const string VerticalScrollBarInstanceName = "VerticalScrollBarInstance";
    public const string HorizontalScrollBarInstanceName = "HorizontalScrollBarInstance";

    /// <summary>
    /// Name of the optional overlay container that hosts sticky-header visuals
    /// in the underlying Visual.
    /// </summary>
    public const string StickyHeaderOverlayInstanceName = "StickyHeaderOverlayInstance";

    public const string ScrollViewerCategoryName = "ScrollViewerCategory";
    public const string ScrollBarVisibilityCategoryName = "ScrollBarVisibility";

#if FRB
    public bool TakingInput => throw new NotImplementedException();
    public IInputReceiver? NextInTabSequence { get; set; }
    public List<Keys> IgnoredKeys => throw new NotImplementedException();
    public void ReceiveInput()
    {
    }
    [Obsolete("Use OnLoseFocus instead")]
    public void LoseFocus() => OnLoseFocus();
    public void HandleKeyDown(Keys key, bool isShiftDown, bool isAltDown, bool isCtrlDown)
    {
        // FRB-side IInputReceiver doesn't currently route through Gum.Forms.Input.Keys;
        // leave this a no-op until the FRB keyboard pipeline adopts the unified type.
    }
    public void HandleCharEntered(char character)
    {
    }

#endif
    /// <summary>
    /// Raised every frame while this control has input focus. Can be used
    /// to perform custom per-frame logic while the control is focused.
    /// </summary>
    public event Action<IInputReceiver>? FocusUpdate;

    #region Fields/Properties

    bool reactToInnerPanelPositionOrSizeChanged = true;

    // Showing or hiding one bar resizes the clip container the other bar measures its viewport from, and the clip
    // raises no event the bars hear. The size each bar last measured is kept so the other bar's update can notice
    // it is stale and recompute (#8128).
    float _verticalViewportMeasuredFrom = float.NaN;
    float _horizontalViewportMeasuredFrom = float.NaN;
    bool _isRefreshingStaleBars;

    // True while the bar's visibility is being set, which lays out and can raise the events that update it again.
    bool _isSettingVerticalBarVisibility;
    bool _isSettingHorizontalBarVisibility;

    // Tells when to decide again whether the Auto bars that are showing are still needed (see SettleAutoBars).
    GraphicalUiElement.ContentWatch? _contentWatch;
    bool _isSettlingAutoBars;
    bool _isWaitingToSettle;
    int _settlePassCount;
    int _measuredContentVersion;
    // True while the bars are hidden to measure the content without them.
    bool _isTryingWithoutBars;
    AutoBarInputs? _settledAutoBarInputs;
    ClipWithoutAutoBars? _clipWithoutAutoBars;

    const int MaxSettlePasses = 3;
    // The viewer settling now on this thread, and every viewer that the settle it is part of has reached.
    [ThreadStatic] static ScrollViewer? s_settlingViewer;
    [ThreadStatic] static List<ScrollViewer>? s_viewersToSettle;

    protected ScrollBar? verticalScrollBar;
    protected ScrollBar? horizontalScrollBar;

    GraphicalUiElement? innerPanel;
    /// <summary>
    /// The container that holds the scrolled content, found by the name InnerPanelInstance.
    /// Every ScrollViewer visual is expected to provide one.
    /// </summary>
    public GraphicalUiElement InnerPanel => innerPanel!;

    protected GraphicalUiElement? clipContainer;
    /// <summary>
    /// The container that clips the scrolled content, found by the name ClipContainerInstance.
    /// Every ScrollViewer visual that has a scroll bar is expected to provide one.
    /// </summary>
    public GraphicalUiElement ClipContainer => clipContainer!;

    GraphicalUiElement? _stickyHeaderOverlay;
    /// <summary>
    /// The container that hosts sticky-header visuals. Lives as a sibling of
    /// <see cref="InnerPanel"/> inside <see cref="ClipContainer"/>. Null if the
    /// underlying visual does not provide a child named
    /// <see cref="StickyHeaderOverlayInstanceName"/>; in that case sticky-header
    /// registration is a no-op.
    /// </summary>
    public GraphicalUiElement? StickyHeaderOverlay => _stickyHeaderOverlay;

    private sealed class StickyHeaderEntry
    {
        // For real sticky headers: Header is the user-supplied visual that
        // gets pinned, Placeholder is the internally-created stack child that
        // reserves space for it. For terminator entries, IsTerminator is true,
        // Header is null, and Placeholder is the (zero-height, invisible)
        // marker living in the stack — its top edge bumps the previous sticky
        // header off when scrolled to.
        public GraphicalUiElement? Header;
        public GraphicalUiElement Placeholder;

        public StickyHeaderEntry(GraphicalUiElement placeholder)
        {
            Placeholder = placeholder;
        }
        public EventHandler? HeaderSizeChangedHandler;
        public bool IsTerminator;
    }

    private readonly List<StickyHeaderEntry> _stickyHeaders = new();

    ScrollBarVisibility verticalScrollBarVisibility = ScrollBarVisibility.Auto;
    public ScrollBarVisibility VerticalScrollBarVisibility
    {
        get => verticalScrollBarVisibility;
        set
        {
            if (value != verticalScrollBarVisibility)
            {
                verticalScrollBarVisibility = value;
                _clipWithoutAutoBars = null;
                UpdateVerticalScrollBarValues();
                ReportFormsPropertyChanged();
            }
        }
    }

    ScrollBarVisibility horizontalScrollBarVisibility = ScrollBarVisibility.Auto;
    public ScrollBarVisibility HorizontalScrollBarVisibility
    {
        get => horizontalScrollBarVisibility;
        set
        {
            if (value != horizontalScrollBarVisibility)
            {
                horizontalScrollBarVisibility = value;
                _clipWithoutAutoBars = null;
                UpdateHorizontalScrollBarValues();
                ReportFormsPropertyChanged();
            }
        }
    }

    /// <inheritdoc cref="Gum.Forms.Controls.Primitives.ThumbRangeBase.SmallChange"/>
    /// <remarks>
    /// This property sets the SmallChange value for both vertical and horizontal scroll bars.
    /// </remarks>
    public double SmallChange
    {
        get => (verticalScrollBar ?? horizontalScrollBar)?.SmallChange ?? 0;
        set
        {
            double previous = SmallChange;
            _smallChange = value;
            _isSmallChangeSet = true;
            if (verticalScrollBar != null)
            {
                verticalScrollBar.SmallChange = value;
            }
            if(horizontalScrollBar != null)
            {
                horizontalScrollBar.SmallChange = value;
            }
            if (previous != SmallChange)
            {
                ReportFormsPropertyChanged();
            }
        }
    }

    // The scroll bars compute these from their layout; the ScrollViewer reports them as its own.
    private Action<Primitives.ThumbRangeBase, string>? _computedChangeHandler;

    private void HandleScrollBarComputedChange(Primitives.ThumbRangeBase bar, string propertyName)
    {
        // SmallChange and LargeChange read the vertical bar, or the horizontal one when there is none.
        if (ReferenceEquals(bar, verticalScrollBar ?? horizontalScrollBar))
        {
            ReportFormsPropertyChanged(propertyName);
        }
    }

    double _smallChange;
    bool _isSmallChangeSet;
    double _largeChange;
    bool _isLargeChangeSet;

    /// <summary>
    /// The amount the scroll bars change when the track is clicked. Defaults to the viewport size;
    /// assigning a value (in code, or authoring it on the Visual) replaces that.
    /// </summary>
    public double LargeChange
    {
        get => (verticalScrollBar ?? horizontalScrollBar)?.LargeChange ?? 0;
        set
        {
            double previous = LargeChange;
            _largeChange = value;
            _isLargeChangeSet = true;
            if (verticalScrollBar != null)
            {
                verticalScrollBar.LargeChange = value;
            }
            if(horizontalScrollBar != null)
            {
                horizontalScrollBar.LargeChange = value;
            }
            if (previous != LargeChange)
            {
                ReportFormsPropertyChanged();
            }
        }
    }

    /// <summary>
    /// The distance the content scrolls per mouse-wheel notch, in the same units
    /// as <see cref="VerticalScrollBarValue"/>. Applies to both vertical scrolling
    /// and shift+wheel horizontal scrolling. Defaults to 30.
    /// </summary>
    /// <remarks>
    /// This is independent of <see cref="SmallChange"/>, which controls the scroll
    /// bar's arrow-button / line increment; changing one does not affect the other.
    /// Because this property lives on <see cref="ScrollViewer"/>, it is also
    /// available on ItemsControl, ListBox, and ComboBox.
    /// </remarks>
    public double MouseWheelScrollSpeed { get; set; } = 30;

    /// <summary>
    /// Units per second that <see cref="VerticalScrollBarValue"/> changes when the gamepad's
    /// right stick is fully deflected vertically (scaled linearly for partial deflection).
    /// Defaults to 600.
    /// </summary>
    public double GamepadStickScrollSpeed { get; set; } = 600;

    /// <summary>
    /// The vertical scroll bar value. Assigning this automatically scrolls
    /// the ScrollViewer to the desired location. Percentage-based scrolling
    /// can be perofrmed by using VerticalScrollBarMaximum. 
    /// </summary>
    public double VerticalScrollBarValue
    {
        get => verticalScrollBar?.Value ?? 0;
        set
        {
            if (verticalScrollBar != null)
            {
                verticalScrollBar.Value = value;
                PushValueToViewModel();
            }
        }
    }

    public double HorizontalScrollBarValue
    {
        get => horizontalScrollBar?.Value ?? 0;
        set
        {
            if(horizontalScrollBar != null)
            {
                horizontalScrollBar.Value = value;
                PushValueToViewModel();
            }
        }
    }

    /// <summary>
    /// Gets the maximum amount the scroll bar can be scrolled to. This value is automatically
    /// assigned by the ScrollViewer in response to children being added.
    /// </summary>
    public double VerticalScrollBarMaximum =>
        verticalScrollBar?.Maximum ?? 0;

    public double HorizontalScrollBarMaximum =>
        horizontalScrollBar?.Maximum ?? 0;

    public ScrollBar? VerticalScrollBar => verticalScrollBar;

    public ScrollBar? HorizontalScrollBar => horizontalScrollBar;

    bool doItemsHaveFocus;
    public bool DoItemsHaveFocus
    {
        get => doItemsHaveFocus;
        set
        {
            var changedValue = false;
            if (!IsFocused && value)
            {
                IsFocused = true;
                changedValue = true;
            }

            if(doItemsHaveFocus != value)
            {
                doItemsHaveFocus = value;
                changedValue = true;
            }

            if(changedValue)
            {
                if(doItemsHaveFocus == false)
                {
                    var currentReceiver = InteractiveGue.CurrentInputReceiver;
                    if (currentReceiver?.ParentInputReceiver == this)
                    {
                        this.IsFocused = true;
                    }
                }
                else if (InnerPanel != null)
                {
                    // find first InputReceiver and give it focus:
                    for (int i = 0; i < this.InnerPanel.Children.Count; i++)
                    {
                        var childAsInputReceiver = this.InnerPanel.Children[i] as IInputReceiver;

                        if (childAsInputReceiver == null &&
                            this.InnerPanel.Children[i] is InteractiveGue interactiveGue)
                        {
                            childAsInputReceiver = interactiveGue.FormsControlAsObject as IInputReceiver;
                        }

                        if (childAsInputReceiver != null && this.InnerPanel.Children[i].AbsoluteVisible)
                        {
                            InteractiveGue.CurrentInputReceiver = childAsInputReceiver;
                            break;
                        }
                    }
                }
                // else: subclasses like MenuItem (via ItemsControl) have no InnerPanelInstance in
                // their default Visual since they don't scroll -- DoItemsHaveFocus still flips (e.g.
                // from gamepad/keyboard A/Enter while a MenuItem has top-level focus, #3668), it just
                // has no items to hand focus to.
            }
            // todo - give the first item focus:
            //if (SelectedIndex > -1 && SelectedIndex < ListBoxItemsInternal.Count)
            //{
            //    ListBoxItemsInternal[SelectedIndex].IsFocused = doListBoxItemsHaveFocus;
            //}
        }
    }

    SizeMode _verticalSizeMode;
    /// <summary>
    /// Sets whether vertical sizing (height of entire control) is fixed (based on the size of the ScrollViewer's Visual) or 
    /// auto (based on the size of the inner panel's contents).
    /// </summary>
    /// <remarks>
    /// This property depends on the underlying Visual implementing the VerticalSizeMode category
    /// with an Auto state. If this is not set, then this property simply prevents the ScrollBarVisibility 
    /// category from being set.
    /// </remarks>
    public SizeMode VerticalSizeMode
    {
        get => _verticalSizeMode;
        set
        {
            if (_verticalSizeMode != value)
            {
                _verticalSizeMode = value;
                ApplyVerticalSizeModeState();
            }
        }
    }

    SizeMode _horizontalSizeMode;
    /// <summary>
    /// Sets whether horizontal sizing (width of the entire control) is fixed (based on the size of the ScrollViewer's Visual) or
    /// auto (based on the size of the inner panel's contents).
    /// </summary>
    /// <remarks>
    /// This property depends on the underlying Visual implementing the HorizontalSizeMode category
    /// with an Auto state. If this is not set, then this property simply prevents the ScrollBarVisibility
    /// category from being set.
    /// </remarks>
    public SizeMode HorizontalSizeMode
    {
        get => _horizontalSizeMode;
        set
        {
            if(_horizontalSizeMode != value)
            {
                _horizontalSizeMode = value;
                ApplyHorizontalSizeModeState();
            }
        }
    }

    #endregion

    #region Initialize

    public ScrollViewer() : base() { }

    public ScrollViewer(InteractiveGue visual) : base(visual) { }

    protected override void ReactToVisualChanged()
    {
        var verticalScrollBarVisualAsGue = Visual.GetGraphicalUiElementByName(VerticalScrollBarInstanceName);
        var horizontalScrollBarVisualAsGue = Visual.GetGraphicalUiElementByName(HorizontalScrollBarInstanceName);
#if FULL_DIAGNOSTICS
        // Since ScrollViewer is the base for ItemsControl, and since ItemsControl is the base for Menu, we have to make
        // scrollbars optional
        //if (scrollBarVisualAsGue == null)
        //{
        //    throw new InvalidOperationException($"Could not find a child with the name {VerticalScrollBarInstanceName}");
        //}
#endif

        RefreshInternalVisualReferences();

        var vericalScrollBarVisual = verticalScrollBarVisualAsGue as InteractiveGue;
        var horizontalScrollBarVisual = horizontalScrollBarVisualAsGue as InteractiveGue;
#if FULL_DIAGNOSTICS
        //if (scrollBarVisual == null)
        //{
        //    throw new InvalidOperationException($"The child with the name {VerticalScrollBarInstanceName} was found, but is not an InteractiveGue." +
        //        $" Did you forget to set forms associations for this type?");
        //}
#endif

        if (vericalScrollBarVisual != null)
        {
            if (vericalScrollBarVisual.FormsControlAsObject == null)
            {
                verticalScrollBar = new ScrollBar(vericalScrollBarVisual);
            }
            else
            {
                verticalScrollBar = vericalScrollBarVisual.FormsControlAsObject as ScrollBar;
            }

            if (verticalScrollBar != null)
            {
                verticalScrollBar.ValueChanged += HandleVerticalScrollBarValueChanged;
                verticalScrollBar.ComputedChangeReported = _computedChangeHandler ??= HandleScrollBarComputedChange;

                // Not sure if we want to set these here. This was moved out of 
                // UpdateVerticalScrollBarValues so that it's only set once before
                // CustomInitialize for UI, so usually this is okay. But eventually 
                // the user may want to swap out controls and doing so might reset this
                // value causing confusion? If so, we'd need to store off a temp value.
                if (_isSmallChangeSet)
                {
                    verticalScrollBar.SmallChange = _smallChange;
                }
                else
                {
                    verticalScrollBar.SetComputedSmallChange(10);
                }
                if (_isLargeChangeSet)
                {
                    verticalScrollBar.LargeChange = _largeChange;
                }
                else if(verticalScrollBar.ViewportSize > 0)
                {
                    // May 14, 2025 - The ViewportSize can be negative or 0 if the
                    // visual for the ScrollViewer hasn't yet been given a height value.
                    // This may be given a valid height value after the visual is assigned,
                    // but in the meantime the large change should not be set to a negative value.
                    verticalScrollBar.SetComputedLargeChange(verticalScrollBar.ViewportSize);
                }


                // Depending on the height and width units, the scroll bar may get its update
                // called before or after this. We can't bet on the order, so we have to handle
                // both this and the scroll bar's height value changes, and adjust according to both:
                verticalScrollBar.Visual.SizeChanged += HandleVerticalScrollBarThumbSizeChanged;
            }
        }

        if (horizontalScrollBarVisual != null)
        {
            if (horizontalScrollBarVisual.FormsControlAsObject == null)
            {
                horizontalScrollBar = new ScrollBar(horizontalScrollBarVisual);
            }
            else
            {
                horizontalScrollBar = horizontalScrollBarVisual.FormsControlAsObject as ScrollBar;
            }

            if (horizontalScrollBar != null)
            {
                horizontalScrollBar.Orientation = Orientation.Horizontal;
                horizontalScrollBar.ValueChanged += HandleHorizontalScrollBarValueChanged;
                horizontalScrollBar.ComputedChangeReported = _computedChangeHandler ??= HandleScrollBarComputedChange;

                if (_isSmallChangeSet)
                {
                    horizontalScrollBar.SmallChange = _smallChange;
                }
                else
                {
                    horizontalScrollBar.SetComputedSmallChange(10);
                }
                if (_isLargeChangeSet)
                {
                    horizontalScrollBar.LargeChange = _largeChange;
                }
                else if (horizontalScrollBar.ViewportSize > 0)
                {
                    horizontalScrollBar.SetComputedLargeChange(horizontalScrollBar.ViewportSize);
                }

                horizontalScrollBar.Visual.SizeChanged += HandleHorizontalScrollBarThumbSizeChanged;
            }
        }

        if (innerPanel != null)
        {
            innerPanel.SizeChanged += HandleInnerPanelSizeChanged;
            innerPanel.PositionChanged += HandleInnerPanelPositionChanged;
            _contentWatch = innerPanel.WatchContent(SettleAutoBars);
        }
        if (clipContainer != null)
        {
            clipContainer.SizeChanged += HandleClipContainerSizeChanged;
        }

        Visual.MouseWheelScroll += HandleMouseWheelScroll;
        Visual.RollOverBubbling += HandleRollOver;
        Visual.SizeChanged += HandleVisualSizeChanged;

        if (_layoutResumedVisual != null)
        {
            _layoutResumedVisual.LayoutResumed -= HandleVisualLayoutResumed;
            _layoutResumedVisual.ParentChanged -= HandleVisualParentChanged;
        }
        _layoutResumedVisual = Visual;
        _layoutResumedVisual.LayoutResumed += HandleVisualLayoutResumed;
        _layoutResumedVisual.ParentChanged += HandleVisualParentChanged;

        UpdateVerticalScrollBarValues();
        UpdateHorizontalScrollBarValues();

        base.ReactToVisualChanged();

        UpdateState();
    }

    protected override void RefreshInternalVisualReferences()
    {
        innerPanel = Visual.GetGraphicalUiElementByName("InnerPanelInstance");
        clipContainer = Visual.GetGraphicalUiElementByName("ClipContainerInstance");
        _stickyHeaderOverlay = Visual.GetGraphicalUiElementByName(StickyHeaderOverlayInstanceName);
    }

    /// <inheritdoc/>
    protected override void ReactToVisualRemoved()
    {
        if (Visual != null)
        {
            Visual.MouseWheelScroll -= HandleMouseWheelScroll;
            Visual.RollOverBubbling -= HandleRollOver;
            Visual.SizeChanged -= HandleVisualSizeChanged;

            if(innerPanel != null)
            {
                innerPanel.SizeChanged -= HandleInnerPanelSizeChanged;
                innerPanel.PositionChanged -= HandleInnerPanelPositionChanged;
                innerPanel.StopWatchingContent();
                _contentWatch = null;
                _settledAutoBarInputs = null;
            }
            if (clipContainer != null)
            {
                clipContainer.SizeChanged -= HandleClipContainerSizeChanged;
                _clipWithoutAutoBars = null;
            }

            if(verticalScrollBar != null)
            {
                verticalScrollBar.Visual.SizeChanged -= HandleVerticalScrollBarThumbSizeChanged;
                verticalScrollBar.ValueChanged -= HandleVerticalScrollBarValueChanged;
                verticalScrollBar.ComputedChangeReported = null;
            }

            if(horizontalScrollBar != null)
            {
                horizontalScrollBar.Visual.SizeChanged -= HandleHorizontalScrollBarThumbSizeChanged;
                horizontalScrollBar.ValueChanged -= HandleHorizontalScrollBarValueChanged;
                horizontalScrollBar.ComputedChangeReported = null;
            }

        }

        // The removed Visual's bars no longer belong to this control. The next Visual assigns them
        // again only if it has bars of its own.
        verticalScrollBar = null;
        horizontalScrollBar = null;

        base.ReactToVisualRemoved();
    }

    private void HandleRollOver(object? sender, RoutedEventArgs args)
    {
        // On the frame a touch first makes contact, XChange/YChange reflect the jump from
        // wherever the cursor last was (a prior tap, or 0,0) to the new touch position, not
        // real finger movement. Applying that as a scroll delta causes a random-looking jump
        // on every tap and can shift content out from under the finger, eating the tap (#4394).
        if (MainCursor.PrimaryDown && MainCursor.LastInputDevice == InputDevice.TouchScreen &&
            !MainCursor.PrimaryPush)
        {
            ScrollVerticallyContinuously(-MainCursor.YChange /
                global::RenderingLibrary.ISystemManagers.Default.Renderer.Camera.Zoom);

            if(horizontalScrollBar != null)
            {
                horizontalScrollBar.Value -= MainCursor.XChange /
                    global::RenderingLibrary.ISystemManagers.Default.Renderer.Camera.Zoom;
            }

            args.Handled = true;
        }
    }


    #endregion

    #region Events

    public event EventHandler? ScrollChanged;

    #endregion

    public override void AddChild(FrameworkElement child)
    {
        if (InnerPanel != null)
        {
            this.InnerPanel.AddChild(child.Visual);
        }
        else
        {
            base.AddChild(child);
        }
    }

    /// <summary>Inserts <paramref name="child"/> into <see cref="InnerPanel"/> at <paramref name="index"/>; throws like <see cref="System.Collections.Generic.List{T}.Insert"/> if the index is out of range.</summary>
    public void InsertChild(int index, FrameworkElement child)
    {
        if (child.Visual == null)
        {
            throw new InvalidOperationException($"The child of type {child.GetType()} must have a Visual before being added to the parent");
        }
        InsertChild(index, child.Visual);
    }

    /// <summary>Inserts <paramref name="child"/> into <see cref="InnerPanel"/> at <paramref name="index"/>, moving it if it is already there; throws like <see cref="System.Collections.Generic.List{T}.Insert"/> if the index is out of range.</summary>
    public void InsertChild(int index, GraphicalUiElement child)
    {
        var children = (InnerPanel ?? Visual).Children;
        var existingIndex = children.IndexOf(child);
        if (existingIndex >= 0)
        {
            children.Move(existingIndex, index);
        }
        else
        {
            children.Insert(index, child);
        }
    }

    public override void RemoveChild(FrameworkElement child)
    {
        if (InnerPanel != null)
        {
            RemoveChildVisual(child.Visual);
        }
        else
        {
            base.RemoveChild(child);
        }
    }

    public override void AddChild(GraphicalUiElement child)
    {
        if (InnerPanel != null)
        {
            this.InnerPanel.AddChild(child);
        }
        else
        {
            base.AddChild(child);
        }
    }

    public override void RemoveChild(GraphicalUiElement child)
    {
        if (InnerPanel != null)
        {
            RemoveChildVisual(child);
        }
        else
        {
            base.RemoveChild(child);
        }
    }

    private void RemoveChildVisual(GraphicalUiElement child)
    {
        // If the visual is a registered sticky header, unregister first so its
        // placeholder is dropped and the header is restored to the inner panel.
        // Then the standard remove will actually find it.
        if (IsRegisteredStickyHeader(child))
        {
            UnregisterStickyHeader(child);
        }
        else
        {
            // If the visual is a registered terminator, drop the registration
            // so the stack-side cleanup doesn't run against a stale entry.
            // The visual is already a child of innerPanel, so the standard
            // remove below will dispose it.
            for (int i = _stickyHeaders.Count - 1; i >= 0; i--)
            {
                StickyHeaderEntry entry = _stickyHeaders[i];
                if (entry.IsTerminator && entry.Placeholder == child)
                {
                    _stickyHeaders.RemoveAt(i);
                }
            }
        }
        this.InnerPanel.Children.Remove(child);
        RecomputeStickyHeaders();
    }

    private bool IsRegisteredStickyHeader(GraphicalUiElement visual)
    {
        for (int i = 0; i < _stickyHeaders.Count; i++)
        {
            if (_stickyHeaders[i].Header == visual)
            {
                return true;
            }
        }
        return false;
    }


    #region Scroll Methods

    /// <summary>
    /// Scrolls so that <paramref name="element"/>, a control anywhere inside this viewer, is in view.
    /// Focus does not change. See <see cref="ScrollIntoView(GraphicalUiElement, ScrollIntoViewStyle)"/>.
    /// </summary>
    /// <param name="element">The control to scroll into view.</param>
    /// <param name="style">The desired location of the element after scrolling.</param>
    public void ScrollIntoView(FrameworkElement element, ScrollIntoViewStyle style = ScrollIntoViewStyle.BringIntoView) =>
        ScrollIntoView(element.Visual, style);

    /// <summary>
    /// Scrolls so that <paramref name="element"/>, a visual anywhere inside this viewer, is in view.
    /// Focus does not change, and only the vertical axis scrolls. <see cref="ScrollIntoViewStyle.BringIntoView"/>
    /// scrolls the least amount (an element taller than the view and below it gets its bottom aligned);
    /// Top, Center and Bottom align the element with that part of the view. A request made while the viewer is
    /// hidden is applied once it is shown (the latest request wins). Does nothing if the element is not
    /// inside this viewer.
    /// </summary>
    /// <param name="element">The visual to scroll into view.</param>
    /// <param name="style">The desired location of the element after scrolling.</param>
    public void ScrollIntoView(GraphicalUiElement element, ScrollIntoViewStyle style = ScrollIntoViewStyle.BringIntoView)
    {
        if (innerPanel == null || clipContainer == null || !IsInsideInnerPanel(element))
        {
            return;
        }

        // Layout is deferred while a viewer is invisible (or inside an invisible parent), so its children
        // still sit at their unlaid-out positions and scrolling now would land anywhere (#6643). Remember
        // the request and apply it once shown.
        if (!Visual.AbsoluteVisible)
        {
            _pendingScrollElement = element;
            _pendingScrollStyle = style;
            return;
        }

        _pendingScrollElement = null;

        if (verticalScrollBar == null)
        {
            return;
        }

        switch (style)
        {
            case ScrollIntoViewStyle.BringIntoView:
                verticalScrollBar.Value += GetAmountToShow(element.AbsoluteTop, element.AbsoluteBottom,
                    clipContainer.AbsoluteTop, clipContainer.AbsoluteBottom, alignLeadingEdgeIfLarger: false);
                break;
            case ScrollIntoViewStyle.Top:
                verticalScrollBar.Value += element.AbsoluteTop - clipContainer.AbsoluteTop;
                break;
            case ScrollIntoViewStyle.Center:
                float elementCenter = element.AbsoluteTop + element.AbsoluteHeight / 2;
                float viewCenter = clipContainer.AbsoluteTop + clipContainer.AbsoluteHeight / 2;
                verticalScrollBar.Value += elementCenter - viewCenter;
                break;
            case ScrollIntoViewStyle.Bottom:
                double target = verticalScrollBar.Value + element.AbsoluteBottom - clipContainer.AbsoluteBottom;
                // Rounding down would cut off the element's bottom, so round up whichever way the view moves.
                verticalScrollBar.Value = SnapVerticalScrollValue(target, double.NegativeInfinity, roundToNearest: false);
                break;
        }
    }

    private GraphicalUiElement? _pendingScrollElement;
    private ScrollIntoViewStyle _pendingScrollStyle;
    private InteractiveGue? _layoutResumedVisual;

    /// <summary>
    /// Drops a scroll-into-view request queued while this viewer was hidden.
    /// </summary>
    private protected void ClearPendingScrollIntoView() => _pendingScrollElement = null;

    /// <summary>
    /// Performs a scroll-into-view that was requested while this viewer was not visible. Does nothing if
    /// there is no pending request, the viewer is still not visible, or the element has left the viewer.
    /// </summary>
    internal void ApplyPendingScrollIntoView()
    {
        GraphicalUiElement? element = _pendingScrollElement;
        if (element == null || !Visual.AbsoluteVisible)
        {
            return;
        }

        _pendingScrollElement = null;
        ScrollIntoView(element, _pendingScrollStyle);
    }

    private void HandleVisualLayoutResumed(object? sender, EventArgs e)
    {
        RequestSettleAutoBars();
        ApplyPendingScrollIntoView();
    }

    // Reparenting under a visible parent lays the viewer out without resuming anything.
    private void HandleVisualParentChanged(object? sender, GraphicalUiElement.ParentChangedEventArgs e) =>
        ApplyPendingScrollIntoView();

    private bool IsInsideInnerPanel(GraphicalUiElement element)
    {
        GraphicalUiElement? ancestor = element.Parent;
        while (ancestor != null && ancestor != innerPanel)
        {
            ancestor = ancestor.Parent;
        }
        return ancestor != null;
    }

    /// <summary>
    /// Scrolls both axes by the least amount that shows all of <paramref name="descendant"/>, an element
    /// inside <see cref="InnerPanel"/>. An element larger than the view gets its leading edge aligned.
    /// Does nothing when the viewer is hidden, the element is not inside the inner panel, or an axis
    /// has no scroll range.
    /// </summary>
    internal void ScrollDescendantIntoView(GraphicalUiElement descendant)
    {
        if (innerPanel == null || clipContainer == null || !Visual.AbsoluteVisible || !IsInsideInnerPanel(descendant))
        {
            return;
        }

        if (verticalScrollBar is { Maximum: > 0 })
        {
            verticalScrollBar.Value += GetAmountToShow(
                descendant.AbsoluteTop, descendant.AbsoluteBottom, clipContainer.AbsoluteTop, clipContainer.AbsoluteBottom);
        }
        if (horizontalScrollBar is { Maximum: > 0 })
        {
            horizontalScrollBar.Value += GetAmountToShow(
                descendant.AbsoluteLeft, descendant.AbsoluteRight, clipContainer.AbsoluteLeft, clipContainer.AbsoluteRight);
        }
    }

    // The least scroll that shows [start, end]. An element larger than the view gets its leading edge
    // aligned when alignLeadingEdgeIfLarger is true (focus); otherwise it is aligned to the edge it is past.
    private static double GetAmountToShow(float start, float end, float viewStart, float viewEnd, bool alignLeadingEdgeIfLarger = true)
    {
        bool isLargerThanView = end - start > viewEnd - viewStart;
        if (start < viewStart || (alignLeadingEdgeIfLarger && isLargerThanView))
        {
            return start - viewStart;
        }
        return end > viewEnd ? end - viewEnd : 0;
    }

    private void HandleMouseWheelScroll(object? sender, RoutedEventArgs args)
    {
        if(verticalScrollBar != null)
        {
            var isShiftHeld = false;

            var hasExplicitKeyboardsForUiControl = false;

#if !FRB
            foreach (var keyboard in FrameworkElement.KeyboardsForUiControl)
            {
                isShiftHeld |= keyboard.IsShiftDown;
                hasExplicitKeyboardsForUiControl = true;
            }
#endif

            if(!hasExplicitKeyboardsForUiControl)
            {
                if (FrameworkElement.MainKeyboard != null)
                {
                    isShiftHeld |= FrameworkElement.MainKeyboard.IsShiftDown;
                }
            }

            if (isShiftHeld == false)
            {
                if (verticalScrollBar == null)
                {
                    return;
                }
                var valueBefore = verticalScrollBar.Value;

                verticalScrollBar.Value -= MainCursor.ZVelocity * MouseWheelScrollSpeed;

                args.Handled = verticalScrollBar.Value != valueBefore;
            }
            else if(horizontalScrollBar != null)
            {
                var valueBefore = horizontalScrollBar.Value;

                horizontalScrollBar.Value -= MainCursor.ZVelocity * MouseWheelScrollSpeed;

                args.Handled = horizontalScrollBar.Value != valueBefore;
            }
        }
    }

    public void ScrollToBottom()
    {
        if (verticalScrollBar != null)
        {
            verticalScrollBar.Value = verticalScrollBar.Maximum;
        }
    }

    #endregion

    #region Event Handlers

    // The vertical value the inner panel was last placed at, so a snap knows which way the view moved.
    private double _appliedVerticalScrollValue;
    private bool _isSnappingVerticalScrollValue;
    private bool _isContinuousVerticalScroll;
    // Touch drags and the gamepad stick move the view a few pixels per frame. When those steps get
    // snapped, the unsnapped target is kept here so they add up instead of being rounded away.
    private double? _continuousVerticalTarget;
    private double _continuousVerticalResult;

    /// <summary>
    /// Returns the vertical scroll value to use instead of <paramref name="value"/>. The base returns it
    /// unchanged; ListBox snaps it to a row top. <paramref name="roundToNearest"/> is true for sources that
    /// set the value continuously (thumb drag, touch drag, gamepad stick); otherwise the result should move
    /// from <paramref name="previousValue"/> in the same direction as <paramref name="value"/>.
    /// </summary>
    private protected virtual double SnapVerticalScrollValue(double value, double previousValue, bool roundToNearest) => value;

    /// <summary>
    /// Returns the vertical scroll maximum to use instead of <paramref name="maximum"/>. The base returns it unchanged.
    /// </summary>
    private protected virtual double SnapVerticalScrollMaximum(double maximum) => maximum;

    private void ScrollVerticallyContinuously(double delta)
    {
        if (verticalScrollBar is not { } scrollBar)
        {
            return;
        }

        // Start from the unsnapped target only if nothing else moved the view since the last step.
        double start = _continuousVerticalTarget is { } target && _continuousVerticalResult == scrollBar.Value
            ? target
            : scrollBar.Value;
        double newTarget = System.Math.Max(scrollBar.Minimum, System.Math.Min(scrollBar.Maximum, start + delta));

        _isContinuousVerticalScroll = true;
        try
        {
            scrollBar.Value = newTarget;
        }
        finally
        {
            _isContinuousVerticalScroll = false;
        }
        _continuousVerticalTarget = newTarget;
        _continuousVerticalResult = scrollBar.Value;
    }

    private void HandleVerticalScrollBarValueChanged(object? sender, EventArgs e)
    {
        if (verticalScrollBar is { } scrollBar && !_isSnappingVerticalScrollValue)
        {
            double unsnapped = scrollBar.Value;
            double snapped = SnapVerticalScrollValue(unsnapped, _appliedVerticalScrollValue,
                roundToNearest: _isContinuousVerticalScroll || scrollBar.IsThumbBeingDragged);
            if (snapped != unsnapped)
            {
                _isSnappingVerticalScrollValue = true;
                try
                {
                    scrollBar.Value = snapped;
                }
                finally
                {
                    _isSnappingVerticalScrollValue = false;
                }
                // The snapped value is inside [Minimum, Maximum], so setting it raised a nested
                // ValueChanged, which placed the panel.
                return;
            }
        }

        _appliedVerticalScrollValue = verticalScrollBar?.Value ?? 0;

        if (innerPanel != null && verticalScrollBar != null)
        {
            reactToInnerPanelPositionOrSizeChanged = false;
            innerPanel.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
            innerPanel.Y = -(float)verticalScrollBar.Value;
            reactToInnerPanelPositionOrSizeChanged = true;
        }

        ScrollChanged?.Invoke(this, EventArgs.Empty);

        RecomputeStickyHeaders();
    }

    private void HandleHorizontalScrollBarValueChanged(object? sender, EventArgs e)
    {
        if(horizontalScrollBar != null && innerPanel != null)
        {
            reactToInnerPanelPositionOrSizeChanged = false;
            innerPanel.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
            innerPanel.X = -(float)horizontalScrollBar.Value;
            reactToInnerPanelPositionOrSizeChanged = true;
            ScrollChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void HandleInnerPanelSizeChanged(object? sender, EventArgs e)
    {
        if (reactToInnerPanelPositionOrSizeChanged)
        {
            if(this.HorizontalSizeMode == SizeMode.Fixed)
            {
                UpdateHorizontalScrollBarValues();
            }
            if(this.VerticalSizeMode == SizeMode.Fixed)
            {
                UpdateVerticalScrollBarValues();
            }
        }
        RecomputeStickyHeaders();
    }

    private void HandleVisualSizeChanged(object? sender, EventArgs args)
    {
        if (reactToInnerPanelPositionOrSizeChanged)
        {
            if(this.HorizontalSizeMode == SizeMode.Fixed)
            {
                UpdateHorizontalScrollBarValues();
            }
            if (this.VerticalSizeMode == SizeMode.Fixed)
            {
                UpdateVerticalScrollBarValues();
            }
        }
        RecomputeStickyHeaders();
    }

    private void HandleVerticalScrollBarThumbSizeChanged(object? sender, EventArgs args)
    {
        if (reactToInnerPanelPositionOrSizeChanged)
        {
            UpdateVerticalScrollBarValues();
        }
    }

    private void HandleHorizontalScrollBarThumbSizeChanged(object? sender, EventArgs args)
    {
        if (reactToInnerPanelPositionOrSizeChanged)
        {
            UpdateHorizontalScrollBarValues();
        }
    }

    private void HandleInnerPanelPositionChanged(object? sender, EventArgs e)
    {
        if (reactToInnerPanelPositionOrSizeChanged)
        {
            UpdateVerticalScrollBarValues();
            UpdateHorizontalScrollBarValues();
        }
    }

    #endregion

    #region Sticky headers

    /// <summary>
    /// Registers a child of <see cref="InnerPanel"/> as a sticky header. The
    /// header will pin to the top of the viewport once the user scrolls past
    /// it, and will be bumped off-screen by the next sticky header below.
    /// </summary>
    /// <remarks>
    /// The header must already be a child of <see cref="InnerPanel"/> (typically
    /// added via <see cref="AddChild(GraphicalUiElement)"/>). On registration
    /// the header is replaced in the stack by an internally-managed placeholder
    /// of equal height and reparented into <see cref="StickyHeaderOverlay"/>.
    /// On <see cref="UnregisterStickyHeader(GraphicalUiElement)"/> the header
    /// is restored to the placeholder's slot and the placeholder is destroyed.
    ///
    /// If the underlying visual does not provide a sticky-header overlay
    /// container, this method is a no-op.
    /// </remarks>
    public void RegisterStickyHeader(GraphicalUiElement header)
    {
        if (header == null)
        {
            throw new ArgumentNullException(nameof(header));
        }
        if (_stickyHeaderOverlay == null)
        {
            return;
        }
        if (header.Parent != innerPanel)
        {
            throw new ArgumentException(
                $"The header must be a direct child of {nameof(InnerPanel)} before being registered. " +
                $"Add it via {nameof(AddChild)} first.",
                nameof(header));
        }

        // Capture the header's height before we move it; reparenting can
        // re-trigger layout and we want the size as the user sees it now.
        float headerHeight = header.AbsoluteHeight;

        // Build the placeholder, then swap header → placeholder at the same
        // index in the inner panel's stack so nothing visually shifts.
        InteractiveGue placeholder = new(new InvisibleRenderable());
        placeholder.Width = 0;
        placeholder.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        placeholder.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        placeholder.Height = headerHeight;
        placeholder.HasEvents = false;

        int headerIndex = InnerPanel.Children.IndexOf(header);
        // headerIndex is guaranteed >= 0 by the Parent check above.
        header.Parent = _stickyHeaderOverlay;
        InnerPanel.Children.Insert(headerIndex, placeholder);

        StickyHeaderEntry entry = new(placeholder)
        {
            Header = header,
        };
        entry.HeaderSizeChangedHandler = (_, _) =>
        {
            entry.Placeholder.Height = entry.Header.AbsoluteHeight;
            RecomputeStickyHeaders();
        };
        header.SizeChanged += entry.HeaderSizeChangedHandler;

        _stickyHeaders.Add(entry);
        RecomputeStickyHeaders();
    }

    /// <inheritdoc cref="RegisterStickyHeader(GraphicalUiElement)"/>
    public void RegisterStickyHeader(FrameworkElement header)
    {
        if (header == null)
        {
            throw new ArgumentNullException(nameof(header));
        }
        RegisterStickyHeader(header.Visual);
    }

    /// <summary>
    /// Removes a previously-registered sticky header. The header is moved back
    /// to its placeholder's slot in the stack and the placeholder is destroyed.
    /// </summary>
    public void UnregisterStickyHeader(GraphicalUiElement header)
    {
        if (header == null)
        {
            return;
        }
        // Collect-then-restore: RestoreEntry triggers layout which can re-enter
        // RecomputeStickyHeaders, and that path's defensive cleanup may remove
        // entries we are about to touch. Remove from the list first so the
        // re-entry sees nothing to do.
        for (int i = _stickyHeaders.Count - 1; i >= 0; i--)
        {
            StickyHeaderEntry entry = _stickyHeaders[i];
            if (entry.Header == header)
            {
                _stickyHeaders.RemoveAt(i);
                RestoreEntry(entry);
            }
        }
        RecomputeStickyHeaders();
    }

    /// <inheritdoc cref="UnregisterStickyHeader(GraphicalUiElement)"/>
    public void UnregisterStickyHeader(FrameworkElement header)
    {
        if (header == null)
        {
            return;
        }
        UnregisterStickyHeader(header.Visual);
    }

    /// <summary>
    /// Removes all sticky-header registrations, restoring each header to its
    /// placeholder's slot in the stack.
    /// </summary>
    public void ClearStickyHeaders()
    {
        // Snapshot then clear before restoring, for the same re-entrancy
        // reason as UnregisterStickyHeader.
        StickyHeaderEntry[] snapshot = _stickyHeaders.ToArray();
        _stickyHeaders.Clear();
        for (int i = 0; i < snapshot.Length; i++)
        {
            RestoreEntry(snapshot[i]);
        }
    }

    /// <summary>
    /// Adds an invisible, zero-height marker at the current end of
    /// <see cref="InnerPanel"/>'s children that ends the active sticky region.
    /// The previous sticky header is bumped off the top when this terminator
    /// scrolls up to it; nothing pins after the terminator (until the next
    /// sticky header arrives, if any).
    /// </summary>
    /// <returns>
    /// The marker visual. Pass it to <see cref="RemoveChild(GraphicalUiElement)"/>
    /// to remove the terminator (the previously-bumped header will then pin
    /// indefinitely, or until the next bumper).
    /// </returns>
    /// <remarks>
    /// If the underlying visual does not provide a sticky-header overlay
    /// container, this method is a no-op and returns null.
    /// </remarks>
    public GraphicalUiElement? AddStickyHeaderTerminator()
    {
        if (_stickyHeaderOverlay == null)
        {
            return null;
        }

        InteractiveGue marker = new(new InvisibleRenderable());
        marker.Width = 0;
        marker.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        marker.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        marker.Height = 0;
        marker.HasEvents = false;
        InnerPanel.Children.Add(marker);

        _stickyHeaders.Add(new StickyHeaderEntry(marker)
        {
            IsTerminator = true,
        });
        RecomputeStickyHeaders();
        return marker;
    }

    private void RestoreEntry(StickyHeaderEntry entry)
    {
        if (entry.IsTerminator)
        {
            // Terminator: just remove the marker from the stack. There's no
            // header to restore.
            InnerPanel.Children.Remove(entry.Placeholder);
            return;
        }

        entry.Header!.SizeChanged -= entry.HeaderSizeChangedHandler;

        // Put the header back where its placeholder is, then drop the placeholder.
        int placeholderIndex = InnerPanel.Children.IndexOf(entry.Placeholder);
        if (placeholderIndex >= 0)
        {
            InnerPanel.Children.RemoveAt(placeholderIndex);
            entry.Header.Parent = innerPanel;
            // Parent assignment appended; move it to the placeholder's slot.
            int newIndex = InnerPanel.Children.IndexOf(entry.Header);
            if (newIndex >= 0 && newIndex != placeholderIndex)
            {
                InnerPanel.Children.RemoveAt(newIndex);
                InnerPanel.Children.Insert(placeholderIndex, entry.Header);
            }
        }
    }

    private void RecomputeStickyHeaders()
    {
        if (_stickyHeaderOverlay == null || _stickyHeaders.Count == 0)
        {
            return;
        }

        // Defensive cleanup: if anyone reached past the API and yanked a
        // placeholder/marker out of the inner panel, drop the stale entry
        // (and unsubscribe its handler) instead of computing positions
        // against a detached visual.
        for (int i = _stickyHeaders.Count - 1; i >= 0; i--)
        {
            StickyHeaderEntry entry = _stickyHeaders[i];
            if (entry.Placeholder.Parent != innerPanel)
            {
                if (!entry.IsTerminator)
                {
                    entry.Header!.SizeChanged -= entry.HeaderSizeChangedHandler;
                }
                _stickyHeaders.RemoveAt(i);
            }
        }
        if (_stickyHeaders.Count == 0)
        {
            return;
        }

        // Sort by placeholder absolute Y so the "next entry" relationship
        // matches what the user sees, regardless of registration order.
        // Terminators participate in the sort — they bump preceding headers
        // when scrolled up to.
        _stickyHeaders.Sort(static (a, b) =>
            a.Placeholder.AbsoluteTop.CompareTo(b.Placeholder.AbsoluteTop));

        float overlayTop = _stickyHeaderOverlay.AbsoluteTop;

        for (int i = 0; i < _stickyHeaders.Count; i++)
        {
            StickyHeaderEntry entry = _stickyHeaders[i];
            if (entry.IsTerminator)
            {
                // Terminators never pin and never get their Y rewritten —
                // they're just stack children whose top participates in the
                // bump math for the preceding header.
                continue;
            }

            float naturalRelY = entry.Placeholder.AbsoluteTop - overlayTop;
            // Pin against the top of the overlay (Y=0) once we've scrolled
            // past the placeholder.
            float headerY = System.Math.Max(naturalRelY, 0f);

            // Bump: if the next entry (header or terminator) is closing in
            // on our bottom edge, slide off to make room.
            if (i + 1 < _stickyHeaders.Count)
            {
                float nextRelY = _stickyHeaders[i + 1].Placeholder.AbsoluteTop - overlayTop;
                float maxY = nextRelY - entry.Header!.AbsoluteHeight;
                if (headerY > maxY)
                {
                    headerY = maxY;
                }
            }

            entry.Header!.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
            entry.Header.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Top;
            entry.Header.Y = headerY;
        }
    }

    #endregion

    #region Focus-related methods

    public IInputReceiver? ParentInputReceiver =>
    this.GetParentInputReceiver();

    public virtual void OnGainFocus()
    {
        IsFocused = true;

    }

    public virtual void OnLoseFocus()
    {
        IsFocused = false;
    }

    public virtual void OnFocusUpdatePreview(RoutedEventArgs args)
    {
        // todo - check for ESC and return handled, steal focus from children
#if !FRB
        // Previews run outermost first. An open drop-down closes on Escape before this ScrollViewer takes it.
        if (InteractiveGue.CurrentInputReceiver is ComboBox { IsDropDownOpen: true })
        {
            return;
        }

        // A focused text box owns Escape so it can raise EditCancelled; taking focus here would end the edit
        // before the box saw the key.
        if (InteractiveGue.CurrentInputReceiver is TextBoxBase)
        {
            return;
        }

        foreach(var keyboard in FrameworkElement.KeyboardsForUiControl)
        {
            // eventually we want to support combos but for now use esc:
            if(keyboard.KeyPushed(Keys.Escape))
            {
                DoItemsHaveFocus = false;
                IsFocused = true;
                args.Handled = true;
                break;
            }
        }
#endif
    }

    public virtual void OnFocusUpdate()
    {
        if (DoItemsHaveFocus)
        {
            DoItemFocusUpdate();
        }
        else
        {
            DoTopLevelFocusUpdate();
        }

#if !FRB
        base.HandleKeyboardFocusUpdate();
#endif

        RaiseFocusUpdate();
    }

    /// <summary>
    /// Raises <see cref="FocusUpdate"/>. Called by derived controls that override <see cref="OnFocusUpdate"/>
    /// without calling the base implementation.
    /// </summary>
    protected void RaiseFocusUpdate() => FocusUpdate?.Invoke(this);

    private void DoTopLevelFocusUpdate()
    {
        var gamepads = FrameworkElement.GamePadsForUiControl;

        for (int i = 0; i < gamepads.Count; i++)
        {
            var gamepad = gamepads[i];

            HandleGamepadNavigation(gamepad);

            ApplyGamepadStickScroll(gamepad);

            if (IsEnabled && gamepad.ButtonPushed(GamepadButton.A))
            {
                DoItemsHaveFocus = true;
            }

            // ListBox has this, does ScrollViewer need it?
            //void RaiseIfPushedAndEnabled(Buttons button)
            //{
            //    if (IsEnabled && gamepad.ButtonPushed(button))
            //    {
            //        ControllerButtonPushed?.Invoke(button);
            //    }
            //}

            //RaiseIfPushedAndEnabled(Buttons.B);
            //RaiseIfPushedAndEnabled(Buttons.X);
            //RaiseIfPushedAndEnabled(Buttons.Y);
            //RaiseIfPushedAndEnabled(Buttons.Start);
            //RaiseIfPushedAndEnabled(Buttons.Back);
            //RaiseIfPushedAndEnabled(Buttons.DPadLeft);
            //RaiseIfPushedAndEnabled(Buttons.DPadRight);

#if FRB
            //RaiseIfPushedAndEnabled(Buttons.LeftStickAsDPadLeft);
            //RaiseIfPushedAndEnabled(Buttons.LeftStickAsDPadRight);
#endif
        }



#if !FRB

        foreach (var keyboard in KeyboardsForUiControl)
        {
            foreach (var keyCombo in FrameworkElement.ClickCombos)
            {
                if (IsEnabled && keyCombo.IsComboPushed())
                {
                    DoItemsHaveFocus = true;
                    break;
                }
            }
        }
#endif
    }

    // Elapsed-time source for ApplyGamepadStickScroll, so scroll speed is frame-rate independent.
    // Null until the first call so the initial frame only records a baseline instead of jumping
    // by a spurious large delta.
    double? _lastGamepadStickScrollTime;

    /// <summary>
    /// Applies continuous vertical scrolling from the gamepad's right analog stick, scaled by
    /// elapsed time. Shared by <see cref="ScrollViewer"/> and <see cref="ListBox"/> so the two
    /// separate <c>DoTopLevelFocusUpdate</c> copies don't each need their own stick-scroll code.
    /// Horizontal (X) scrolling is not wired up yet.
    /// </summary>
    public void ApplyGamepadStickScroll(GamePadForNavigation gamepad) =>
        ApplyGamepadStickScroll(gamepad.RightStick);

    /// <summary>
    /// Applies continuous vertical scrolling from <paramref name="stick"/>, scaled by elapsed
    /// time. Call this directly — instead of relying on the automatic per-frame loop over
    /// <see cref="FrameworkElement.GamePadsForUiControl"/> — when a specific gamepad's stick
    /// should drive this specific control every frame regardless of focus, e.g. one gamepad
    /// permanently paired with one <see cref="ListBox"/> in a split-input UI (Gum's Forms
    /// system has a single global focus, not one focus per gamepad).
    /// </summary>
    public void ApplyGamepadStickScroll(AnalogStickForScroll stick)
    {
        var currentTime = InteractiveGue.CurrentGameTime;
        // FlatRedBall.Input.AnalogStick implements I2DInput.X/Y explicitly (not as public
        // members), unlike Gum.Input.IAnalogStick where Y is a plain public property.
#if FRB
        var y = ((FlatRedBall.Input.I2DInput)stick).Y;
#else
        var y = stick.Y;
#endif

        if (y != 0 && _lastGamepadStickScrollTime.HasValue)
        {
            var elapsedSeconds = currentTime - _lastGamepadStickScrollTime.Value;
            if (elapsedSeconds > 0)
            {
                ScrollVerticallyContinuously(-y * GamepadStickScrollSpeed * elapsedSeconds);
                PushValueToViewModel(nameof(VerticalScrollBarValue));
            }
        }

        _lastGamepadStickScrollTime = currentTime;
    }

    private void DoItemFocusUpdate()
    {

    }

    public void DoKeyboardAction(IInputReceiverKeyboard keyboard)
    {
    }

#endregion

    #region UpdateTo methods

    // Called on every layout update to keep Auto applied. Fixed is deliberately not
    // re-applied here so a size-mode state authored on the Visual is not overwritten by the
    // control's default; Fixed is applied only when the property changes.
    private void UpdateToSizeMode()
    {
        if(VerticalSizeMode == SizeMode.Auto)
        {
            ApplyVerticalSizeModeState();
        }
        if(HorizontalSizeMode == SizeMode.Auto)
        {
            ApplyHorizontalSizeModeState();
        }
    }

    private void ApplyVerticalSizeModeState()
    {
        string state = VerticalSizeMode == SizeMode.Fixed ? "Fixed" : "Auto";
        Visual.SetProperty("VerticalSizeModeState", state);
    }

    private void ApplyHorizontalSizeModeState()
    {
        string state = HorizontalSizeMode == SizeMode.Fixed ? "Fixed" : "Auto";
        Visual.SetProperty("HorizontalSizeModeState", state);
    }

    // Currently this is public because Gum objects don't have events
    // when positions and sizes change. Eventually, we'll have this all
    // handled internally and this can be made private.
    public void UpdateVerticalScrollBarValues()
    {
        RefreshVerticalScrollBar();
        RequestSettleAutoBars();
    }

    private void UpdateHorizontalScrollBarValues()
    {
        RefreshHorizontalScrollBar();
        RequestSettleAutoBars();
    }

    // Never settles the Auto bars, so SettleAutoBars can use it.
    private void RefreshVerticalScrollBar()
    {
        if (_isTryingWithoutBars || verticalScrollBar is not { } scrollBar || innerPanel is not { } panel || clipContainer is not { } clip)
        {
            return;
        }

        // Set the values here:
        SetVerticalScrollBarValuesFromVisuals();

        // Record the inner panel height before (possibly) changing the
        // scroll bar height...
        var innerPanelHeight = panel.AbsoluteHeight;

        SetScrollBarVisibility(scrollBar, verticalScrollBarVisibility, panel, clip, isVertical: true, ref _isSettingVerticalBarVisibility);

        // now that we've set the visibility state, let's see if the height has changed
        var didHeightChange = panel.AbsoluteHeight != innerPanelHeight;
        if (didHeightChange)
        {
            // It changed, which can adjust the scroll bar height so let's adjust it again
            SetVerticalScrollBarValuesFromVisuals();
        }

        void SetVerticalScrollBarValuesFromVisuals()
        {
            scrollBar.Minimum = 0;
            _verticalViewportMeasuredFrom = clip.AbsoluteHeight;
            scrollBar.ViewportSize = clip.AbsoluteHeight;

            var innerPanelHeight = panel.AbsoluteHeight;
            var clipContainerHeight = clip.AbsoluteHeight;
            var maxValue = innerPanelHeight - clipContainerHeight;

            maxValue = System.Math.Max(0, maxValue);

            scrollBar.Maximum = SnapVerticalScrollMaximum(maxValue);
        }

        var oldReact = reactToInnerPanelPositionOrSizeChanged;
        reactToInnerPanelPositionOrSizeChanged = false;
        UpdateToSizeMode();

        reactToInnerPanelPositionOrSizeChanged = oldReact;

        RefreshStaleBars();
    }

    private void RefreshStaleBars()
    {
        if (_isRefreshingStaleBars || clipContainer is not { } clip)
        {
            return;
        }

        _isRefreshingStaleBars = true;
        try
        {
            // Each pass can show or hide a bar and so resize the clip again; three passes settle every
            // combination of two bars.
            for (int i = 0; i < 3; i++)
            {
                if (verticalScrollBar != null && clip.AbsoluteHeight != _verticalViewportMeasuredFrom)
                {
                    RefreshVerticalScrollBar();
                }
                else if (horizontalScrollBar != null && clip.AbsoluteWidth != _horizontalViewportMeasuredFrom)
                {
                    RefreshHorizontalScrollBar();
                }
                else
                {
                    break;
                }
            }
        }
        finally
        {
            _isRefreshingStaleBars = false;
        }
    }

    // Content whose height follows its width (or the reverse) can fit beside the bar and overflow without it. An
    // Auto bar stays visible then, or it would show and hide without end.
    private void SetScrollBarVisibility(ScrollBar scrollBar, ScrollBarVisibility visibility, GraphicalUiElement panel,
        GraphicalUiElement clip, bool isVertical, ref bool isSetting)
    {
        bool isNested = isSetting;
        if (!_isSettingVerticalBarVisibility && !_isSettingHorizontalBarVisibility)
        {
            RecordClipWithoutAutoBars(clip);
        }
        isSetting = true;
        ScrollViewer? measuring = s_settlingViewer is { } settling && settling != this && IsMeasuredBy(settling) ? settling : null;
        int unmeasuredChanges = measuring?.UnmeasuredChangeCount ?? 0;
        try
        {
            // A nested update runs in the middle of showing or hiding this bar, so it can only show it. Otherwise
            // SettleAutoBars hides it, unless layout is deferred and there is nothing to measure without the bar.
            SetBarVisible(scrollBar, visibility switch
            {
                ScrollBarVisibility.Hidden => false,
                ScrollBarVisibility.Visible => true,
                _ => IsOverflowing(panel, clip, isVertical) || (scrollBar.IsVisible && (isNested || CanSettleAutoBars())),
            });

            if (visibility == ScrollBarVisibility.Auto && !scrollBar.IsVisible && IsOverflowing(panel, clip, isVertical))
            {
                SetBarVisible(scrollBar, true);
            }
        }
        finally
        {
            isSetting = isNested;
            if (measuring != null)
            {
                measuring.UnmeasuredChangeCount = unmeasuredChanges;
            }
        }
    }

    // Everything the last SettleAutoBars decided from. While it is the same, so is the answer.
    private readonly record struct AutoBarInputs(int ContentVersion, float ViewerWidth, float ViewerHeight,
        float ClipWidth, float ClipHeight, float PanelWidth, float PanelHeight,
        ScrollBarVisibility VerticalVisibility, ScrollBarVisibility HorizontalVisibility,
        bool IsVerticalVisible, bool IsHorizontalVisible);

    private int ContentVersion => _contentWatch?.ContentVersion ?? 0;

    private AutoBarInputs GetAutoBarInputs(GraphicalUiElement panel, GraphicalUiElement clip) => new(
        ContentVersion, Visual.AbsoluteWidth, Visual.AbsoluteHeight,
        clip.AbsoluteWidth, clip.AbsoluteHeight, panel.AbsoluteWidth, panel.AbsoluteHeight,
        verticalScrollBarVisibility, horizontalScrollBarVisibility,
        verticalScrollBar?.IsVisible == true, horizontalScrollBar?.IsVisible == true);

    // Sizes measured with a bar hidden mean something only if hiding it lays out the content. There is no watch once
    // the Visual is removed.
    private bool CanSettleAutoBars() =>
        _contentWatch != null && !GraphicalUiElement.IsAllLayoutSuspended && innerPanel is { IsLayoutSuspended: false } panel &&
        !Visual.IsLayoutSuspended && !panel.IsHiddenWithinRenderTarget();

    private void RequestSettleAutoBars()
    {
        if (GraphicalUiElement.IsLayoutRunning)
        {
            _contentWatch?.QueueCheck();
        }
        else
        {
            SettleAutoBars();
        }
    }

    // The clip container's size while no Auto bar shows, for a viewer of this size.
    private readonly record struct ClipWithoutAutoBars(float ViewerWidth, float ViewerHeight, float ClipWidth, float ClipHeight);

    private bool IsAnyAutoBarVisible() =>
        (verticalScrollBarVisibility == ScrollBarVisibility.Auto && verticalScrollBar?.IsVisible == true) ||
        (horizontalScrollBarVisibility == ScrollBarVisibility.Auto && horizontalScrollBar?.IsVisible == true);

    private void RecordClipWithoutAutoBars(GraphicalUiElement clip)
    {
        // A bar just switched to Visible or Hidden can still show what it did before.
        if (IsShownOnlyIfAlwaysVisible(verticalScrollBar, verticalScrollBarVisibility) &&
            IsShownOnlyIfAlwaysVisible(horizontalScrollBar, horizontalScrollBarVisibility) && CanSettleAutoBars())
        {
            _clipWithoutAutoBars = new(Visual.AbsoluteWidth, Visual.AbsoluteHeight, clip.AbsoluteWidth, clip.AbsoluteHeight);
        }
    }

    private static bool IsShownOnlyIfAlwaysVisible(ScrollBar? scrollBar, ScrollBarVisibility visibility) =>
        scrollBar == null || scrollBar.IsVisible == (visibility == ScrollBarVisibility.Visible);

    // Anything but a bar that resizes the clip container also changes its size without the bars.
    private void HandleClipContainerSizeChanged(object? sender, EventArgs e)
    {
        if (!_isTryingWithoutBars && !_isSettingVerticalBarVisibility && !_isSettingHorizontalBarVisibility)
        {
            _clipWithoutAutoBars = null;
        }
    }

    // Content can overflow beside a bar and fit without it, such as text that wraps to fewer lines. So an Auto bar
    // that is showing is hidden to measure the content without it, and shown again only if the content overflows.
    //
    // One settle runs at a time on a thread. The viewers it affects (one inside it, or one that an event handler
    // edits) wait, and the first settle runs them all from one loop. Each gets a few passes in that loop, so viewers
    // that keep changing each other's answer end up in some state, and the next edit starts over.
    private void SettleAutoBars()
    {
        if (s_settlingViewer is not { } settling)
        {
            SettleWithWaitingViewers();
        }
        else if (!_isSettlingAutoBars && IsMeasuredBy(settling))
        {
            // The viewer being tried is measuring this one, so it needs the answer now. This only goes inward, so it
            // is at most as deep as the viewers are nested.
            int unmeasuredChanges = settling.UnmeasuredChangeCount;
            for (int i = 0; i < MaxSettlePasses; i++)
            {
                _isWaitingToSettle = false;
                SettleAutoBarsOnce();
                if (!_isWaitingToSettle)
                {
                    break;
                }
            }
            settling.UnmeasuredChangeCount = unmeasuredChanges;
        }
        else
        {
            WaitToSettle();
        }
    }

    // Whether that viewer is being tried without its bars and its answer depends on this one's size.
    private bool IsMeasuredBy(ScrollViewer settling) =>
        settling._isTryingWithoutBars && settling.innerPanel is { } panel &&
        Visual is { IsSizedFromChildren: true } visual && visual.CanChangeSizeOf(panel);

    // Changes of the content since it was measured. A viewer in it that moves its own bars puts this back, since that
    // is part of what is measured and not an edit to measure again.
    private int UnmeasuredChangeCount
    {
        get => ContentVersion - _measuredContentVersion;
        set => _measuredContentVersion = ContentVersion - value;
    }

    private void WaitToSettle()
    {
        if (_isWaitingToSettle || _settlePassCount >= MaxSettlePasses)
        {
            return;
        }
        _isWaitingToSettle = true;
        s_viewersToSettle ??= new List<ScrollViewer>();
        if (!s_viewersToSettle.Contains(this))
        {
            s_viewersToSettle.Add(this);
        }
    }

    private void SettleWithWaitingViewers()
    {
        System.Runtime.ExceptionServices.ExceptionDispatchInfo? firstException = null;
        WaitToSettle();
        List<ScrollViewer> viewers = s_viewersToSettle!;
        while (GetOutermostWaiting(viewers) is { } viewer)
        {
            viewer._isWaitingToSettle = false;
            viewer._settlePassCount++;
            try
            {
                viewer.SettleAutoBarsOnce();
            }
            catch (Exception exception)
            {
                // From an event handler. The other viewers still settle.
                firstException ??= System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception);
            }
        }
        for (int i = 0; i < viewers.Count; i++)
        {
            viewers[i]._settlePassCount = 0;
        }
        viewers.Clear();
        firstException?.Throw();
    }

    // An outer viewer can resize one inside it, so the inner one goes after it.
    private static ScrollViewer? GetOutermostWaiting(List<ScrollViewer> viewers)
    {
        ScrollViewer? outermost = null;
        int leastDepth = int.MaxValue;
        for (int i = 0; i < viewers.Count; i++)
        {
            if (viewers[i]._isWaitingToSettle)
            {
                int depth = viewers.Count == 1 ? 0 : viewers[i]._contentWatch?.GetDepth() ?? 0;
                if (depth < leastDepth)
                {
                    leastDepth = depth;
                    outermost = viewers[i];
                }
            }
        }
        return outermost;
    }

    private void SettleAutoBarsOnce()
    {
        ScrollViewer? outer = s_settlingViewer;
        s_settlingViewer = this;
        _isSettlingAutoBars = true;
        try
        {
            HideAutoBarsIfContentFits();
        }
        finally
        {
            _isSettlingAutoBars = false;
            s_settlingViewer = outer;
        }
    }

    // Both bars are hidden together, since each can be the only reason for the other. This lays out the content, so
    // it is skipped when nothing changed or when the content is too large to fit either way.
    private void HideAutoBarsIfContentFits()
    {
        // While SetScrollBarVisibility runs, the clip container does not match the bar yet; the update it is part of
        // settles at its end.
        if (_isSettingVerticalBarVisibility || _isSettingHorizontalBarVisibility ||
            innerPanel is not { } panel || clipContainer is not { } clip || !CanSettleAutoBars() ||
            !IsAnyAutoBarVisible() || _settledAutoBarInputs == GetAutoBarInputs(panel, clip))
        {
            return;
        }

        ScrollBar? vertical = verticalScrollBarVisibility == ScrollBarVisibility.Auto ? verticalScrollBar : null;
        ScrollBar? horizontal = horizontalScrollBarVisibility == ScrollBarVisibility.Auto ? horizontalScrollBar : null;
        bool hidesVertical = vertical?.IsVisible == true && !OverflowsWithoutBars(panel, clip, isVertical: true);
        bool hidesHorizontal = horizontal?.IsVisible == true && !OverflowsWithoutBars(panel, clip, isVertical: false);
        if (hidesVertical || hidesHorizontal)
        {
            // Nobody hears about a bar that is only hidden to measure, so it keeps the focus.
            vertical?.Visual.HoldVisibleChanged();
            horizontal?.Visual.HoldVisibleChanged();
            try
            {
                TryWithoutBars();
                RefreshHorizontalScrollBar();
                RefreshVerticalScrollBar();
                // A handler can edit the content while a bar is put back, after it was measured.
                _settledAutoBarInputs = GetAutoBarInputs(panel, clip) with { ContentVersion = _measuredContentVersion };
            }
            finally
            {
                try
                {
                    vertical?.Visual.ReleaseVisibleChanged();
                }
                finally
                {
                    horizontal?.Visual.ReleaseVisibleChanged();
                }
            }
        }
        else
        {
            _settledAutoBarInputs = GetAutoBarInputs(panel, clip);
        }

        void TryWithoutBars()
        {
            bool isDone = false;
            // Keeps the updates raised by these layouts from clamping the scroll position to a size being tried out.
            _isTryingWithoutBars = true;
            try
            {
                if (hidesVertical)
                {
                    vertical!.IsVisible = false;
                }
                if (hidesHorizontal)
                {
                    horizontal!.IsVisible = false;
                }
                SetScrollBarState();
                RecordClipWithoutAutoBars(clip);
                _measuredContentVersion = ContentVersion;

                ShowIfOverflowing(vertical, isVertical: true);
                if (ShowIfOverflowing(horizontal, isVertical: false))
                {
                    ShowIfOverflowing(vertical, isVertical: true);
                }
                isDone = true;
            }
            finally
            {
                try
                {
                    // An event handler threw partway, so nothing was decided.
                    if (!isDone)
                    {
                        if (hidesVertical)
                        {
                            vertical!.IsVisible = true;
                        }
                        if (hidesHorizontal)
                        {
                            horizontal!.IsVisible = true;
                        }
                        SetScrollBarState();
                    }
                }
                finally
                {
                    _isTryingWithoutBars = false;
                }
            }
        }

        bool ShowIfOverflowing(ScrollBar? scrollBar, bool isVertical)
        {
            if (scrollBar == null || scrollBar.IsVisible || !IsOverflowing(panel, clip, isVertical))
            {
                return false;
            }
            SetBarVisible(scrollBar, true);
            return true;
        }
    }

    // Whether the content is sure to overflow with every Auto bar hidden, found without a layout.
    private bool OverflowsWithoutBars(GraphicalUiElement panel, GraphicalUiElement clip, bool isVertical)
    {
        // Until the clip container has been seen without the bars at this size, it is only known to fit in the viewer.
        float clipWidth = Visual.AbsoluteWidth;
        float clipHeight = Visual.AbsoluteHeight;
        if (_clipWithoutAutoBars is { } seen && seen.ViewerWidth == clipWidth && seen.ViewerHeight == clipHeight)
        {
            clipWidth = seen.ClipWidth;
            clipHeight = seen.ClipHeight;
        }

        // Absorbs float error, so content that exactly fits is still tried.
        const float tolerance = .01f;
        float limit = (isVertical ? clipHeight : clipWidth) + tolerance;
        float crossGrowth = System.Math.Max(0, isVertical ? clipWidth - clip.AbsoluteWidth : clipHeight - clip.AbsoluteHeight);
        return GetLeastLength(panel, isVertical, limit, crossGrowth) > limit;
    }

    // A height (or width) this element keeps at least when the viewport grows by up to crossGrowth on the other axis.
    // 0 when its size follows the viewport in a way not worth working out. Children are only read until they pass the
    // limit, so a long list costs about one viewport of rows.
    private static float GetLeastLength(GraphicalUiElement element, bool isVertical, float limit, float crossGrowth)
    {
        if (!element.Visible || element.Rotation != 0)
        {
            return 0;
        }

        float length = isVertical ? element.AbsoluteHeight : element.AbsoluteWidth;
        global::Gum.DataTypes.DimensionUnitType units = isVertical ? element.HeightUnits : element.WidthUnits;
        if (IsIndependentOfViewport(units))
        {
            return length;
        }
        if (units != global::Gum.DataTypes.DimensionUnitType.RelativeToChildren)
        {
            return 0;
        }

        // The most this element can span on the other axis.
        global::Gum.DataTypes.DimensionUnitType crossUnits = isVertical ? element.WidthUnits : element.HeightUnits;
        if (crossUnits == global::Gum.DataTypes.DimensionUnitType.PercentageOfParent)
        {
            crossGrowth *= System.Math.Max(1, (isVertical ? element.Width : element.Height) / 100);
        }
        float crossLength = System.Math.Max(1, (isVertical ? element.AbsoluteWidth : element.AbsoluteHeight) + crossGrowth);

        if (element.RenderableComponent is IText text)
        {
            bool canRewrap = isVertical && !IsIndependentOfViewport(crossUnits) &&
                crossUnits != global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
            return canRewrap
                ? System.Math.Min(length, GetLeastWrappedHeight(text, limit - element.Height, element.AbsoluteWidth, crossLength) + element.Height)
                : length;
        }

        bool isStack = element.ChildrenLayout == (isVertical
            ? global::Gum.Managers.ChildrenLayout.TopToBottomStack
            : global::Gum.Managers.ChildrenLayout.LeftToRightStack);
        bool isWrappedInLines = element.WrapsChildren && element.StackSpacing >= 0 && element.ChildrenLayout == (isVertical
            ? global::Gum.Managers.ChildrenLayout.LeftToRightStack
            : global::Gum.Managers.ChildrenLayout.TopToBottomStack);
        isStack &= !element.WrapsChildren;
        float padding = isVertical ? element.Height : element.Width;
        float stacked = 0;
        float longest = 0;
        float area = 0;
        bool hasPrevious = false;
        // Overlapping children can take back what earlier ones added, so all of them are read then.
        bool canStopEarly = !isStack || element.StackSpacing >= 0;
        for (int i = 0; i < element.Children.Count; i++)
        {
            GraphicalUiElement child = element.Children[i];
            if (!child.Visible || child.IgnoredByParentSize || child.IgnoredByParentLayout)
            {
                continue;
            }
            float childLength = GetLeastLength(child, isVertical, limit, crossGrowth) + GetOffsetOutOfParent(child, isVertical, isStack);
            if (isStack)
            {
                stacked += childLength + (hasPrevious ? element.StackSpacing : 0);
                hasPrevious = true;
            }
            else
            {
                longest = System.Math.Max(longest, childLength);
                // Every line is as tall as its tallest child and no wider than the element, so the lines together
                // cover at least the area of the children.
                // A child moved back along its line overlaps the one before it and takes less.
                if (isWrappedInLines && childLength > 0 && (isVertical ? child.X : child.Y) >= 0 &&
                    IsIndependentOfViewport(isVertical ? child.WidthUnits : child.HeightUnits))
                {
                    area += childLength * System.Math.Min(crossLength, isVertical ? child.AbsoluteWidth : child.AbsoluteHeight);
                }
            }
            if (canStopEarly && System.Math.Max(System.Math.Max(stacked, longest), area / crossLength) + padding > limit)
            {
                break;
            }
        }
        // A maximum size can make the element smaller than its children.
        return System.Math.Min(length, System.Math.Max(System.Math.Max(stacked, longest), area / crossLength) + padding);
    }

    private static bool IsIndependentOfViewport(global::Gum.DataTypes.DimensionUnitType units) => units
        is global::Gum.DataTypes.DimensionUnitType.Absolute
        or global::Gum.DataTypes.DimensionUnitType.AbsoluteMultipliedByFontScale
        or global::Gum.DataTypes.DimensionUnitType.PercentageOfSourceFile
        or global::Gum.DataTypes.DimensionUnitType.ScreenPixel;

    // 0 or less: the part of the child its position puts before the parent's start, which the parent does not count.
    private static float GetOffsetOutOfParent(GraphicalUiElement child, bool isVertical, bool isStack)
    {
        float length = isVertical ? child.AbsoluteHeight : child.AbsoluteWidth;
        bool isCentered = isVertical ? child.YOrigin == VerticalAlignment.Center : child.XOrigin == HorizontalAlignment.Center;
        switch (isVertical ? child.YUnits : child.XUnits)
        {
            case global::Gum.Converters.GeneralUnitType.PixelsFromSmall:
                bool isAtStart = isVertical ? child.YOrigin == VerticalAlignment.Top : child.XOrigin == HorizontalAlignment.Left;
                float beforePosition = isAtStart ? 0 : isCentered ? length / 2 : length;
                return System.Math.Min(0, (isVertical ? child.Y : child.X) - beforePosition);
            case global::Gum.Converters.GeneralUnitType.PixelsFromMiddle when isCentered:
                return 0;
            default:
                return isStack ? 0 : -length;
        }
    }

    // The least height of a text wrapped at width, if it wrapped at widerWidth.
    private static float GetLeastWrappedHeight(IText text, float limit, float width, float widerWidth)
    {
        // Two wrapped lines in a row hold more than one full width together, so n lines stay at least n/3 lines
        // at the same width, and fewer in proportion to the added width. This spares a long text the wrapping below.
        float least = text is IWrappedText { HasSizeRun: false } ? text.WrappedTextHeight / 3 * width / widerWidth : 0;
        if (least > limit)
        {
            return least;
        }

        // Wrapping it and back is far less than laying out the viewer twice.
        float? wrapWidth = text.Width;
        try
        {
            text.Width = widerWidth;
            return text.WrappedTextHeight;
        }
        finally
        {
            text.Width = wrapWidth;
        }
    }

    private static bool IsOverflowing(GraphicalUiElement panel, GraphicalUiElement clip, bool isVertical) => isVertical
        ? panel.AbsoluteHeight > clip.AbsoluteHeight
        : panel.AbsoluteWidth > clip.AbsoluteWidth;

    // The clip container follows the bar even when a handler of its VisibleChanged throws.
    private void SetBarVisible(ScrollBar scrollBar, bool isVisible)
    {
        try
        {
            scrollBar.IsVisible = isVisible;
        }
        finally
        {
            SetScrollBarState();
        }
    }

    private void SetScrollBarState()
    {
        var isVerticalVisible = verticalScrollBar?.IsVisible == true;
        var isHorizontalVisible = horizontalScrollBar?.IsVisible == true;

        string state = 
            isVerticalVisible && isHorizontalVisible ? "BothScrollVisible"
            : isVerticalVisible ? "VerticalScrollVisible"
            : isHorizontalVisible ? "HorizontalScrollVisible"
            : "NoScrollBar";

        const string category = "ScrollBarVisibilityState";

        Visual.SetProperty(category, state);
    }

    private void RefreshHorizontalScrollBar()
    {
        if (_isTryingWithoutBars || horizontalScrollBar is not { } scrollBar || innerPanel is not { } panel || clipContainer is not { } clip)
        {
            return;
        }
        // Set the values here:
        SetHorizontalSrollBarValuesFromVisuals();
        // Record the inner panel width before (possibly) changing the
        // scroll bar width...
        var innerPanelWidth = panel.AbsoluteWidth;

        SetScrollBarVisibility(scrollBar, horizontalScrollBarVisibility, panel, clip, isVertical: false, ref _isSettingHorizontalBarVisibility);

        // now that we've set the visibility state, let's see if the width has changed
        var didWidthChange = panel.AbsoluteWidth != innerPanelWidth;
        if (didWidthChange)
        {
            // It changed, which can adjust the scroll bar width so let's adjust it again
            SetHorizontalSrollBarValuesFromVisuals();
        }

        void SetHorizontalSrollBarValuesFromVisuals()
        {
            scrollBar.Minimum = 0;
            _horizontalViewportMeasuredFrom = clip.AbsoluteWidth;
            scrollBar.ViewportSize = clip.AbsoluteWidth;

            var innerPanelWidth = panel.AbsoluteWidth;
            var clipContainerWidth = clip.AbsoluteWidth;
            var maxValue = innerPanelWidth - clipContainerWidth;

            maxValue = System.Math.Max(0, maxValue);

            scrollBar.Maximum = maxValue;
        }

        RefreshStaleBars();
    }

    public override void UpdateState()
    {
        var state = base.GetDesiredState();

        ApplyInteractionState(ScrollViewerCategoryName, ScrollViewerCategoryName + "State", state);
    }

    /// <inheritdoc/>
    public override void ApplyRuntimeProperties()
    {
        if (innerPanel != null)
        {
            if (verticalScrollBar != null)
            {
                innerPanel.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
                innerPanel.Y = -(float)verticalScrollBar.Value;
            }
            if (horizontalScrollBar != null)
            {
                innerPanel.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;
                innerPanel.X = -(float)horizontalScrollBar.Value;
            }
        }
        base.ApplyRuntimeProperties();
    }

    #endregion
}
