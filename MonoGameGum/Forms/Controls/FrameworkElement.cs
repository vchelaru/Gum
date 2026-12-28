using Gum.Wireframe;


using RenderingLibrary.Graphics;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using ToolsUtilities;
using System.Threading;
using Gum.DataTypes.Variables;




#if FRB
using Keys = Microsoft.Xna.Framework.Input.Keys;
using Microsoft.Xna.Framework.Input;
using static FlatRedBall.Input.Xbox360GamePad;
using FlatRedBall.Forms.GumExtensions;
using FlatRedBall.Forms.Input;
using FlatRedBall.Forms.Data;
using FlatRedBall.Gui;
using FlatRedBall.Input;
using FlatRedBall.Instructions;
using InteractiveGue = global::Gum.Wireframe.GraphicalUiElement;
using BindableGue = global::Gum.Wireframe.GraphicalUiElement;
using Buttons = FlatRedBall.Input.Xbox360GamePad.Button;
using GamepadButton = FlatRedBall.Input.Xbox360GamePad.Button;
// Duck-typed alias (same trick as GamepadButton/Buttons above) so gamepad-handling method
// bodies can be written once instead of duplicated per platform under #if FRB.
using GamePadForNavigation = FlatRedBall.Input.Xbox360GamePad;
using RepositionDirections = FlatRedBall.Math.Geometry.RepositionDirections;
namespace FlatRedBall.Forms.Controls;
#else
// Non-FRB branch. These Forms control files compile exactly once — into GumCommon
// (net8.0), which defines none of XNALIKE/RAYLIB/SOKOL/SKIA. Every runtime
// (MonoGame/KNI/FNA/Raylib/Sokol) compile-Removes them and consumes them from that
// GumCommon reference, so the former per-platform #elif branches were dead code and
// were removed; only FRB compiles these files separately and keeps its own branch above.
// The Forms abstraction lives in Gum.Input / Gum.Forms.Input.
using Gum.Input;
using Keys = Gum.Forms.Input.Keys;
using GamePadForNavigation = Gum.Input.IGamePad;
#endif


#if !FRB
using Gum.Forms.Data;
namespace Gum.Forms.Controls;
#endif

#region Enums

public enum TabDirection
{
    Up,
    Down
}

public enum TabbingFocusBehavior
{
    FocusableIfInputReceiver,
    SkipOnTab
}


public enum SizeMode
{
    Fixed,
    Auto
}

#if !FRB
/// <summary>
/// How gamepad D-pad/stick input navigates focus among a <see cref="FrameworkElement"/>'s
/// focusable descendants. See <see cref="FrameworkElement.GamepadNavigationMode"/>.
/// </summary>
public enum GamepadNavigationMode
{
    /// <summary>Index-based navigation (<see cref="FrameworkElement.HandleTab(TabDirection, FrameworkElement?, bool)"/>) — the default.</summary>
    TabOrder,
    /// <summary>On-screen-position-based navigation (<see cref="Gum.Forms.SpatialNavigationService"/>).</summary>
    Spatial
}
#endif

#endregion

#region Events

#if !FRB
public class KeyEventArgs : EventArgs
{
    public Keys Key { get; set; }
}
#endif

public delegate void KeyEventHandler(object? sender, KeyEventArgs e);

#endregion



/// <remarks>
/// The type annotation makes the trimmer keep the public properties and methods of every derived control.
/// Binding, behavior-driven property application, and <see cref="RegisterRuntimeProperty(string)"/>
/// all resolve properties by name through reflection, and an event binding does the same with a method.
/// </remarks>
[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicMethods)]
public class FrameworkElement : INotifyPropertyChanged, IBindingTarget, ILocalizedTextTarget
{
    #region Fields/Properties


#if FRB
    public static Cursor MainCursor => GuiManager.Cursor;

    public static FlatRedBall.Input.Keyboard MainKeyboard => FlatRedBall.Input.Keyboard.Main;

    public static List<Xbox360GamePad> GamePadsForUiControl => GuiManager.GamePadsForUiControl;
#else
    // The static members below are facades over the current GumContext (#6066): the context that adopted
    // the process statics uses the fields, every other service uses its own.
    // The process-wide slots (the first service adopts them), internal so a service can read its own.
    internal static ICursor _mainCursor = null!;

    public static ICursor MainCursor
    {
        get { GumContext? own = GumContext.Own; return own != null ? own.MainCursor! : _mainCursor; }
        set { GumContext? own = GumContext.Own; if (own != null) { own.MainCursor = value; } else { _mainCursor = value; } }
    }

    internal static IInputReceiverKeyboard _mainKeyboard = null!;

    public static IInputReceiverKeyboard MainKeyboard
    {
        get { GumContext? own = GumContext.Own; return own != null ? own.MainKeyboard! : _mainKeyboard; }
        set { GumContext? own = GumContext.Own; if (own != null) { own.MainKeyboard = value; } else { _mainKeyboard = value; } }
    }

#if !FRB
    public Cursors? CustomCursor { get; set; }
#endif

    static readonly List<IGamePad> _gamePadsForUiControl = new List<IGamePad>();

    public static List<IGamePad> GamePadsForUiControl => GumContext.Own?.GamePadsForUiControl ?? _gamePadsForUiControl;

#if !FRB

    static readonly List<IInputReceiverKeyboard> _keyboardsForUiControl = new ();

    public static List<IInputReceiverKeyboard> KeyboardsForUiControl => GumContext.Own?.KeyboardsForUiControl ?? _keyboardsForUiControl;

#endif

#endif

#if !FRB
    // March 15, 2025 - should these be a part of FrameworkElement?
    // Or instead should they be moved to GumService

    /// <summary>
    /// Container used to hold popups such as the ListBox which appears when clicking on a combo box.
    /// </summary>
    public static InteractiveGue PopupRoot
    {
        get { GumContext? own = GumContext.Own; return own != null ? own.PopupRoot! : _popupRoot; }
        set
        {
            MarkKeepsBindingsLive(PopupRoot, value);
            GumContext? own = GumContext.Own; if (own != null) { own.PopupRoot = value; } else { _popupRoot = value; }
        }
    }

    internal static InteractiveGue _popupRoot = null!;

    /// <summary>
    /// Container used to hold modal objects. If any object is added to this container, then all other
    /// UI does not receive events.
    /// </summary>
    public static InteractiveGue ModalRoot
    {
        get { GumContext? own = GumContext.Own; return own != null ? own.ModalRoot! : _modalRoot; }
        set
        {
            MarkKeepsBindingsLive(ModalRoot, value);
            GumContext? own = GumContext.Own; if (own != null) { own.ModalRoot = value; } else { _modalRoot = value; }
        }
    }

    internal static InteractiveGue _modalRoot = null!;

    // Popups and modals are shown, so bindings under them run; one closed by leaving them is not paused.
    private static void MarkKeepsBindingsLive(InteractiveGue? oldRoot, InteractiveGue? newRoot)
    {
        if (oldRoot != null && oldRoot != newRoot)
        {
            oldRoot.KeepsBindingsOfChildrenLive = false;
        }
        if (newRoot != null)
        {
            newRoot.KeepsBindingsOfChildrenLive = true;
        }
    }

    /// <summary>
    /// Additional popup/modal root pairs, beyond the global <see cref="PopupRoot"/>/<see cref="ModalRoot"/>,
    /// that should receive the same automatic z-order raising, canvas sizing, and modal-exclusivity
    /// handling that FormsUtilities.Update gives the global roots. A host that resolves custom roots via
    /// <see cref="GraphicalUiElement.ResolvePopupRoots"/> (for example, one root pair per camera/viewport)
    /// should register that pair here to opt into this behavior.
    /// Registering a pair here forces its size to the full canvas every frame (matching the global roots),
    /// which is undesirable for a root that should instead track a specific camera/viewport. A host with
    /// that requirement should not register the pair here, and should instead manage its root's z-order
    /// and sizing itself while still adding its content to the list of roots passed into Update.
    /// Content under a registered root keeps its bindings running, as under the global roots.
    /// </summary>
    public static List<(InteractiveGue popupRoot, InteractiveGue modalRoot)> AdditionalPopupRootPairs { get; } = new();

    // Checked while an element changes parent, so content moved into a registered root stays live (#8585). The
    // list is public, so it is searched rather than marked on registration.
    internal static bool IsAdditionalPopupOrModalRoot(GraphicalUiElement element)
    {
        List<(InteractiveGue popupRoot, InteractiveGue modalRoot)> pairs = AdditionalPopupRootPairs;
        for (int i = 0; i < pairs.Count; i++)
        {
            if (pairs[i].popupRoot == element || pairs[i].modalRoot == element)
            {
                return true;
            }
        }
        return false;
    }

#endif

    protected bool isFocused;
    protected double timeFocused;

    /// <summary>
    /// Whether this element can take focus while <see cref="IsEnabled"/> is false. Defaults to false.
    /// When true, setting <see cref="IsFocused"/> from code, tab order, and gamepad and keyboard
    /// spatial navigation all include this element, and it shows its DisabledFocused state. It still
    /// ignores confirm and other input, and a disabled parent container still keeps it out of
    /// navigation.
    /// </summary>
    public bool AllowFocusWhenDisabled { get; set; }

    /// <summary>
    /// Whether this element has input focus. If true, the element shows its focused
    /// state and receives input from keyboards and gamepads.
    /// </summary>
    public virtual bool IsFocused
    {
        get { return isFocused; }
        set
        {
            // A control that is not visible, itself or through an ancestor, refuses focus (#6956).
            if (value && !isFocused && Visual?.AbsoluteVisible == false)
            {
                return;
            }

            if (value != isFocused)
            {
                isFocused = value && (IsEnabled || AllowFocusWhenDisabled);

#if !FRB
                if (isFocused) { WatchVisibilityWhileFocused(); } else { StopWatchingVisibility(); }
#endif

                if (isFocused && this is IInputReceiver inputReceiver)
                {
                    InteractiveGue.CurrentInputReceiver = inputReceiver;
                }

                UpdateState();

                PushValueToViewModel();

                if (isFocused)
                {
                    timeFocused = InteractiveGue.CurrentGameTime;
                    GotFocus?.Invoke(this, EventArgs.Empty);
#if !FRB
                    ScrollAncestorViewersToShowThis();
#endif
                }
                else
                {
                    LostFocus?.Invoke(this, EventArgs.Empty);

                    if (this is IInputReceiver inputReceiver2 && InteractiveGue.CurrentInputReceiver == inputReceiver2)
                    {
                        InteractiveGue.CurrentInputReceiver = null;
                    }
                }
            }
            // this resolves possible stale states:
            else
            {
                if (isFocused && this is IInputReceiver inputReceiver)
                {
                    InteractiveGue.CurrentInputReceiver = inputReceiver;
                }
            }

        }
    }

#if !FRB
    // Focus moved by gamepad, keyboard, tab or code scrolls each ScrollViewer holding this element,
    // innermost first. Focus the mouse itself caused does not: while the cursor is pushing, holding or
    // clicking, an element the cursor is over (this one, or related to it by its visuals) is already
    // under the cursor. Code or Tab focusing some other element during a click still scrolls (#6939).
    void ScrollAncestorViewersToShowThis()
    {
        // A render-only host has no cursor (#5406), so nothing is mouse-caused.
        ICursor? cursor = MainCursor;
        if (cursor != null && (cursor.PrimaryPush || cursor.PrimaryDown || cursor.PrimaryClick) && IsCursorOverThisOrRelated(cursor))
        {
            return;
        }

        for (GraphicalUiElement? current = Visual.Parent; current != null; current = current.Parent)
        {
            if (current is InteractiveGue { FormsControlAsObject: ScrollViewer viewer } && viewer != this)
            {
                viewer.ScrollDescendantIntoView(Visual);
            }
        }
    }

    bool IsCursorOverThisOrRelated(ICursor cursor)
    {
        GraphicalUiElement? target = cursor.WindowPushed ?? cursor.VisualOver;
        if (target == null)
        {
            return false;
        }
        for (GraphicalUiElement? current = target; current != null; current = current.Parent)
        {
            if (current == Visual) return true;
        }
        for (GraphicalUiElement? current = Visual; current != null; current = current.Parent)
        {
            if (current == target) return true;
        }
        return false;
    }
#endif

#if !FRB
    // A focused control that becomes hidden, itself or through any ancestor, loses focus like one removed
    // from a root (#6934). Event based: while focused, the Visual and each ancestor are listened to for
    // visibility and parent changes, so nothing runs per frame.
    List<GraphicalUiElement>? _visibilityWatched;

    // A method group converts to a new delegate at every use, and focus is gained and lost often
    // (a ComboBox focuses its drop-down on every open); created once, on first use (#7870).
    EventHandler? _focusedVisibilityChangedHandler;
    EventHandler<GraphicalUiElement.ParentChangedEventArgs>? _focusedParentChangedHandler;

    void WatchVisibilityWhileFocused()
    {
        StopWatchingVisibility();
        _visibilityWatched ??= new List<GraphicalUiElement>();
        EventHandler visibilityChanged = _focusedVisibilityChangedHandler ??= HandleFocusedVisibilityChanged;
        EventHandler<GraphicalUiElement.ParentChangedEventArgs> parentChanged =
            _focusedParentChangedHandler ??= HandleFocusedParentChanged;
        GraphicalUiElement? current = Visual;
        while (current != null)
        {
            current.VisibleChanged += visibilityChanged;
            current.ParentChanged += parentChanged;
            _visibilityWatched.Add(current);
            current = current.Parent;
        }
    }

    void StopWatchingVisibility()
    {
        if (_visibilityWatched == null) return;
        for (int i = 0; i < _visibilityWatched.Count; i++)
        {
            _visibilityWatched[i].VisibleChanged -= _focusedVisibilityChangedHandler;
            _visibilityWatched[i].ParentChanged -= _focusedParentChangedHandler;
        }
        _visibilityWatched.Clear();
        _detachedWhileFocused = null;
    }

    void HandleFocusedVisibilityChanged(object? sender, EventArgs args)
    {
        if (isFocused && !IsPlacingPopupAgain && Visual?.AbsoluteVisible == false)
        {
            IsFocused = false;
        }
    }

    void HandleFocusedParentChanged(object? sender, GraphicalUiElement.ParentChangedEventArgs args)
    {
        if (!isFocused || IsPlacingPopupAgain) return;
        if (Visual?.AbsoluteVisible == false)
        {
            IsFocused = false;
        }
        else
        {
            // Moved to another parent: the ancestors to listen to changed.
            WatchVisibilityWhileFocused();
            if (args.NewValue == null)
            {
                _detachedWhileFocused = sender as GraphicalUiElement;
            }
        }
    }

    // The Visual or ancestor that lost its parent while this had focus. Null once it has a parent again.
    GraphicalUiElement? _detachedWhileFocused;

    // Clears the focus of a control removed from its parent. Checked at the next update instead of at the removal,
    // because a control moved to another parent (a Grid rebuilding its cells) has none for a moment.
    internal void LoseFocusIfDetached(IEnumerable<GraphicalUiElement>? roots)
    {
        if (_detachedWhileFocused is { Parent: null, Managers: null } detached && roots?.Contains(detached) != true)
        {
            IsFocused = false;
        }
    }
#endif

    [Obsolete] 
    protected Dictionary<string, string> vmPropsToUiProps = null!;

    internal PropertyRegistry PropertyRegistry { get; }

    /// <summary>
    /// The object this control's bindings read from and write to, stored on its
    /// <see cref="Visual"/>. Children inherit it unless they are given their own. Leaving the root,
    /// by any path, keeps it but pauses this control's bindings and its children's until the control
    /// rejoins the root.
    /// </summary>
    public object? BindingContext
    {
        get => Visual?.BindingContext;
        [RequiresUnreferencedCode(
            "Assigning a new BindingContext re-resolves every existing binding's VM member by name on " +
            "the new context's type. Those members may be removed under PublishTrimmed if nothing else " +
            "in the app references them.")]
        [UnconditionalSuppressMessage("Trimming", "IL2112",
            Justification = "The DynamicallyAccessedMembers annotation on FrameworkElement preserves " +
                "this setter without calling it. The trim risk is surfaced at the caller instead.")]
        set
        {
            if (Visual != null)
            {
                Visual.BindingContext = value;
            }
        }
    }

    /// <summary>
    /// Drops this control's own <see cref="BindingContext"/>, null included, so it inherits its parent's
    /// context again, as WPF's <c>ClearValue(DataContextProperty)</c> does. Assigning null instead means no
    /// context. A binding of BindingContext is left alone; <see cref="ClearBinding"/> removes it.
    /// </summary>
    [RequiresUnreferencedCode(
        "Inheriting the parent's BindingContext re-resolves every existing binding's VM member by name on " +
        "that context's type. Those members may be removed under PublishTrimmed if nothing else in the " +
        "app references them.")]
    public void ClearBindingContext()
    {
#if FRB
        // FRB's visual treats a null BindingContext as inheriting.
        if (Visual != null)
        {
            Visual.BindingContext = null;
        }
#else
        Visual?.ClearBindingContext();
#endif
    }

    public event EventHandler<BindingContextChangedEventArgs>? BindingContextChanged;
    internal event EventHandler<BindingContextChangedEventArgs>? InheritedBindingContextChanged;

    event EventHandler<BindingContextChangedEventArgs>? IBindingTarget.InheritedBindingContextChanged
    {
        add => InheritedBindingContextChanged += value;
        remove => InheritedBindingContextChanged -= value;
    }

    BindingMode IBindingTarget.DefaultBindingMode => BindingMode.TwoWay;

#if FRB
    object? IBindingTarget.InheritedBindingContext => BindingContext;

    bool IBindingTarget.AreBindingsPaused => false;

    // FRB's visual has no own-context flag, so a cleared binding sets null, which inherits there.
    bool IBindingTarget.HasLocalBindingContext => false;

    void IBindingTarget.ClearBindingContext() => ClearBindingContext();

    void IBindingTarget.SetIsBindingContextBound(bool isBound) { }
#else
    object? IBindingTarget.InheritedBindingContext => ((IBindingTarget?)Visual)?.InheritedBindingContext;

    bool IBindingTarget.HasLocalBindingContext => Visual?.HasLocalBindingContext == true;

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Called by ClearBinding on a BindingContext binding, whose trim risk was surfaced at its SetBinding call.")]
    void IBindingTarget.ClearBindingContext() => ClearBindingContext();

    // GraphicalUiElement.SetBindingsPaused pauses this control's bindings along with its Visual's.
    bool IBindingTarget.AreBindingsPaused => Visual?.AreBindingsPaused == true;

    // Whether PropertyRegistry is paused, which can differ from the Visual's state only while the Visual is replaced.
    bool _isPropertyRegistryPaused;

    /// <summary>
    /// Pauses or resumes this control's bindings to match its Visual. Called by GraphicalUiElement.SetBindingsPaused
    /// and when the Visual is replaced.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Resuming re-resolves bindings the app already set up; their trim risk was surfaced at " +
            "SetBinding or BindingContext.")]
    internal void SyncBindingsPausedToVisual()
    {
        bool isPaused = Visual?.AreBindingsPaused == true;
        if (isPaused != _isPropertyRegistryPaused)
        {
            _isPropertyRegistryPaused = isPaused;
            PropertyRegistry.SetPaused(isPaused);
        }
    }

    // Kept here as well as on the Visual so a replacement Visual is bound too.
    bool _isBindingContextBound;

    void IBindingTarget.SetIsBindingContextBound(bool isBound)
    {
        _isBindingContextBound = isBound;
        ((IBindingTarget?)Visual)?.SetIsBindingContextBound(isBound);
    }
#endif

    /// <summary>
    /// The height in pixels. This is a calculated value considering HeightUnits and Height.
    /// </summary>
    public float ActualHeight => Visual.AbsoluteHeight;
    /// <summary>
    /// The width in pixels. This is a calculated value considering WidthUnits and Width;
    /// </summary>
    public float ActualWidth => Visual.AbsoluteWidth;

    /// <summary>
    /// Returns the left of this element in absolute (screen) coordinates
    /// </summary>
    public float AbsoluteLeft => Visual.AbsoluteLeft;
    /// <summary>
    /// Returns the top of this element in absolute (screen) coordinates
    /// </summary>
    public float AbsoluteTop => Visual.AbsoluteTop;


#if FRB
    /// <summary>
    /// The X position of the left side of the element in pixels.
    /// </summary>
    [Obsolete("Use AbsoluteLeft")]
    public float ActualX => Visual.GetLeft();

    /// <summary>
    /// The Y position of the top of the element in pixels (positive Y is down).
    /// </summary>
    [Obsolete("Use AbsoluteTop")]
    public float ActualY => Visual.GetTop();
#endif

    public float X
    {
        get => Visual.X; 
        set => Visual.X = value;
    }

    public global::Gum.Converters.GeneralUnitType XUnits
    {
        get => Visual.XUnits;
        set => Visual.XUnits = value;
    }

    public float Y
    {
        get => Visual.Y;
        set => Visual.Y = value;
    }

    public global::Gum.Converters.GeneralUnitType YUnits
    {
        get => Visual.YUnits;
        set => Visual.YUnits = value;
    }

    public HorizontalAlignment XOrigin
    {
        get => Visual.XOrigin;
        set => Visual.XOrigin = value;
    }

    public VerticalAlignment YOrigin
    {
        get => Visual.YOrigin;
        set => Visual.YOrigin = value;
    }


    public float Height
    {
        get => Visual.Height;
        set
        {
#if FULL_DIAGNOSTICS
            if (float.IsNaN(value))
            {
                throw new Exception("NaN value not supported for FrameworkElement Height");
            }
            if (float.IsPositiveInfinity(value) || float.IsNegativeInfinity(value))
            {
                throw new Exception();
            }
#endif
            Visual.Height = value;
        }
    }
    public global::Gum.DataTypes.DimensionUnitType HeightUnits
    {
        get => Visual.HeightUnits;
        set => Visual.HeightUnits = value;
    }

    public float? MinHeight
    {
        get => Visual.MinHeight;
        set => Visual.MinHeight = value;
    }

    public float? MaxHeight
    {
        get => Visual.MaxHeight;
        set => Visual.MaxHeight = value;
    }

    public float Width
    {
        get => Visual.Width;
        set
        {
#if FULL_DIAGNOSTICS
            if (float.IsNaN(value))
            {
                throw new Exception("NaN value not supported for FrameworkElement Width");
            }
            if (float.IsPositiveInfinity(value) || float.IsNegativeInfinity(value))
            {
                throw new Exception();
            }
            if (Visual == null)
            {
                throw new NullReferenceException($"Cannot set Width because Visual hasn't yet been set on this {GetType()}");
            }
#endif
            Visual.Width = value;
        }
    }

    public global::Gum.DataTypes.DimensionUnitType WidthUnits
    {
        get => Visual.WidthUnits;
        set => Visual.WidthUnits = value;
    }

    public float? MinWidth
    {
        get => Visual.MinWidth;
        set => Visual.MinWidth = value;
    }

    public float? MaxWidth
    {
        get => Visual.MaxWidth;
        set => Visual.MaxWidth = value;
    }

    /// <inheritdoc cref="Gum.Wireframe.GraphicalUiElement.Anchor(Gum.Wireframe.Anchor)" />
    public void Anchor(Anchor anchor) => Visual.Anchor(anchor);
    public void Dock(Dock dock) => Visual.Dock(dock);

    /// <summary>
    /// Tells the variable references that read a Forms-only property of this control (<c>Text = Slider.Minimum</c>) that a
    /// declared setter just changed it, so they re-evaluate like they do for a visual property (#8029). Call it once from
    /// the setter, after the value is final. Nothing is read or boxed unless a reference reads the property.
    /// </summary>
    /// <param name="propertyName">The property, filled in by the compiler with the calling setter.</param>
    protected void ReportFormsPropertyChanged([CallerMemberName] string propertyName = "")
    {
#if !FRB
        Visual?.ReportFormsPropertyChanged(propertyName);
#endif
    }

    bool isEnabled = true;
    /// <summary>
    /// Whether the element is enabled or not. When disabled, the element does
    /// not respond to user input, and displays a disabled state.
    /// </summary>

    public virtual bool IsEnabled
    {
        get => isEnabled;
        set
        {
            if (isEnabled != value)
            {
                if (value == false && IsFocused)
                {
                    // If we disabled this, then unfocus it, and select next tab
                    //this.HandleTab(TabDirection.Down, this);
                    // Update 10/2/2020
                    // Actually this is causing
                    // some annoying behavior. If
                    // a button is used to buy items
                    // which can be bought multiple times,
                    // the button may become disabled after
                    // the user has no more money, automatically
                    // focusing on the next button which may result
                    // in unintended actions.
                }
                isEnabled = value;
                Visual.IsEnabled = value;

                UpdateState();
                ReportFormsPropertyChanged();
            }
        }
    }

    public bool IsVisible
    {
        get { return Visual.Visible; }
        set { Visual.Visible = value; }
    }

    public string? Name
    {
        get { return Visual.Name; }
        set { Visual.Name = value; }
    }

    private object? _toolTip;
    /// <summary>
    /// The tooltip content to display when the cursor hovers this element. Mirrors WPF's
    /// <c>FrameworkElement.ToolTip</c>. In v1 only <see cref="string"/> content is supported;
    /// other types throw <see cref="NotSupportedException"/>. Setting a non-null value materializes
    /// a <see cref="Tooltip"/> instance (using <see cref="DefaultFormsTemplates"/>) and registers it
    /// with <see cref="ToolTipService"/>. Setting to null removes the tooltip.
    /// </summary>
    /// <exception cref="NotSupportedException">Thrown when a non-null, non-string value is assigned.</exception>
    public object? ToolTip
    {
        get => _toolTip;
        set
        {
            Tooltip? tooltip = ToolTipService.ToTooltip(value, memberName: "FrameworkElement.ToolTip");

            object? previous = _toolTip;
            _toolTip = value;
            ToolTipService.RegisterTooltip(this, tooltip);
            if (!Equals(previous, value))
            {
                ReportFormsPropertyChanged();
            }
        }
    }

    /// <summary>
    /// Raised just before the tooltip associated with this element opens. WPF parity with
    /// <c>FrameworkElement.ToolTipOpening</c>.
    /// </summary>
    public event EventHandler? ToolTipOpening;

    /// <summary>
    /// Raised just before the tooltip associated with this element closes. WPF parity with
    /// <c>FrameworkElement.ToolTipClosing</c>.
    /// </summary>
    public event EventHandler? ToolTipClosing;

    internal void RaiseToolTipOpening() => ToolTipOpening?.Invoke(this, EventArgs.Empty);
    internal void RaiseToolTipClosing() => ToolTipClosing?.Invoke(this, EventArgs.Empty);

    public FrameworkElement? ParentFrameworkElement
    {
        get
        {
            var parent = this.Visual.Parent;

            while (parent is InteractiveGue parentGue)
            {
                var parentForms = parentGue.FormsControlAsObject as FrameworkElement;

                if (parentForms != null)
                {
                    return parentForms;
                }
                else
                {
                    parent = parent.Parent;
                }
            }

            return null;
        }
    }

    InteractiveGue? visual;
    /// <summary>
    /// The Gum visual which renders and receives input for this control. Every working control has one;
    /// it is assigned to null only when the control is being detached from its visual.
    /// </summary>
    [AllowNull]
    public InteractiveGue Visual
    {
        get => visual!;
        set
        {
#if FULL_DIAGNOSTICS
            // allow the visual to be un-assigned if it was assigned before, like if a forms control is getting removed.
            if (value == null && visual == null)
            {
                throw new ArgumentNullException("Visual cannot be assigned to null");
            }
#endif
            InteractiveGue? oldVisual = visual;
            if (visual != value)
            {
#if FULL_DIAGNOSTICS
                if (value?.FormsControlAsObject != null)
                {
                    var message =
                        $"Cannot set the {this.GetType().Name}'s Visual to {value.Name} because the assigned Visual is already the Visual for another framework element of type {value.FormsControlAsObject}";
                    throw new InvalidOperationException(message);
                }

#endif


                if (visual != null)
                {
                    // unsubscribe:
                    visual.BindingContextChanged -= OnVisualBindingContextChanged;
                    visual.InheritedBindingContextChanged -= OnVisualInheritedBindingContextChanged;
                    visual.EnabledChange -= HandleEnabledChanged;
                    visual.ParentChanged -= HandleParentChanged;
#if !FRB
                    visual.RollOnIncludingChildren -= HandleRollOnIncludingChildren;
                    visual.RollOffIncludingChildren -= HandleRollOffIncludingChildren;
                    StopWatchingVisibility();
                    ((IBindingTarget)visual).SetIsBindingContextBound(false);
#endif
                    ReactToVisualRemoved();

                    // The detached Visual no longer belongs to this control, so it can be assigned again later.
                    if (ReferenceEquals(visual.FormsControlAsObject, this))
                    {
                        visual.FormsControlAsObject = null;
                    }
                }


                visual = value;

#if !FRB
                // The mode is stored on the visual, so carry it to a replacement that sets none.
                if (oldVisual?.GamepadNavigationMode != null && visual != null && visual.GamepadNavigationMode == null)
                {
                    visual.GamepadNavigationMode = oldVisual.GamepadNavigationMode;
                }
#endif

                if (visual != null)
                {

                    if(visual is InteractiveGue newVisualInteractiveGue)
                    {
                        newVisualInteractiveGue.FormsControlAsObject = this;
                    }

                    // Before the handlers below subscribe, so the carry is not seen as a context change.
                    if (oldVisual != null)
                    {
                        CarryExplicitBindingContext(oldVisual, visual);
                    }
#if !FRB
                    ((IBindingTarget)visual).SetIsBindingContextBound(_isBindingContextBound);
#endif

                    visual.BindingContextChanged += OnVisualBindingContextChanged;
                    visual.InheritedBindingContextChanged += OnVisualInheritedBindingContextChanged;
                    visual.EnabledChange += HandleEnabledChanged;
                    visual.ParentChanged += HandleParentChanged;
#if !FRB
                    // The cursor can enter or leave this control through an interactive child (a slider's
                    // thumb, a list box's item), which the visual's own RollOn and RollOff never see.
                    // Only controls with states subscribe: under VisualOverBehavior.OnlyIfEventsAreNotNull
                    // a subscriber becomes a hit target, and a stateless panel must not start taking clicks.
                    if (HasInteractionStates)
                    {
                        visual.RollOnIncludingChildren += HandleRollOnIncludingChildren;
                        visual.RollOffIncludingChildren += HandleRollOffIncludingChildren;
                    }
                    if (isFocused) { WatchVisibilityWhileFocused(); }
#endif

                    // A disabled control stays disabled when its visual is replaced. Only disable
                    // here: an enabled control must not override a visual authored as disabled.
                    if (!isEnabled)
                    {
                        visual.IsEnabled = false;
                    }
                }

#if !FRB
                // The bindings follow where the new Visual sits: paused if it is out of the root tree, live otherwise.
                SyncBindingsPausedToVisual();
#endif

                if (oldVisual?.BindingContext != value?.BindingContext)
                {
                    OnVisualBindingContextChanged(this, new()
                    {
                        OldBindingContext = oldVisual?.BindingContext,
                        NewBindingContext = value?.BindingContext
                    });
                }

                // Overrides look up named children on the new visual, so there is nothing to react
                // to when the visual is only being detached. ReactToVisualRemoved already ran above.
                if (visual != null)
                {
                    ReactToVisualChanged();

                    // The new Visual's authored values (such as text) now sit under bound properties,
                    // so show the view model's values instead.
                    PropertyRegistry.RefreshTargets();
                }
            }

        }
    }


    /// <summary>
    /// The BindingContext is stored on the Visual, so a replacement Visual starts without the control's
    /// context and every SetBinding would detach. A context assigned on the old Visual, null included, is
    /// copied to the new one. A context the old Visual only inherited from its parent is not: the new
    /// Visual picks that up when it is parented.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Re-applies the context the control already had, so the trim risk was surfaced " +
            "where that BindingContext or SetBinding was originally assigned.")]
    private static void CarryExplicitBindingContext(InteractiveGue oldVisual, InteractiveGue newVisual)
    {
        object? context = oldVisual.BindingContext;
#if FRB
        object? inheritedContext = oldVisual.EffectiveParentGue?.BindingContext;

        if (context != null && context != inheritedContext && newVisual.BindingContext != context)
        {
            newVisual.BindingContext = context;
        }
#else
        if (oldVisual.HasLocalBindingContext &&
            (!newVisual.HasLocalBindingContext || newVisual.BindingContext != context))
        {
            newVisual.BindingContext = context;
        }
#endif
    }

    private void OnVisualBindingContextChanged(object? sender, BindingContextChangedEventArgs args)
    {
        _isRelayingBindingContextChange = true;
        try
        {
            BindingContextChanged?.Invoke(sender, args);
        }
        finally
        {
            _isRelayingBindingContextChange = false;
        }
        OnBindingContextRelayed();
        OnPropertyChanged(nameof(BindingContext));
        OnBindingContextChanged(sender, args);
    }

    internal void OnVisualInheritedBindingContextChanged(object? sender, BindingContextChangedEventArgs args) =>
        InheritedBindingContextChanged?.Invoke(sender, args);

    /// <summary>
    /// Contains the default association between Forms Controls and Gum Runtime Types. 
    /// This dictionary enabled forms controls (like TextBox) to automatically create their own visuals.
    /// The key in the dictionary is the type of Forms control.
    /// </summary>
    /// <remarks>
    /// This dictionary simplifies working with FlatRedBall.Forms in code. It allows one piece of code 
    /// (which may be generated by Glue) to associate the Forms controls with a Gum runtime type. Once 
    /// this association is made, controls can be created without specifying a gum runtime. For example:
    /// var button = new Button();
    /// button.AddToRoot();
    /// button.Click += HandleButtonClick;
    /// 
    /// Note that this association is used when instantiating a new Forms type in code, but it is not used when instantiating
    /// a new Gum runtime type - the Gum runtime must instantiate and associate its Forms object in its own code.
    /// </remarks>
    /// <example>
    /// FrameworkElement.DefaultFormsComponents[typeof(FlatRedBall.Forms.Controls.Button)] = 
    ///     typeof(ProjectName.GumRuntimes.LargeMenuButtonRuntime);
    /// </example>
    [Obsolete("Use DefaultFormsTemplates")]
    public static Dictionary<Type, Type> DefaultFormsComponents { get; private set; } = new Dictionary<Type, Type>();

    /// <summary>
    /// Contains the default association from a Forms type (such as Button) to the visual template used
    /// for that particular forms type (such as the V2 button style, or a Component loaded from the Gum tool).
    /// This may contain standard Gum types such as Gum.Forms.Controls, as well as derived types, such as
    /// forms types created from components in generated code.
    /// </summary>
#if FRB
    public static Dictionary<Type, VisualTemplate> DefaultFormsTemplates { get; private set; } = new Dictionary<Type, VisualTemplate>();
#else
    public static Dictionary<Type, VisualTemplate> DefaultFormsTemplates => GumContext.Own?.DefaultFormsTemplates ?? _defaultFormsTemplates;

    static readonly Dictionary<Type, VisualTemplate> _defaultFormsTemplates = new Dictionary<Type, VisualTemplate>();

    /// <summary>
    /// The visual template (and obsolete component type) registered for each control type that
    /// <see cref="GetGraphicalUiElementForFrameworkElement"/> looked up while a log was active. A caller that
    /// keeps what it built asks <see cref="StillResolvesTheSame"/> before reusing it, so a template registered or
    /// swapped for any control the build created (not only the ones the caller knows about) is noticed (#7864).
    /// </summary>
    internal sealed class TemplateLookupLog
    {
        private readonly List<Type> _types = new List<Type>();
        private readonly List<VisualTemplate?> _templates = new List<VisualTemplate?>();
        private readonly List<Type?> _components = new List<Type?>();

        // Keeps the first template seen for a type: a row built later in the same popup's life cannot hide that an
        // earlier one was built from a template that has since been replaced.
        internal void Record(Type type)
        {
            if (_types.Contains(type))
            {
                return;
            }
            DefaultFormsTemplates.TryGetValue(type, out VisualTemplate? template);
#pragma warning disable CS0618 // The obsolete registry still decides which visual a type gets.
            DefaultFormsComponents.TryGetValue(type, out Type? component);
#pragma warning restore CS0618
            _types.Add(type);
            _templates.Add(template);
            _components.Add(component);
        }

        // True when every recorded type resolves to the same registration now. Allocates nothing.
        internal bool StillResolvesTheSame()
        {
            for (int i = 0; i < _types.Count; i++)
            {
                DefaultFormsTemplates.TryGetValue(_types[i], out VisualTemplate? template);
#pragma warning disable CS0618
                DefaultFormsComponents.TryGetValue(_types[i], out Type? component);
#pragma warning restore CS0618
                if (!ReferenceEquals(template, _templates[i]) || component != _components[i])
                {
                    return false;
                }
            }
            return true;
        }
    }

    // The log that records the lookups made now, or null when nothing is recording.
    internal static TemplateLookupLog? ActiveTemplateLookupLog;

    /// <summary>
    /// Which objects the active <c>Styling</c> is made of (the style and the Colors, NineSlice, Icons, Text and
    /// sprite sheet it holds), by reference. The default visuals read them when they are built, so a caller that
    /// keeps what it built compares this before reusing it (#7864). Values changed in place are not seen.
    /// </summary>
    internal readonly struct StyleIdentity : IEquatable<StyleIdentity>
    {
        private readonly object? _style;
        private readonly object? _colors;
        private readonly object? _nineSlice;
        private readonly object? _icons;
        private readonly object? _text;
        private readonly object? _spriteSheet;

        internal StyleIdentity(object? style, object? colors, object? nineSlice, object? icons, object? text, object? spriteSheet)
        {
            _style = style;
            _colors = colors;
            _nineSlice = nineSlice;
            _icons = icons;
            _text = text;
            _spriteSheet = spriteSheet;
        }

        public bool Equals(StyleIdentity other) =>
            ReferenceEquals(_style, other._style) && ReferenceEquals(_colors, other._colors)
            && ReferenceEquals(_nineSlice, other._nineSlice) && ReferenceEquals(_icons, other._icons)
            && ReferenceEquals(_text, other._text) && ReferenceEquals(_spriteSheet, other._spriteSheet);

        public override bool Equals(object? obj) => obj is StyleIdentity other && Equals(other);

        public override int GetHashCode() => _style?.GetHashCode() ?? 0;
    }

    // Set by Styling, which lives in the platform assemblies. Stays null, and every identity equal, in a host that
    // never touches Styling.
    internal static Func<StyleIdentity>? ReadActiveStyleIdentity;

    internal static StyleIdentity GetActiveStyleIdentity() => ReadActiveStyleIdentity?.Invoke() ?? default;
#endif

    protected static InteractiveGue? GetGraphicalUiElementFor(FrameworkElement element)
    {
        var type = element.GetType();
        return GetGraphicalUiElementForFrameworkElement(type);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "Only the obsolete DefaultFormsComponents branch reflects, and its value type " +
            "is caller-supplied so Gum cannot preserve it. Callers should use DefaultFormsTemplates, " +
            "which constructs content without reflection.")]
    public static InteractiveGue? GetGraphicalUiElementForFrameworkElement(Type type)
    {
#if !FRB
        ActiveTemplateLookupLog?.Record(type);
#endif
        if (DefaultFormsTemplates.ContainsKey(type))
        {
            return DefaultFormsTemplates[type].CreateContent(null, createFormsInternally:false) as InteractiveGue;
        }
#pragma warning disable CS0618 // We need this in place to support existing code which uses DefaultFormsComponents
        else if (DefaultFormsComponents.ContainsKey(type))
        {
            var gumType = DefaultFormsComponents[type];
            // The bool/bool constructor is required to match the FlatRedBall.Forms functionality
            // of being able to be Gum-first or forms-first. The 2nd bool in particular tells the runtime
            // whether to create a forms object. Yes, this is less convenient for the user who is manually
            // creating runtimes, but it's worth it for the standard behavior of the user creating instances
            // of Gum objects, and to be able to create Forms objects in Gum tool
            var boolBoolConstructor = gumType.GetConstructor(new[] { typeof(bool), typeof(bool) });
            if(boolBoolConstructor != null)
            {
                return boolBoolConstructor.Invoke(new object[] { true, false }) as InteractiveGue;
            }
            else
            {
                throw new Exception($"The Runtime type {gumType} needs to have a two-argument constructor, both bools, where" +
                    " the second argument controls whether the object should internally create a Forms instance.");
            }

        }
#pragma warning restore CS0618 // Type or member is obsolete
        else
        {
            var baseType = type.BaseType;
            if (baseType == null || baseType == typeof(object) || baseType == typeof(FrameworkElement))
            {
                //var message =
                //    $"Could not find default Gum Component for {type}. You can solve this by adding a Gum type for {type} to " +
                //    $"{nameof(FrameworkElement)}.{nameof(DefaultFormsTemplates)}, or constructing the Gum object itself.";

                //throw new Exception(message);
                return null;
            }
            else
            {
                return GetGraphicalUiElementForFrameworkElement(baseType);
            }
        }
    }

    public TabbingFocusBehavior GamepadTabbingFocusBehavior { get; set; } = TabbingFocusBehavior.FocusableIfInputReceiver;

    #endregion

    #region Events

    public event EventHandler? GotFocus;
    public event EventHandler? LostFocus;
    public event EventHandler? Loaded;
    public event KeyEventHandler? KeyDown;

    #endregion

    #region Constructor

    public FrameworkElement()
    {
        PropertyRegistry = new(this);
        var possibleVisual = GetGraphicalUiElementFor(this);
        if(possibleVisual != null)
        {
            Visual = possibleVisual;
            Visual.FormsControlAsObject = this;
        }
    }

    public FrameworkElement(InteractiveGue visual)
    {
        PropertyRegistry = new(this);
        if (visual != null)
        {
            this.Visual = visual;
            this.Visual.FormsControlAsObject = this;
        }
    }

    #endregion

    #region Hide/Show/Add/Remove 

    public virtual void AddChild(FrameworkElement child)
    {
        if (child.Visual == null)
        {
            throw new InvalidOperationException($"The child of type {child.GetType()} must have a Visual before being added to the parent");
        }
        if (this.Visual == null)
        {
            throw new InvalidOperationException("This must have its Visual set before having children added");
        }

        child.Visual.Parent = this.Visual;
    }

    public virtual void RemoveChild(FrameworkElement child)
    {
        if (child.Visual == null)
        {
            throw new InvalidOperationException($"The child of type {child.GetType()} must have a Visual before being removed from the parent");
        }
        if (this.Visual == null)
        {
            throw new InvalidOperationException("This must have its Visual set before having children removed");
        }
        if (child.Visual.Parent != this.Visual)
        {
            throw new InvalidOperationException("The child being removed is not actually a child of this element");
        }
        child.Visual.Parent = null;
    }

    public virtual void AddChild(GraphicalUiElement child)
    {
        if(child == null)
        {
            throw new ArgumentNullException(nameof(child));
        }
        if (this.Visual == null)
        {
            throw new InvalidOperationException("This must have its Visual set before having children added");
        }

        child.Parent = this.Visual;
    }

    public virtual void RemoveChild(GraphicalUiElement child)
    {
        if (child == null)
        {
            throw new ArgumentNullException(nameof(child));
        }
        if (this.Visual == null)
        {
            throw new InvalidOperationException("This must have its Visual set before having children removed");
        }
        if (child.Parent != this.Visual)
        {
            throw new InvalidOperationException("The child being removed is not actually a child of this element");
        }
        child.Parent = null;
    }

    public void Close()
    {
#if FRB
        if (!FlatRedBallServices.IsThreadPrimary())
        {

            InstructionManager.AddSafe(CloseInternal);
        }
        else
#endif
        {
            CloseInternal();
        }
    }


    private void CloseInternal()
    {
        var inputReceiver = InteractiveGue.CurrentInputReceiver;
        if (inputReceiver != null)
        {
            if (inputReceiver is InteractiveGue gue)
            {
                if (gue.IsInParentChain(this.Visual))
                {
                    InteractiveGue.CurrentInputReceiver = null;
                }
            }
            else if (inputReceiver is FrameworkElement frameworkElement)
            {
                if (frameworkElement.Visual?.IsInParentChain(this.Visual) == true)
                {
                    InteractiveGue.CurrentInputReceiver = null;
                }
            }
        }
        Visual.RemoveFromManagers();
        ReactToClosed();
    }

    /// <summary>
    /// Called after <see cref="Close"/> has removed this element's Visual from the managers.
    /// </summary>
    protected virtual void ReactToClosed() { }

    /// <summary>
    /// Displays this element visually and adds it to the underlying managers for Cursor interaction.
    /// </summary>
    /// <remarks>
    /// This is typically only called if the element is instantiated in code. Elements added
    /// to a Gum screen in Gum will automatically be displayed when the Screen is created, and calling
    /// this will result in the object being added twice.</remarks>
    /// <param name="layer">The layer to add this to, can be null to add it directly to managers</param>
    [Obsolete("Do not use this method. Either add this to the Root, to a Screen, or to a parent container")]
#if FRB
    public void Show(FlatRedBall.Graphics.Layer? layer = null)
#else

    public void Show(Layer? layer = null)
#endif
    {
#if FULL_DIAGNOSTICS
        if (Visual == null)
        {
            throw new InvalidOperationException("Visual must be set before calling Show");
        }
#endif

#if FRB
        Layer gumLayer = null;
        if(layer != null)
        {
            gumLayer = Gum.GumIdb.Self.GumLayersOnFrbLayer(layer).FirstOrDefault();

#if FULL_DIAGNOSTICS
            if(gumLayer == null)
            {
                throw new InvalidOperationException("Could not find a Gum layer on this FRB layer");
            }
#endif
        }

        if (!FlatRedBallServices.IsThreadPrimary())
        {
            InstructionManager.AddSafe(() =>
            {
                Visual.AddToManagers(RenderingLibrary.SystemManagers.Default, gumLayer);
            });

        }
        else
#endif
        {
#if !FRB
            // A visual under an already managed ancestor is drawn through that ancestor. Registering
            // its renderable as a top-level layer item too draws it twice, on the default layer.
            if (Visual.EffectiveManagers != null)
            {
                return;
            }
#endif
            Visual.AddToManagers(global::RenderingLibrary.ISystemManagers.Default,
#if FRB
                gumLayer);
#else
                layer);
#endif
        }
    }

#if FRB
    /// <summary>
    /// Displays this visual element (calls Show), and returns a task which completes once
    /// the dialog is removed.
    /// </summary>
    /// <param name="frbLayer">The FlatRedBall Layer to be used to display the element.</param>
    /// <returns>A task which will complete once this element is removed from managers.</returns>
    public async Task<bool?> ShowDialog(FlatRedBall.Graphics.Layer frbLayer = null)
    {
#if FULL_DIAGNOSTICS
        if (Visual == null)
        {
            throw new InvalidOperationException("Visual must be set before calling Show");
        }
#endif
        var semaphoreSlim = new SemaphoreSlim(1);

        void HandleRemovedFromManagers(object? sender, EventArgs args) => semaphoreSlim.Release();
        Visual.RemovedFromGuiManager += HandleRemovedFromManagers;

        semaphoreSlim.Wait();
        Show(frbLayer);
        await semaphoreSlim.WaitAsync();

        Visual.RemovedFromGuiManager -= HandleRemovedFromManagers;
        // for now, return null, todo add dialog results

        semaphoreSlim.Dispose();

        return null;
    }
#endif

    #endregion

    #region Cursor Hit Detection

#if FRB
    protected bool GetIfIsOnThisOrChildVisual(Cursor cursor)
#else
    protected bool GetIfIsOnThisOrChildVisual(ICursor cursor)
#endif
    {
        // Null in a render-only host (SkiaGum), where nothing is ever under a pointer.
        if (cursor == null)
        {
            return false;
        }

        var isOnThisOrChild =
            cursor.VisualOver == this.Visual ||
            (cursor.VisualOver != null && cursor.VisualOver.IsInParentChain(this.Visual));

        return isOnThisOrChild;
    }

    #endregion

    /// <summary>
    /// Calls the loaded event. This should not be called in custom code, but instead is called by Gum
    /// </summary>
    public virtual void CallLoaded() => Loaded?.Invoke(this, EventArgs.Empty);

    protected void RaiseKeyDown(KeyEventArgs e)
    {
        KeyDown?.Invoke(this, e);
    }

#if !FRB
    // Creates the args only when KeyDown has a subscriber, so an unobserved key press allocates nothing (#8675).
    private protected void RaiseKeyDown(Keys key) =>
        KeyDown?.Invoke(this, new KeyEventArgs { Key = key });
#endif

#if FRB
    /// <summary>
    /// Every-frame logic. This will automatically be called if this element is added to the FrameworkElementManager
    /// </summary>
    public virtual void Activity()
    {

    }
#endif

    /// <summary>
    /// Repositions this element so it stays inside <paramref name="boundsRoot"/>'s absolute bounds,
    /// or the logical Gum canvas (<see cref="GraphicalUiElement.CanvasWidth"/> / <see cref="GraphicalUiElement.CanvasHeight"/>),
    /// which is the space PopupRoot/ModalRoot are sized to, when <paramref name="boundsRoot"/> is null.
    /// Clamps all four edges. Used by popups (ListBox dropdown, Tooltip, MenuItem submenu) so they
    /// don't render past their root's edge regardless of how the camera/screen is sized.
    /// </summary>
    /// <param name="boundsRoot">
    /// The root the popup was (or will be) parented under, used as the clamp bounds instead of the
    /// global canvas. Pass the root resolved from <see cref="GraphicalUiElement.ResolvePopupRoots"/>
    /// so a popup routed to a per-camera/viewport root clamps against that root, not the whole window.
    /// </param>
    public void RepositionToKeepInScreen(GraphicalUiElement? boundsRoot = null)
    {
        if (Visual == null)
        {
            return;
        }

        float originX, originY, canvasWidth, canvasHeight;
        if (boundsRoot != null)
        {
            // AbsoluteLeft/Top/Right/Bottom (unlike AbsoluteX/Y) are origin-independent, so this
            // stays correct even if boundsRoot has a non-default XOrigin/YOrigin.
            originX = boundsRoot.AbsoluteLeft;
            originY = boundsRoot.AbsoluteTop;
            canvasWidth = boundsRoot.AbsoluteRight;
            canvasHeight = boundsRoot.AbsoluteBottom;
        }
        else
        {
            originX = 0;
            originY = 0;
            canvasWidth = GraphicalUiElement.CanvasWidth;
            canvasHeight = GraphicalUiElement.CanvasHeight;
        }

        var width = Visual.AbsoluteWidth;
        var height = Visual.AbsoluteHeight;

        // Use Absolute coords for the bounds check so this works even when Visual has
        // a non-zero-positioned parent. Mutate local X/Y by the same delta — the parent
        // doesn't move, so a delta in absolute space equals a delta in local space.
        var right = Visual.AbsoluteX + width;
        if (right > canvasWidth)
        {
            this.X -= (right - canvasWidth);
        }
        if (Visual.AbsoluteX < originX)
        {
            this.X -= (Visual.AbsoluteX - originX);
        }

        var bottom = Visual.AbsoluteY + height;
        if (bottom > canvasHeight)
        {
            this.Y -= (bottom - canvasHeight);
        }
        if (Visual.AbsoluteY < originY)
        {
            this.Y -= (Visual.AbsoluteY - originY);
        }
    }

    #region Visual Changed Methods

    /// <summary>
    /// Method raised after a new, non-null visual is assigned. Overrides typically look up named children here.
    /// </summary>
    protected virtual void ReactToVisualChanged() { }

#if !FRB
    private void HandleRollOnIncludingChildren(object? sender, EventArgs args) => OnCursorEntered();

    private void HandleRollOffIncludingChildren(object? sender, EventArgs args) => OnCursorLeft();

    /// <summary>
    /// Called once when the cursor moves onto this control's visual or any of its children after being
    /// outside all of them. Applies the hover state; overrides that change state themselves must make sure
    /// it is applied exactly once.
    /// </summary>
    private protected virtual void OnCursorEntered() => UpdateState();

    /// <summary>
    /// Called once when the cursor leaves this control's visual and all of its children.
    /// </summary>
    private protected virtual void OnCursorLeft() => UpdateState();

    private bool HasInteractionStates => ((Action)UpdateState).Method.DeclaringType != typeof(FrameworkElement);
#endif

    protected virtual void RefreshInternalVisualReferences() { }

    /// <summary>
    /// Looks up the children of <see cref="Visual"/> this control finds by name and moves its event
    /// subscriptions to them. Runs for a new Visual, and again (<see cref="IsRefreshingAfterReload"/> is true) when a hot
    /// reload added, removed or replaced children, so it must be safe to run twice on one Visual and must keep what
    /// the control holds (text, value, items, focus). When a child the control cannot work without is missing it
    /// throws before it changes anything.
    /// </summary>
    internal virtual void RefreshNamedChildren() { }

    /// <summary>Runs <see cref="RefreshNamedChildren"/> for a hot reload that changed the children of the same Visual.</summary>
    internal void RefreshNamedChildrenAfterReload()
    {
        IsRefreshingAfterReload = true;
        try
        {
            RefreshNamedChildren();
        }
        finally
        {
            IsRefreshingAfterReload = false;
        }
    }

    /// <summary>
    /// True only while a hot reload runs <see cref="RefreshNamedChildren"/>. It cannot be derived from the Visual being
    /// assigned: a control generated in code sets itself up after its Visual was assigned, once its children exist.
    /// </summary>
    private protected bool IsRefreshingAfterReload { get; private set; }

    /// <summary>
    /// The Visual's child with this name. If a hot reload left the Visual without one, <paramref name="current"/> stays
    /// in use until a later reload brings one back. For a child the control's members throw without, and for the panel
    /// that holds its content, so game code that runs while an edit is half done still works. Any other child is let go,
    /// as after a restart.
    /// </summary>
    private protected GraphicalUiElement? FindNamedChild(string name, GraphicalUiElement? current) =>
        Visual?.GetGraphicalUiElementByName(name) ?? (IsRefreshingAfterReload ? current : null);

    /// <summary>
    /// <see cref="FindNamedChild"/> for a panel that holds content, which moves to the panel that is there now.
    /// </summary>
    private protected GraphicalUiElement? FindContentPanel(string name, GraphicalUiElement? current)
    {
        GraphicalUiElement? found = FindNamedChild(name, current);
        MoveContent(current, found);
        _missingContentPanels?.Remove(name);
        if (found != null && Visual?.GetGraphicalUiElementByName(name) == null)
        {
            (_missingContentPanels ??= new Dictionary<string, GraphicalUiElement>())[name] = found;
        }
        return found;
    }

    // The panels a hot reload removed and this control stays on, by name.
    private Dictionary<string, GraphicalUiElement>? _missingContentPanels;

    /// <summary>
    /// The name of a panel that a hot reload removed while it held content, or null. The content does not show, where a
    /// restart would show it somewhere else.
    /// </summary>
    internal string? GetMissingPanelWithContent() =>
        _missingContentPanels?.FirstOrDefault(panel => panel.Value.Children.Count > 0).Key;

    /// <summary>
    /// Moves what code or a screen put into a container that a hot reload replaced. The Visual's own instances are
    /// left out, since the reload places those.
    /// </summary>
    private protected void MoveContent(GraphicalUiElement? from, GraphicalUiElement? to)
    {
        if (!IsRefreshingAfterReload || from == null || to == null || from == to)
        {
            return;
        }

        foreach (GraphicalUiElement child in from.Children.ToList())
        {
            if (child.ElementGueContainingThis != Visual)
            {
                child.Parent = to;
            }
        }
    }

    /// <summary>
    /// Method raised when the current visual is changed or set to null. If the visual
    /// is being replaced, this is called before the new visual is assigned.
    /// </summary>
    protected virtual void ReactToVisualRemoved()
    {

    }

    #endregion

    #region GetVisual Methods

    public T? GetVisual<T>(string? name = null) where T : GraphicalUiElement
    {
        var currentItem = Visual;

        return GetVisual<T>(name,  currentItem);
    }

    private T? GetVisual<T>(string? name, GraphicalUiElement currentItem) where T : GraphicalUiElement
    {
        if(IsMatch(currentItem))
        {
            return currentItem as T;
        }

        if (currentItem.Children != null)
        {
            foreach (var child in currentItem.Children)
            {
                var found = GetVisual<T>(name, child);
                if (found != null)
                {
                    return found;
                }
            }
        }
        else
        {
            foreach(var item in currentItem.ContainedElements)
            {
                var found = GetVisual<T>(name, item);
                if (found != null)
                {
                    return found;
                }
            }
        }

        return null;

        bool IsMatch(GraphicalUiElement potentialMatch)
        {
            var isNameMatch = string.IsNullOrEmpty(name) || potentialMatch.Name == name;
            return isNameMatch && currentItem is T;
        }
    }

    /// <summary>
    /// Searches recursively for and returns a GraphicalUiElement (visual) in this instance by name. Returns null
    /// if not found.
    /// </summary>
    /// <param name="name">The case-sensitive name to search for.</param>
    /// <returns>The found GraphicalUiElement, or null if no match is found.</returns>
    public GraphicalUiElement? GetVisual(string name) =>
        Visual.GetGraphicalUiElementByName(name) as GraphicalUiElement;

    #endregion

    public StateSave GetState(string stateName)
    {
        foreach (var category in Visual.Categories.Values)
        {
            foreach (var state in category.States)
            {
                if (state.Name == stateName)
                {
                    return state;
                }
            }
        }
        throw new InvalidOperationException($"Could not find a state named {stateName}");
    }

    #region Binding/ViewModel

    /// <summary>
    /// Binds <paramref name="uiProperty"/> to the VM member named by <paramref name="vmProperty"/>,
    /// resolved by reflection at bind time. Under <c>PublishTrimmed</c>, that member survives only if
    /// something else in the app references it directly -- prefer the lambda <c>SetBinding</c>
    /// overload (see <see cref="FrameworkElementExt"/>), whose expression argument keeps the member
    /// from being trimmed.
    /// </summary>
    [RequiresUnreferencedCode(
        "vmProperty is resolved by name against the BindingContext's own type. That member may be " +
        "removed under PublishTrimmed if nothing else in the app references it. Prefer the lambda " +
        "SetBinding overload that takes an expression instead of a string.")]
    public void SetBinding(string uiProperty, string vmProperty) => SetBinding(uiProperty, new Binding(vmProperty));

    /// <summary>
    /// Binds <paramref name="uiProperty"/> through typed delegates: <paramref name="getter"/> reads the view model
    /// on every change, with no reflection or expression tree, and <paramref name="setter"/> writes edits back.
    /// When the getter returns the property's own type, an update allocates nothing. <paramref name="vmProperty"/>
    /// names the member whose PropertyChanged triggers an update.
    /// </summary>
    /// <param name="uiProperty">The property on this control to set.</param>
    /// <param name="vmProperty">The path of the view model member, as in the string overload.</param>
    /// <param name="getter">Reads the value to show from the BindingContext. Formatting goes here, since this
    /// overload takes no format.</param>
    /// <param name="setter">Writes the control's value back to the view model (TwoWay). Without it the binding is
    /// OneWay.</param>
    [RequiresUnreferencedCode(
        "vmProperty is still resolved by name against the BindingContext's own type to watch PropertyChanged. " +
        "Under PublishTrimmed that member survives only if the getter or other code references it. The " +
        "SetCompiledBinding overload without vmProperty reads the name from the getter, which references it.")]
    public void SetCompiledBinding<TVm, TValue>(string uiProperty, string vmProperty, Func<TVm, TValue> getter,
        Action<TVm, TValue>? setter = null) =>
        SetBinding(uiProperty, CompiledBindingSource.CreateBinding(vmProperty, getter, setter));

    /// <summary>
    /// Binds <paramref name="uiProperty"/> through typed delegates, as
    /// <see cref="SetCompiledBinding{TVm, TValue}(string, string, Func{TVm, TValue}, Action{TVm, TValue}?)"/>, taking the
    /// watched member from the getter's source text. The getter must be a plain member access such as
    /// <c>(Vm v) =&gt; v.Name</c>; a cast, call or format throws <see cref="ArgumentException"/>, so pass the member
    /// name to the other overload for those.
    /// </summary>
    /// <param name="uiProperty">The property on this control to set.</param>
    /// <param name="getter">Reads the value from the BindingContext.</param>
    /// <param name="setter">Writes the control's value back to the view model (TwoWay). Without it the binding is
    /// OneWay.</param>
    /// <param name="getterExpression">Filled in by the compiler with the getter's source text; leave it out.</param>
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "The path is read from the getter, a plain member access, so the getter references " +
            "every member the path names and the trimmer keeps them.")]
    public void SetCompiledBinding<TVm, TValue>(string uiProperty, Func<TVm, TValue> getter, Action<TVm, TValue>? setter = null,
        [CallerArgumentExpression(nameof(getter))] string? getterExpression = null) =>
        SetBinding(uiProperty, CompiledBindingSource.CreateBinding(
            CompiledBindingSource.GetPathFromGetterText(getterExpression, typeof(TVm)), getter, setter));

    /// <summary>
    /// Binds <paramref name="uiProperty"/> using <paramref name="binding"/>'s <see cref="Binding.Path"/>,
    /// resolved by reflection at bind time. Under <c>PublishTrimmed</c>, the bound VM member survives
    /// only if something else in the app references it directly -- prefer the lambda <c>SetBinding</c>
    /// overload (see <see cref="FrameworkElementExt"/>), whose expression argument keeps the member
    /// from being trimmed.
    /// </summary>
    [RequiresUnreferencedCode(
        "binding.Path is resolved by name against the BindingContext's own type. That member may be " +
        "removed under PublishTrimmed if nothing else in the app references it. Prefer the lambda " +
        "SetBinding overload that takes an expression instead of a string.")]
    public void SetBinding(string uiProperty, Binding binding)
    {
        PropertyRegistry.SetBinding(uiProperty, binding);
    }
    
    public void ClearBinding(string uiProperty)
    {
        PropertyRegistry.ClearBinding(uiProperty);
    }

    [Obsolete("Use OnBindingContextChanged")]
    protected virtual void HandleVisualBindingContextChanged(object? sender, BindingContextChangedEventArgs args) =>
        OnBindingContextChanged(sender, args);

    protected virtual void OnBindingContextChanged(object? sender, BindingContextChangedEventArgs args) { }

    /// <summary>
    /// Runs the action on the next cursor push, unless this control's Visual has left the tree by then.
    /// FRB1 has no owner overload, so there the action always runs.
    /// </summary>
    protected void AddNextPushAction(Action action)
    {
#if FRB
        InteractiveGue.AddNextPushAction(action);
#else
        InteractiveGue.AddNextPushAction(action, Visual);
#endif
    }

    /// <summary>
    /// An action a control runs on the next cursor push, such as closing itself when the push is elsewhere.
    /// However often it is queued, it is pending at most once (#9637). Like <see cref="AddNextPushAction"/>,
    /// it does not run if the control's Visual has left the tree by then, except in FRB1.
    /// </summary>
    internal sealed class SingleNextPushAction
    {
        readonly FrameworkElement _owner;
        readonly Action _action;
        // The queue is searched for this exact instance.
        readonly Action _run;
#if FRB
        // FRB1's queue can't be searched, and it only ever empties by running its actions.
        bool _isQueued;
#else
        // When a push that same frame would have run the action it canceled; null otherwise.
        double? _readyCanceledTime;
#endif

        public SingleNextPushAction(FrameworkElement owner, Action action)
        {
            _owner = owner;
            _action = action;
            _run = Run;
        }

        public void Queue()
        {
#if FRB
            if (!_isQueued)
            {
                _isQueued = true;
                InteractiveGue.AddNextPushAction(_run);
            }
#else
            // Read from the engine each time, so nothing here goes stale when queued actions are
            // dropped without running.
            if (InteractiveGue.IsNextPushActionQueued(_run))
            {
                return;
            }

            // Canceled and queued again within a frame (focus that moves away and back) is as if it was
            // never canceled, or a control that does so every frame would never see a push.
            if (_readyCanceledTime == InteractiveGue.CurrentGameTime)
            {
                InteractiveGue.RestoreNextPushAction(_run);
            }
            else
            {
                InteractiveGue.AddNextPushAction(_run);
            }
            _readyCanceledTime = null;
#endif
        }

        /// <summary>Drops the action if it is pending. FRB1 can't, so there the action must check whether it still applies.</summary>
        public void Cancel()
        {
#if !FRB
            if (InteractiveGue.RemoveNextPushAction(_run))
            {
                _readyCanceledTime = InteractiveGue.CurrentGameTime;
            }
#endif
        }

        void Run()
        {
#if FRB
            _isQueued = false;
#else
            if (_owner.Visual?.EffectiveManagers == null)
            {
                return;
            }
#endif
            _action();
        }
    }

    protected void PushValueToViewModel([CallerMemberName] string? uiPropertyName = null)
    {
        OnPropertyChanged(uiPropertyName ?? string.Empty);
    }

    #endregion

    #region Tabbing

    /// <summary>
    /// Whether to use left and right directions as navigation. If false, left and right directions are ignored for navigation.
    /// </summary>
    public bool IsUsingLeftAndRightGamepadDirectionsForNavigation { get; set; } = true;

    // The up and down counterpart, false for a control (a vertical Slider) that uses them for its own value.
    private protected virtual bool IsUsingUpAndDownForNavigation => true;

#if !FRB
    /// <summary>
    /// Explicitly sets (or clears, if null) how gamepad D-pad/stick input navigates focus among
    /// this element's focusable descendants — <see cref="Controls.GamepadNavigationMode.TabOrder"/>
    /// (index-based, the default) or <see cref="Controls.GamepadNavigationMode.Spatial"/>
    /// (nearest-in-direction by on-screen position, see <see cref="Gum.Forms.SpatialNavigationService"/>).
    /// An unset element inherits the nearest ancestor's value, including a value set on a root such
    /// as GumService's Root (an explicit <see cref="Controls.GamepadNavigationMode.TabOrder"/> on a
    /// nested element opts back out of an outer <see cref="Controls.GamepadNavigationMode.Spatial"/>
    /// zone); with nothing set above it, the default is TabOrder.
    /// Also resolved for keyboard arrow-key navigation (<see cref="UpKeyCombos"/> etc.) — but never
    /// for keyboard Tab/Shift+Tab, which is always index-based regardless of this setting.
    /// Stored on <see cref="Visual"/> (<see cref="InteractiveGue.GamepadNavigationMode"/>).
    /// </summary>
    public GamepadNavigationMode? GamepadNavigationMode
    {
        get => Visual.GamepadNavigationMode;
        set => Visual.GamepadNavigationMode = value;
    }

    /// <summary>
    /// Explicit per-direction focus overrides (Unity/UWP-style escape hatch): if set, a D-pad press
    /// in that direction — or a left-stick push snapped to its nearest cardinal — moves focus
    /// straight to the assigned element, skipping <see cref="Gum.Forms.SpatialNavigationService"/>
    /// scoring entirely. Checked independently per held direction, so a diagonal press (two held)
    /// still honors whichever axis has an override set (priority order: Right, Left, Down, Up, if
    /// more than one axis has one set). Assigning a control to itself blocks that direction entirely:
    /// the press is consumed and focus stays put, rather than falling back to automatic scoring the
    /// way an unset (null) override does.
    /// Only meaningful while resolved <see cref="GamepadNavigationMode"/> is
    /// <see cref="Controls.GamepadNavigationMode.Spatial"/>.
    /// </summary>
    public FrameworkElement? SpatialNavigationUp { get; set; }

    /// <inheritdoc cref="SpatialNavigationUp"/>
    public FrameworkElement? SpatialNavigationDown { get; set; }

    /// <inheritdoc cref="SpatialNavigationUp"/>
    public FrameworkElement? SpatialNavigationLeft { get; set; }

    /// <inheritdoc cref="SpatialNavigationUp"/>
    public FrameworkElement? SpatialNavigationRight { get; set; }

    private (GamepadNavigationMode Mode, GraphicalUiElement? SpatialRoot) ResolveGamepadNavigationMode()
    {
        // Walks the same InteractiveGue chain as ParentFrameworkElement, but also reads visuals that
        // are not Forms controls, such as GumService's Root, PopupRoot and ModalRoot.
        for (InteractiveGue? current = Visual; current != null; current = current.Parent as InteractiveGue)
        {
            if (current.GamepadNavigationMode == Controls.GamepadNavigationMode.Spatial)
            {
                return (Controls.GamepadNavigationMode.Spatial, current);
            }
            if (current.GamepadNavigationMode == Controls.GamepadNavigationMode.TabOrder)
            {
                // Explicit opt-out wins even when nested under an outer Spatial-marked ancestor.
                return (Controls.GamepadNavigationMode.TabOrder, null);
            }
        }
        return (Controls.GamepadNavigationMode.TabOrder, null);
    }
#endif

    /// <summary>
    /// Reads one direction from the gamepad's D-pad or left stick, repeating while held, for controls that
    /// move through their own items (ListBox, Menu). When several are held, Left wins over Up, Up over
    /// Right, and Right over Down.
    /// </summary>
    internal static RepositionDirections? GetRepeatedGamepadDirection(GamePadForNavigation gamepad)
    {
        ReadRepeatedGamepadDirections(gamepad, out bool up, out bool down, out bool left, out bool right);

        RepositionDirections? direction = null;
        if (down)
        {
            direction = RepositionDirections.Down;
        }
        if (right)
        {
            direction = RepositionDirections.Right;
        }
        if (up)
        {
            direction = RepositionDirections.Up;
        }
        if (left)
        {
            direction = RepositionDirections.Left;
        }

        return direction;
    }

    /// <summary>
    /// Like <see cref="GetRepeatedGamepadDirection(GamePadForNavigation)"/> for a control that steps along one
    /// axis only (<paramref name="singleAxis"/>; null steps in every direction). The other axis does not step:
    /// when it is pushed and the control's own axis is not, <paramref name="leavesList"/> is true and the
    /// result is null, so the caller moves focus away as the control does at its top level.
    /// </summary>
    internal static RepositionDirections? GetRepeatedGamepadDirection(GamePadForNavigation gamepad,
        Orientation? singleAxis, out bool leavesList)
    {
        leavesList = false;
        if (singleAxis == null)
        {
            return GetRepeatedGamepadDirection(gamepad);
        }

        ReadRepeatedGamepadDirections(gamepad, out bool up, out bool down, out bool left, out bool right);

        bool isVertical = singleAxis == Orientation.Vertical;
        if (isVertical ? up : left)
        {
            return isVertical ? RepositionDirections.Up : RepositionDirections.Left;
        }
        if (isVertical ? down : right)
        {
            return isVertical ? RepositionDirections.Down : RepositionDirections.Right;
        }

        leavesList = isVertical ? (left || right) : (up || down);
        return null;
    }

    /// <summary>
    /// Reads which of the four directions the gamepad's D-pad or left stick is pushing this frame, repeating
    /// while held. Several can be true at once.
    /// </summary>
    internal static void ReadRepeatedGamepadDirections(GamePadForNavigation gamepad,
        out bool up, out bool down, out bool left, out bool right)
    {
        down = gamepad.ButtonRepeatRate(GamepadButton.DPadDown) ||
            gamepad.LeftStick.AsDPadPushedRepeatRate(DPadDirection.Down);
        right = gamepad.ButtonRepeatRate(GamepadButton.DPadRight) ||
            gamepad.LeftStick.AsDPadPushedRepeatRate(DPadDirection.Right);
        up = gamepad.ButtonRepeatRate(GamepadButton.DPadUp) ||
            gamepad.LeftStick.AsDPadPushedRepeatRate(DPadDirection.Up);
        left = gamepad.ButtonRepeatRate(GamepadButton.DPadLeft) ||
            gamepad.LeftStick.AsDPadPushedRepeatRate(DPadDirection.Left);
    }

    protected void HandleGamepadNavigation(GamePadForNavigation gamepad)
    {
#if !FRB
        (GamepadNavigationMode mode, GraphicalUiElement? spatialRoot) = ResolveGamepadNavigationMode();
        if (mode == Controls.GamepadNavigationMode.Spatial && spatialRoot != null)
        {
            HandleGamepadSpatialNavigation(gamepad, spatialRoot);
            return;
        }
#endif
        if ((IsUsingUpAndDownForNavigation && gamepad.ButtonRepeatRate(GamepadButton.DPadDown)) ||
            (IsUsingLeftAndRightGamepadDirectionsForNavigation && gamepad.ButtonRepeatRate(GamepadButton.DPadRight)) ||
            (IsUsingUpAndDownForNavigation && gamepad.LeftStick.AsDPadPushedRepeatRate(DPadDirection.Down)) ||
            (IsUsingLeftAndRightGamepadDirectionsForNavigation && gamepad.LeftStick.AsDPadPushedRepeatRate(DPadDirection.Right)))
        {
            this.HandleTab(TabDirection.Down, this, loop:true);
        }
        else if ((IsUsingUpAndDownForNavigation && gamepad.ButtonRepeatRate(GamepadButton.DPadUp)) ||
            (IsUsingLeftAndRightGamepadDirectionsForNavigation && gamepad.ButtonRepeatRate(GamepadButton.DPadLeft)) ||
            (IsUsingUpAndDownForNavigation && gamepad.LeftStick.AsDPadPushedRepeatRate(DPadDirection.Up)) ||
            (IsUsingLeftAndRightGamepadDirectionsForNavigation && gamepad.LeftStick.AsDPadPushedRepeatRate(DPadDirection.Left)))
        {
            this.HandleTab(TabDirection.Up, this, loop: true);
        }
    }

#if FRB
    protected void HandleGamepadNavigation(GenericGamePad gamepad)
    {
        AnalogStick leftStick = gamepad.AnalogSticks.Length > 0
            ? gamepad.AnalogSticks[0]
            : null;

        if ((IsUsingUpAndDownForNavigation && gamepad.DPadRepeatRate(FlatRedBall.Input.Xbox360GamePad.DPadDirection.Down)) ||
            (IsUsingLeftAndRightGamepadDirectionsForNavigation && gamepad.DPadRepeatRate(FlatRedBall.Input.Xbox360GamePad.DPadDirection.Right)) ||
            (IsUsingUpAndDownForNavigation && leftStick?.AsDPadPushedRepeatRate(FlatRedBall.Input.Xbox360GamePad.DPadDirection.Down) == true) ||
            (IsUsingLeftAndRightGamepadDirectionsForNavigation && leftStick?.AsDPadPushedRepeatRate(FlatRedBall.Input.Xbox360GamePad.DPadDirection.Right) == true))
        {
            this.HandleTab(TabDirection.Down, this, loop: true);
        }
        else if ((IsUsingUpAndDownForNavigation && gamepad.DPadRepeatRate(FlatRedBall.Input.Xbox360GamePad.DPadDirection.Up)) ||
            (IsUsingLeftAndRightGamepadDirectionsForNavigation && gamepad.DPadRepeatRate(FlatRedBall.Input.Xbox360GamePad.DPadDirection.Left)) ||
            (IsUsingUpAndDownForNavigation && leftStick?.AsDPadPushedRepeatRate(FlatRedBall.Input.Xbox360GamePad.DPadDirection.Up) == true) ||
            (IsUsingLeftAndRightGamepadDirectionsForNavigation && leftStick?.AsDPadPushedRepeatRate(FlatRedBall.Input.Xbox360GamePad.DPadDirection.Left) == true))
        {
            this.HandleTab(TabDirection.Up, this, loop: true);
        }
    }
    protected void HandleInputDeviceNavigation(IInputDevice inputDevice)
    {
        var wasUpPressed = (IsUsingUpAndDownForNavigation && inputDevice.DefaultUpPressable.WasJustPressedOrRepeated) ||
            (IsUsingLeftAndRightGamepadDirectionsForNavigation && inputDevice.DefaultLeftPressable.WasJustPressedOrRepeated);

        var wasDownPressed = (IsUsingUpAndDownForNavigation && inputDevice.DefaultDownPressable.WasJustPressedOrRepeated) ||
            (IsUsingLeftAndRightGamepadDirectionsForNavigation && inputDevice.DefaultRightPressable.WasJustPressedOrRepeated);

        if (wasDownPressed)
        {
            this.HandleTab(TabDirection.Down, this, loop: true);
        }
        else if (wasUpPressed)
        {
            this.HandleTab(TabDirection.Up, this, loop: true);
        }
    }
#endif

    public virtual bool IsTabNavigationEnabled => true;

#if !FRB

    /// <summary>
    /// List of key combinations that will trigger shifting focus
    /// to the next control (typically called "tabbing").
    /// </summary>
    public static List<KeyCombo> TabKeyCombos { get; set; } = new ()
    {
        new KeyCombo { PushedKey = Keys.Tab, IsTriggeredOnRepeat = true }
    };

    /// <summary>
    /// List of key combinations that will trigger shifting focus
    /// to the previous control.
    /// </summary>
    public static List<KeyCombo> TabReverseKeyCombos { get; set; } = new ()
    {
        new KeyCombo { HeldKey = Keys.LeftShift, PushedKey = Keys.Tab, IsTriggeredOnRepeat = true },
        new KeyCombo { HeldKey = Keys.RightShift, PushedKey = Keys.Tab, IsTriggeredOnRepeat = true },
    };

    /// <summary>
    /// List of key combinations that will trigger a click action
    /// on controls which can be clicked such as Button, ComboBox, and CheckBox
    /// </summary>
    public static List<KeyCombo> ClickCombos { get; set; } = new ()
    {
        new KeyCombo { PushedKey = Keys.Enter },
        new KeyCombo { PushedKey = Keys.Space },
    };

    /// <summary>
    /// List of key combinations that request focus navigation toward whatever the resolved
    /// <see cref="Controls.GamepadNavigationMode"/> considers "up" — the previous element in
    /// <see cref="Controls.GamepadNavigationMode.TabOrder"/> mode, or the nearest candidate above
    /// in <see cref="Controls.GamepadNavigationMode.Spatial"/> mode (see
    /// <see cref="Gum.Forms.SpatialNavigationService"/>). Empty by default: unlike
    /// <see cref="TabKeyCombos"/>, arrow keys are already claimed by several stock controls for
    /// their own value/selection/caret behavior (Slider, ListBox, TextBox), so wiring them up is
    /// opt-in per project rather than a default that could silently change existing behavior.
    /// </summary>
    public static List<KeyCombo> UpKeyCombos { get; set; } = new ();

    /// <inheritdoc cref="UpKeyCombos"/>
    public static List<KeyCombo> DownKeyCombos { get; set; } = new ();

    /// <summary>
    /// <inheritdoc cref="UpKeyCombos"/>
    /// Only consulted while <see cref="IsUsingLeftAndRightGamepadDirectionsForNavigation"/> is true —
    /// the same flag that already gates gamepad D-pad/stick Left/Right from double-firing against a
    /// control (e.g. Slider) that uses Left/Right for its own value instead.
    /// </summary>
    public static List<KeyCombo> LeftKeyCombos { get; set; } = new ();

    /// <inheritdoc cref="LeftKeyCombos"/>
    public static List<KeyCombo> RightKeyCombos { get; set; } = new ();

    protected void HandleKeyboardFocusUpdate()
    {
        foreach (var keyboard in KeyboardsForUiControl)
        {
            foreach(var tabKeyCombo in TabKeyCombos)
            {
                if(tabKeyCombo.IsComboPushed())
                {
                    // This allows TextBoes to set AcceptsTab to true
                    if(IsTabNavigationEnabled == true || tabKeyCombo.PushedKey != Keys.Tab)
                    {
                        this.HandleTab(TabDirection.Down, this, loop: true);
                        break; // one tab per frame
                    }
                }
            }

            foreach(var tabReverseKeyCombo in TabReverseKeyCombos)
            {
                if(tabReverseKeyCombo.IsComboPushed())
                {
                    // This allows TextBoes to set AcceptsTab to true
                    if (IsTabNavigationEnabled == true || tabReverseKeyCombo.PushedKey != Keys.Tab)
                    {
                        this.HandleTab(TabDirection.Up, this, loop: true);
                        break;
                    }
                }
            }
        }

        HandleKeyboardDirectionalNavigation();
    }
#endif

    /// <summary>
    /// Shifts focus to the next or previous element in the tab depending on the tabDirection argument.
    /// </summary>
    /// <param name="tabDirection">The direction to tab</param>
    /// <param name="requestingElement">The element which is requesting the tab. This can be a parent of the current element. If null is passed, then this element is 
    /// treated as the origin of the tab action.</param>
    /// <param name="loop">Whether to loop around to the beginning or end if at the last focusable item.</param>
    public void HandleTab(TabDirection tabDirection = TabDirection.Down, FrameworkElement? requestingElement = null, bool loop = false)
    {
        requestingElement = requestingElement ?? this;

        ////////////////////Early Out/////////////////
        if (((IVisible)requestingElement.Visual).AbsoluteVisible == false)
        {
            return;
        }
        /////////////////End Early Out/////////////////

        if (tabDirection == TabDirection.Down && requestingElement.IsTabStopBeforeItsContent &&
            requestingElement.TryFocusFirstFocusableDescendant())
        {
            return;
        }

        var parentGue = requestingElement.Visual.Parent;
        var requestingElementVisual = requestingElement.Visual;

        HandleTabCore(tabDirection, requestingElementVisual, parentGue, shouldAskParent: true, loop:loop);
    }

    /// <summary>
    /// 
    /// </summary>
    /// <param name="tabDirection"></param>
    /// <param name="requestingVisual">The current element that is either focused, or that has been tested for focus and failed. If this is null
    /// then the first or last (depending on direction) element is selected.</param>
    /// <param name="parentVisual"></param>
    /// <param name="shouldAskParent"></param>
    /// <param name="loop"></param>
    /// <returns></returns>
    // This should stay public so that it can be called with a null requestingVisual to select the first child.
    public static bool HandleTab(TabDirection tabDirection, InteractiveGue? requestingVisual,
        InteractiveGue? parentVisual, bool shouldAskParent, bool loop)
    {
        return HandleTabCore(tabDirection, requestingVisual, parentVisual, shouldAskParent, loop);
    }

    // Works on GraphicalUiElement because a screen loaded from a file is a plain GraphicalUiElement (not an
    // InteractiveGue), and its instances have that screen as their Parent.
    private static bool HandleTabCore(TabDirection tabDirection, GraphicalUiElement? requestingVisual,
        GraphicalUiElement? parentVisual, bool shouldAskParent, bool loop)
    {
        void UnFocusRequestingVisual()
        {
            if ((requestingVisual as InteractiveGue)?.FormsControlAsObject is FrameworkElement requestingFrameworkElement && 
                // this can happen if the only input receiver requests next tab and it loops back on itself.
                InteractiveGue.CurrentInputReceiver != requestingFrameworkElement)
            {
                requestingFrameworkElement.IsFocused = false;
            }
        }

        IList<GraphicalUiElement>? requestingVisualSiblings = parentVisual?.Children;
        if (requestingVisualSiblings == null && requestingVisual != null)
        {
            requestingVisualSiblings = requestingVisual.ElementGueContainingThis?.ContainedElements.Where(item => item.Parent == null).ToList();
        }

        //// early out/////////////
        if (requestingVisualSiblings == null)
        {
            return false;
        }

        int newIndex;

        if (requestingVisual == null)
        {
            newIndex = tabDirection == TabDirection.Down ? 0 : requestingVisualSiblings.Count - 1;
        }
        else
        {
            int index = 0;

            if (tabDirection == TabDirection.Down)
            {
                index = 0;
            }
            else
            {
                index = requestingVisualSiblings.Count - 1;
            }

            for (int i = 0; i < requestingVisualSiblings.Count; i++)
            {
                if (requestingVisualSiblings[i] == requestingVisual)
                {
                    index = i;
                    break;
                }
            }



            if (tabDirection == TabDirection.Down)
            {
                newIndex = index + 1;
            }
            else
            {
                newIndex = index - 1;
            }
        }

        var didChildHandle = false;
        var didReachEndOfChildren = false;
        while (true)
        {
            if ((newIndex >= requestingVisualSiblings.Count && tabDirection == TabDirection.Down) ||
                (newIndex < 0 && tabDirection == TabDirection.Up))
            {
                didReachEndOfChildren = true;
                break;
            }
            else
            {
                var childAtI = requestingVisualSiblings[newIndex];
                var elementAtI = (childAtI as InteractiveGue)?.FormsControlAsObject as FrameworkElement;

                if (CanElementBeFocused(elementAtI))
                {
                    // Going Up, a stop that comes before its content is reached after that content, so the
                    // last control inside it is entered first.
                    if (tabDirection == TabDirection.Up && elementAtI!.IsTabStopBeforeItsContent &&
                        HandleTabCore(tabDirection, null, childAtI, shouldAskParent: false, loop: false))
                    {
                        UnFocusRequestingVisual();
                        didChildHandle = true;
                        break;
                    }

                    elementAtI!.IsFocused = true;

                    UnFocusRequestingVisual();

                    didChildHandle = true;
                    break;
                }
                else
                {
                    if (childAtI.Visible && (childAtI is not InteractiveGue childInteractive || childInteractive.IsEnabled) && (elementAtI == null || elementAtI.IsEnabled))
                    {
                        // let this try to handle it:
                        didChildHandle = HandleTabCore(tabDirection, null, childAtI, shouldAskParent: false, loop:loop);

                        if (didChildHandle)
                        {
                            UnFocusRequestingVisual();
                        }
                    }

                    if (!didChildHandle)
                    {
                        if (tabDirection == TabDirection.Down)
                        {
                            newIndex++;
                        }
                        else
                        {
                            newIndex--;
                        }
                    }
                    else
                    {
                        break;
                    }
                }
            }
        }

        if (didChildHandle == false)
        {
            if (didReachEndOfChildren)
            {
                bool didFocusNewItem = false;
                // Going Up past the first control inside a stop that comes before its content lands on the stop.
                if (shouldAskParent && tabDirection == TabDirection.Up &&
                    (parentVisual as InteractiveGue)?.FormsControlAsObject is FrameworkElement { IsTabStopBeforeItsContent: true } container &&
                    CanElementBeFocused(container))
                {
                    container.IsFocused = true;
                    UnFocusRequestingVisual();
                    return true;
                }
                if (shouldAskParent)
                {
#if FRB
                    // if this is a dominant window, don't allow tabbing out
                    var isDominant = GuiManager.DominantWindows.Contains(parentVisual);

                    if(!isDominant)
#endif
                    {
#if !FRB
                        if (IsTopMostModal(parentVisual))
                        {
                            // The top-most modal traps tab focus: rather than climbing out to
                            // ModalRoot (which would let focus fall through to a background modal),
                            // wrap within this modal's own focusable controls. This mirrors mouse
                            // input, which is routed only to the top-most modal.
                            if (loop)
                            {
                                didFocusNewItem = HandleTabCore(tabDirection, null, parentVisual, shouldAskParent: false, loop: false);
                            }
                        }
                        else
#endif
                        if (parentVisual?.Parent != null)
                        {
                            var grandparentVisual = parentVisual.Parent;
                            didFocusNewItem = HandleTabCore(tabDirection, parentVisual, grandparentVisual, shouldAskParent: true, loop:loop);
                        }
                        else
                        {
                            didFocusNewItem = HandleTabCore(tabDirection, parentVisual, null, shouldAskParent: true, loop: loop);

                            if(didFocusNewItem == false && didReachEndOfChildren && loop)
                            {
                                // If we asked the parent and it didn't focus a new item, and if the parent doesn't have its own parent, then we
                                // start back down the children of the parent:
                                // requestingVisualSiblings is the parent's children, or the top-level
                                // contained elements when there is no parent.
                                // Going Down we enter at the first visible child and going Up at the last, so the search
                                // continues in the direction of travel when that child holds nothing focusable (for example
                                // a background).
                                GraphicalUiElement? entryChild = null;
                                for (int i = 0; i < requestingVisualSiblings.Count; i++)
                                {
                                    int siblingIndex = tabDirection == TabDirection.Down ? i : requestingVisualSiblings.Count - 1 - i;
                                    if (requestingVisualSiblings[siblingIndex] is { Visible: true } ig && (ig is not InteractiveGue igi || igi.IsEnabled))
                                    {
                                        entryChild = ig;
                                        break;
                                    }
                                }
                                entryChild = entryChild ?? requestingVisual;

                                // The entry child is itself a tab stop when it is a focusable control. Searching inside
                                // it would find only its own visuals and then continue past it, skipping it.
                                if ((entryChild as InteractiveGue)?.FormsControlAsObject is FrameworkElement entryElement &&
                                    CanElementBeFocused(entryElement))
                                {
                                    entryElement.IsFocused = true;
                                    didFocusNewItem = true;
                                }
                                else
                                {
                                    didFocusNewItem = HandleTabCore(tabDirection, null, entryChild, shouldAskParent: true, loop: false);
                                }
                            }
                        }
                    }
                }
                if (didFocusNewItem)
                {
                    UnFocusRequestingVisual();
                }
                return didFocusNewItem;
            }
        }
        return didChildHandle;
    }

    private static bool AreAncestorsEnabled(InteractiveGue visual)
    {
        // Walk every GraphicalUiElement ancestor: a plain GraphicalUiElement (such as a screen loaded
        // from a file) can sit between InteractiveGue ancestors.
        for (GraphicalUiElement? current = visual.Parent; current != null; current = current.Parent)
        {
            if (current is InteractiveGue { IsEnabled: false })
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Gives focus to <paramref name="target"/> and takes it from this element only if the target
    /// accepted it (a target that refuses focus, such as a disabled control, must not leave nothing focused).
    /// </summary>
    private void MoveFocusTo(FrameworkElement target)
    {
        target.IsFocused = true;
        if (target.IsFocused)
        {
            this.IsFocused = false;
        }
    }

    /// <summary>
    /// Whether this control is a navigation stop that also holds focusable controls, entered before them:
    /// Down (or Tab) from it moves into its first focusable control, and Up from that control comes back to
    /// it. A TabControl's strip is such a stop. False for every other control, which is an opaque stop.
    /// </summary>
    internal virtual bool IsTabStopBeforeItsContent => false;

    /// <summary>Whether navigation (tab order and spatial) may stop on this control.</summary>
    internal virtual bool IsNavigationStop => true;

    /// <summary>Focuses the first focusable control inside this one, in tab order. Returns false when there is none.</summary>
    internal bool TryFocusFirstFocusableDescendant() =>
        HandleTabCore(TabDirection.Down, null, Visual, shouldAskParent: false, loop: false);

    internal static bool CanElementBeFocused(FrameworkElement? element)
    {
        return element is IInputReceiver &&
                    element.IsNavigationStop &&
                    ((IVisible)element.Visual).AbsoluteVisible == true &&
                    (element.IsEnabled || (element.AllowFocusWhenDisabled && AreAncestorsEnabled(element.Visual))) &&
                    element.Visual.HasEvents &&
                    element.GamepadTabbingFocusBehavior == TabbingFocusBehavior.FocusableIfInputReceiver;
    }

#if !FRB
    /// <summary>
    /// Direction-agnostic ("spatial") focus navigation (issue #4129): reads the requested direction
    /// from the gamepad's DPad — including diagonals, from two currently-held buttons — or left
    /// analog stick, then moves focus to whichever focusable candidate under
    /// <paramref name="navigationRoot"/> best matches that direction by on-screen position (see
    /// <see cref="Gum.Forms.SpatialNavigationService"/>), rather than by tab order. An explicit
    /// per-direction override (<see cref="SpatialNavigationUp"/> etc.) on this element takes
    /// precedence over scoring, checked independently per currently-held direction (so it still
    /// applies on a diagonal press if either held axis has one set).
    /// </summary>
    /// <remarks>
    /// Prefer setting <see cref="GamepadNavigationMode"/> on a container instead of calling this
    /// directly — every stock control already calls <see cref="HandleGamepadNavigation(GamePadForNavigation)"/>
    /// from its own per-frame update, which resolves the mode automatically and dispatches here.
    /// If calling this directly, call it at most once per frame, for whichever single element
    /// currently has focus — do not call it from a loop over every candidate that checks
    /// <see cref="IsFocused"/> per iteration, since a candidate this call just focused can still be
    /// visited later in that same loop, re-triggering navigation against the same held input and
    /// chaining multiple hops into a single press.
    /// </remarks>
    /// <param name="gamepad">The gamepad to read directional input from.</param>
    /// <param name="navigationRoot">The visual subtree to search for focusable candidates.</param>
    protected void HandleGamepadSpatialNavigation(IGamePad gamepad, GraphicalUiElement navigationRoot)
    {
        FrameworkElement? explicitOverride = TryGetExplicitDirectionOverride(gamepad);
        if (explicitOverride != null)
        {
            // A self-referencing override (e.g. SpatialNavigationUp = this) is a suppression idiom:
            // it must leave focus untouched, not defocus and immediately refocus the same element --
            // unconditionally setting IsFocused true then false on the same object nets to false.
            if (explicitOverride != this)
            {
                MoveFocusTo(explicitOverride);
            }
            return;
        }

        float? angle = TryGetRequestedDirectionAngle(gamepad);
        if (angle == null)
        {
            return;
        }

        NavigateSpatially(angle.Value, navigationRoot);
    }

    /// <summary>
    /// The element that stands in for this control as a spatial navigation candidate, or null for the
    /// control itself. A TabControl's selected tab stands in for it, so the strip is the target and the
    /// controls in its page are candidates of their own.
    /// </summary>
    internal virtual FrameworkElement? SpatialNavigationStandIn => null;

    // Moves focus to the best candidate under navigationRoot in the angle's direction.
    private void NavigateSpatially(float angle, GraphicalUiElement navigationRoot)
    {
        // Down from a stop that comes before its content enters that content first.
        if (IsTabStopBeforeItsContent && MathF.Abs(angle - MathF.PI / 2f) <= MathF.PI / 4f &&
            TryFocusFirstFocusableDescendant())
        {
            return;
        }

        List<FrameworkElement> candidates = new List<FrameworkElement>();
        List<FrameworkElement>? standInOwners = null;
        foreach (FrameworkElement element in Gum.Forms.FrameworkElementTreeExtensions.ProjectToFrameworkElements(navigationRoot.Descendants()))
        {
            if (!CanElementBeFocused(element))
            {
                continue;
            }
            FrameworkElement? standIn = element.SpatialNavigationStandIn;
            if (standIn != null)
            {
                standInOwners ??= new List<FrameworkElement>();
                standInOwners.Add(element);
                candidates.Add(standIn);
            }
            else
            {
                candidates.Add(element);
            }
        }

        FrameworkElement? best = Gum.Forms.SpatialNavigationService.FindBestCandidate(this, angle, candidates);
        if (best != null && standInOwners != null)
        {
            foreach (FrameworkElement owner in standInOwners)
            {
                if (owner.SpatialNavigationStandIn == best)
                {
                    best = owner;
                    break;
                }
            }
        }
        if (best != null)
        {
            MoveFocusTo(best);
        }
    }

    private readonly struct DigitalDirectionState
    {
        public bool Right { get; }
        public bool Left { get; }
        public bool Down { get; }
        public bool Up { get; }
        public bool ShouldFire { get; }

        public DigitalDirectionState(bool right, bool left, bool down, bool up, bool shouldFire)
        {
            Right = right;
            Left = left;
            Down = down;
            Up = up;
            ShouldFire = shouldFire;
        }
    }

    // Direction comes from which buttons are currently held (ButtonDown), so a diagonal is just
    // "both held right now" — it doesn't require two buttons to be pushed on the exact same frame.
    // Firing is still gated on ButtonRepeatRate, so a held direction only triggers on its own
    // push/repeat pulses rather than every single frame.
    // Right/Left are gated on IsUsingLeftAndRightGamepadDirectionsForNavigation, matching the
    // existing index-based path (HandleGamepadNavigation above) — a control that disables it
    // (e.g. Slider, which uses Left/Right for its own value adjustment) must keep that exclusion
    // under spatial navigation too, or the same press would both navigate and act on the control.
    // Up/Down are gated the same way on IsUsingUpAndDownForNavigation (a vertical Slider).
    // ignoreMask is used only to look up explicit overrides: an override the game set on a
    // control wins over that control's own use of a direction (issue #6937).
    private DigitalDirectionState GetDigitalDirectionState(IGamePad gamepad, bool ignoreMask = false)
    {
        bool useLeftRight = ignoreMask || IsUsingLeftAndRightGamepadDirectionsForNavigation;
        bool useUpDown = ignoreMask || IsUsingUpAndDownForNavigation;
        bool right = useLeftRight && gamepad.ButtonDown(GamepadButton.DPadRight);
        bool left = useLeftRight && gamepad.ButtonDown(GamepadButton.DPadLeft);
        bool down = useUpDown && gamepad.ButtonDown(GamepadButton.DPadDown);
        bool up = useUpDown && gamepad.ButtonDown(GamepadButton.DPadUp);

        bool shouldFire =
            (right && gamepad.ButtonRepeatRate(GamepadButton.DPadRight)) ||
            (left && gamepad.ButtonRepeatRate(GamepadButton.DPadLeft)) ||
            (down && gamepad.ButtonRepeatRate(GamepadButton.DPadDown)) ||
            (up && gamepad.ButtonRepeatRate(GamepadButton.DPadUp));

        return new DigitalDirectionState(right, left, down, up, shouldFire);
    }

    // Each currently-held direction is checked independently, in this same Right/Left/Down/Up
    // priority order, so a diagonal (two held) still honors an override set on either axis instead
    // of skipping the check entirely and falling through to SpatialNavigationService scoring. This
    // is what lets a self-referencing override (e.g. SpatialNavigationUp = this) suppress navigation
    // even when the suppressed direction is pressed together with another one on the same frame.
    private FrameworkElement? GetExplicitDirectionOverride(DigitalDirectionState state)
    {
        if (!state.ShouldFire)
        {
            return null;
        }

        if (state.Right && SpatialNavigationRight != null)
        {
            return SpatialNavigationRight;
        }
        if (state.Left && SpatialNavigationLeft != null)
        {
            return SpatialNavigationLeft;
        }
        if (state.Down && SpatialNavigationDown != null)
        {
            return SpatialNavigationDown;
        }
        if (state.Up && SpatialNavigationUp != null)
        {
            return SpatialNavigationUp;
        }
        return null;
    }

    // A stick push with no DPad direction held is snapped to its nearest cardinal (see
    // GetCardinalOverride) so overrides help stick-driven navigation the same way they help the DPad.
    private FrameworkElement? TryGetExplicitDirectionOverride(IGamePad gamepad)
    {
        // Overrides are looked up before the mask applies, so an explicit override on a control that
        // reserves a direction for its own value (e.g. Slider) still wins (issue #6937).
        DigitalDirectionState overrideState = GetDigitalDirectionState(gamepad, ignoreMask: true);
        if (overrideState.ShouldFire)
        {
            FrameworkElement? digitalOverride = GetExplicitDirectionOverride(overrideState);
            if (digitalOverride != null)
            {
                return digitalOverride;
            }
        }

        if (GetDigitalDirectionState(gamepad).ShouldFire)
        {
            return null;
        }

        if (gamepad.LeftStick.RadialPushedRepeatRate())
        {
            float rawX = gamepad.LeftStick.X;
            float rawY = gamepad.LeftStick.Y;
            if (rawX != 0f || rawY != 0f)
            {
                FrameworkElement? stickOverride = GetCardinalOverride(MathF.Atan2(-rawY, rawX));
                if (stickOverride != null)
                {
                    return stickOverride;
                }
            }

            (float stickX, float stickY) = GetEffectiveStickPosition(gamepad);
            if (stickX == 0f && stickY == 0f)
            {
                return null;
            }
            return GetCardinalOverride(MathF.Atan2(-stickY, stickX));
        }

        return null;
    }

    /// <summary>
    /// Whether the gamepad's current directional press selects an explicit SpatialNavigation override
    /// on this element, in a direction the element uses for its own value (e.g. Left/Right on a
    /// Slider). The control skips that action on such a press, because the override wins (issue #6937).
    /// </summary>
    internal bool IsSpatialNavigationOverridePressed(IGamePad gamepad)
    {
        (GamepadNavigationMode mode, GraphicalUiElement? spatialRoot) = ResolveGamepadNavigationMode();
        if (mode != Controls.GamepadNavigationMode.Spatial || spatialRoot == null)
        {
            return false;
        }

        if (IsOwnDirectionOverrideSelected(GetDigitalDirectionState(gamepad, ignoreMask: true)))
        {
            return true;
        }

        if (GetDigitalDirectionState(gamepad).ShouldFire || !gamepad.LeftStick.RadialPushedRepeatRate())
        {
            return false;
        }

        float x = gamepad.LeftStick.X;
        float y = gamepad.LeftStick.Y;
        if (x == 0f && y == 0f)
        {
            return false;
        }
        float twoPi = MathF.PI * 2f;
        float normalized = ((MathF.Atan2(-y, x) % twoPi) + twoPi) % twoPi;
        int cardinal = (int)MathF.Round(normalized / (MathF.PI / 2f)) % 4;
        return IsUsingUpAndDownForNavigation
            ? (cardinal == 0 && SpatialNavigationRight != null) || (cardinal == 2 && SpatialNavigationLeft != null)
            : (cardinal == 1 && SpatialNavigationDown != null) || (cardinal == 3 && SpatialNavigationUp != null);
    }

    /// <summary>
    /// Keyboard counterpart to <see cref="IsSpatialNavigationOverridePressed(IGamePad)"/>.
    /// </summary>
    internal bool IsSpatialNavigationOverridePressedByKeyboard()
    {
        (GamepadNavigationMode mode, GraphicalUiElement? spatialRoot) = ResolveGamepadNavigationMode();
        return mode == Controls.GamepadNavigationMode.Spatial && spatialRoot != null &&
            IsOwnDirectionOverrideSelected(GetDigitalDirectionStateFromKeyCombos(ignoreMask: true));
    }

    // Only an override along the Slider suppresses its value change; on a horizontal one, an Up/Down override
    // firing on a diagonal leaves a held Left/Right acting on the Value exactly as it did before overrides won.
    private bool IsOwnDirectionOverrideSelected(DigitalDirectionState state)
    {
        return state.ShouldFire && (IsUsingUpAndDownForNavigation
            ? (state.Right && SpatialNavigationRight != null) || (state.Left && SpatialNavigationLeft != null)
            : (state.Down && SpatialNavigationDown != null) || (state.Up && SpatialNavigationUp != null));
    }

    // Zeroes the stick's horizontal axis when IsUsingLeftAndRightGamepadDirectionsForNavigation is
    // false, mirroring the same exclusion GetDigitalDirectionState applies to DPad left/right — a
    // control that reserves left/right for its own value (e.g. Slider) must not have a horizontal
    // stick push navigate focus away instead. The vertical axis follows IsUsingUpAndDownForNavigation.
    private (float x, float y) GetEffectiveStickPosition(IGamePad gamepad)
    {
        float x = IsUsingLeftAndRightGamepadDirectionsForNavigation ? gamepad.LeftStick.X : 0f;
        float y = IsUsingUpAndDownForNavigation ? gamepad.LeftStick.Y : 0f;
        return (x, y);
    }

    // Snaps a screen-space angle (0 = right, increasing clockwise) to whichever of the four
    // SpatialNavigation overrides is nearest, so an analog stick push can honor the same explicit
    // overrides a clean DPad press does.
    private FrameworkElement? GetCardinalOverride(float angleRadians)
    {
        float twoPi = MathF.PI * 2f;
        float normalized = ((angleRadians % twoPi) + twoPi) % twoPi;
        int cardinal = (int)MathF.Round(normalized / (MathF.PI / 2f)) % 4;

        return cardinal switch
        {
            0 => SpatialNavigationRight,
            1 => SpatialNavigationDown,
            2 => SpatialNavigationLeft,
            3 => SpatialNavigationUp,
            _ => null,
        };
    }

    private float? GetRequestedDirectionAngle(DigitalDirectionState state)
    {
        if (!state.ShouldFire)
        {
            return null;
        }

        float x = (state.Right ? 1f : 0f) - (state.Left ? 1f : 0f);
        float y = (state.Down ? 1f : 0f) - (state.Up ? 1f : 0f);
        return MathF.Atan2(y, x);
    }

    private float? TryGetRequestedDirectionAngle(IGamePad gamepad)
    {
        DigitalDirectionState state = GetDigitalDirectionState(gamepad);
        if (state.ShouldFire)
        {
            return GetRequestedDirectionAngle(state);
        }

        if (gamepad.LeftStick.RadialPushedRepeatRate())
        {
            (float stickX, float stickY) = GetEffectiveStickPosition(gamepad);
            if (stickX == 0f && stickY == 0f)
            {
                return null;
            }
            // AnalogStick.Y is math-convention (+1 = up); screen space is Y-down, so flip the sign.
            return MathF.Atan2(-stickY, stickX);
        }

        return null;
    }

    // Mirrors GetDigitalDirectionState(IGamePad) for the new keyboard arrow-key navigation path
    // (issue #4272): "held" comes from IsComboDown (KeyDown-based, the keyboard analogue of
    // ButtonDown) and "fired" from IsComboPushed (the same repeat-rate-aware check TabKeyCombos
    // already uses), so a held combo only triggers on its own push/repeat pulses. Right/Left reuse
    // IsUsingLeftAndRightGamepadDirectionsForNavigation -- the same flag a control like Slider
    // already sets false to keep Left/Right for its own value instead of navigation.
    private DigitalDirectionState GetDigitalDirectionStateFromKeyCombos(bool ignoreMask = false)
    {
        bool useLeftRight = ignoreMask || IsUsingLeftAndRightGamepadDirectionsForNavigation;
        bool useUpDown = ignoreMask || IsUsingUpAndDownForNavigation;
        bool right = useLeftRight && AnyComboDown(RightKeyCombos);
        bool left = useLeftRight && AnyComboDown(LeftKeyCombos);
        bool down = useUpDown && AnyComboDown(DownKeyCombos);
        bool up = useUpDown && AnyComboDown(UpKeyCombos);

        bool shouldFire =
            (right && AnyComboPushed(RightKeyCombos)) ||
            (left && AnyComboPushed(LeftKeyCombos)) ||
            (down && AnyComboPushed(DownKeyCombos)) ||
            (up && AnyComboPushed(UpKeyCombos));

        return new DigitalDirectionState(right, left, down, up, shouldFire);
    }

    private static bool AnyComboDown(List<KeyCombo> combos)
    {
        foreach (KeyCombo combo in combos)
        {
            if (combo.IsComboDown())
            {
                return true;
            }
        }
        return false;
    }

    private static bool AnyComboPushed(List<KeyCombo> combos)
    {
        foreach (KeyCombo combo in combos)
        {
            if (combo.IsComboPushed())
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Keyboard counterpart to <see cref="HandleGamepadNavigation(GamePadForNavigation)"/> (issue
    /// #4272): resolves the same <see cref="GamepadNavigationMode"/> and dispatches to
    /// <see cref="Gum.Forms.SpatialNavigationService"/> scoring (honoring
    /// <see cref="SpatialNavigationUp"/>-style overrides) or index-based <see cref="HandleTab(TabDirection, FrameworkElement?, bool)"/>,
    /// driven by <see cref="UpKeyCombos"/>/<see cref="DownKeyCombos"/>/<see cref="LeftKeyCombos"/>/
    /// <see cref="RightKeyCombos"/> instead of a gamepad's D-pad/stick. Called once per frame from
    /// <see cref="HandleKeyboardFocusUpdate"/>, for whichever element currently has focus.
    /// </summary>
    private void HandleKeyboardDirectionalNavigation()
    {
        (GamepadNavigationMode mode, GraphicalUiElement? spatialRoot) = ResolveGamepadNavigationMode();

        if (mode == Controls.GamepadNavigationMode.Spatial && spatialRoot != null)
        {
            FrameworkElement? explicitOverride = GetExplicitDirectionOverride(GetDigitalDirectionStateFromKeyCombos(ignoreMask: true));
            if (explicitOverride != null)
            {
                // See the matching self-reference guard in HandleGamepadSpatialNavigation.
                if (explicitOverride != this)
                {
                    MoveFocusTo(explicitOverride);
                }
                return;
            }

            DigitalDirectionState state = GetDigitalDirectionStateFromKeyCombos();
            float? angle = GetRequestedDirectionAngle(state);
            if (angle == null)
            {
                return;
            }

            NavigateSpatially(angle.Value, spatialRoot);
            return;
        }

        if ((IsUsingUpAndDownForNavigation && AnyComboPushed(DownKeyCombos)) ||
            (IsUsingLeftAndRightGamepadDirectionsForNavigation && AnyComboPushed(RightKeyCombos)))
        {
            this.HandleTab(TabDirection.Down, this, loop: true);
        }
        else if ((IsUsingUpAndDownForNavigation && AnyComboPushed(UpKeyCombos)) ||
            (IsUsingLeftAndRightGamepadDirectionsForNavigation && AnyComboPushed(LeftKeyCombos)))
        {
            this.HandleTab(TabDirection.Up, this, loop: true);
        }
    }
#endif

#if !FRB
    /// <summary>
    /// Returns whether the argument visual is the top-most (active) modal — the last visible direct
    /// child of <see cref="ModalRoot"/>. Tab focus is trapped within this element so that keyboard
    /// navigation cannot fall through to background modals, mirroring the way mouse input is routed
    /// only to the top-most modal.
    /// </summary>
    static bool IsTopMostModal(GraphicalUiElement? visual)
    {
        var modalRoot = ModalRoot;
        if (visual == null || modalRoot == null || visual.Parent != modalRoot)
        {
            return false;
        }

        var children = modalRoot.Children;
        if (children == null)
        {
            return false;
        }

        // The top-most modal is the last visible child, matching the input routing in
        // FormsUtilities which delivers cursor input only to that element.
        for (int i = children.Count - 1; i > -1; i--)
        {
            if (children[i].Visible)
            {
                return children[i] == visual;
            }
        }

        return false;
    }
#endif

    #endregion

    #region Updating State (visual appearance)

    /// <summary>
    /// Gets the state according to the element's current properties (such as whether it is enabled) and applies it
    /// to refresh the Visual's appearance.
    /// </summary>
    public virtual void UpdateState() { }

    /// <summary>
    /// Raised before <see cref="GraphicalUiElement.RefreshStyles"/> re-applies
    /// default states on this element's visual. Subscribers can capture runtime
    /// property values here that would otherwise be overwritten by state re-application.
    /// Fired from <see cref="SaveRuntimeProperties"/>; overrides of that method must
    /// call <c>base.SaveRuntimeProperties()</c> to keep this event firing.
    /// </summary>
    public event EventHandler? BeforeRefreshStyles;

    /// <summary>
    /// Raised after <see cref="GraphicalUiElement.RefreshStyles"/> re-applies default
    /// states. Subscribers can restore or override visual properties here.
    /// Fired from <see cref="ApplyRuntimeProperties"/>; overrides of that method must
    /// call <c>base.ApplyRuntimeProperties()</c> to keep this event firing.
    /// </summary>
    public event EventHandler? AfterRefreshStyles;

    /// <summary>
    /// Text a control received through its property or its no-translate method. RefreshStyles
    /// restores only this text; text authored on the Visual is re-applied from the Visual's
    /// state instead. Remembers the original value and whether it was translated, so a
    /// restore does not translate an already-translated string or translate no-translate text.
    /// </summary>
    internal struct CodeAssignedText
    {
        private string? _value;
        private bool _translate;
        private bool _isSet;

        public void Record(string? value, bool translate)
        {
            _value = value;
            _translate = translate;
            _isSet = true;
        }

        public void Clear()
        {
            _value = null;
            _translate = false;
            _isSet = false;
        }

        /// <summary>
        /// The control's displayed text: the text renderable's own text when the text component has one.
        /// A custom text component has no renderable to read back, so the recorded text is translated
        /// as its assignment was.
        /// </summary>
        public string? Read(GraphicalUiElement? textComponent)
        {
            if (textComponent?.RenderableComponent is global::RenderingLibrary.Graphics.IText coreText)
            {
                return coreText.RawText;
            }
            return _isSet && _translate ? TranslateAsTextAssignment(textComponent, _value) : _value;
        }

        /// <summary>
        /// The value a binding restores when it is cleared. The getter returns the translation, which the
        /// translating setter would translate again, so this is the key that was set, the key of text the
        /// Visual authored, or a <see cref="NoTranslateText"/> holding the displayed text when there is no key.
        /// </summary>
        public object? GetUnboundValue(GraphicalUiElement? textComponent)
        {
            if (global::Gum.Localization.LocalizationRuntimeState.Current == null)
            {
                return Read(textComponent);
            }
            if (_isSet)
            {
                return _translate ? _value : new NoTranslateText(_value);
            }
            // Text the Visual authored: the text component knows its own key.
            return textComponent is ILocalizedTextTarget localizedText
                ? localizedText.GetUnboundValue("Text", Read(textComponent))
                : new NoTranslateText(Read(textComponent));
        }

        /// <summary>Points the control at the text component it has now, which gets the text set in code.</summary>
        public void MoveTo(ref GraphicalUiElement? textComponent, GraphicalUiElement? found)
        {
            if (textComponent != found)
            {
                textComponent = found;
                Restore(found);
            }
        }

        public void Restore(GraphicalUiElement? textComponent)
        {
            if (_isSet && textComponent != null)
            {
                textComponent.SetProperty(_translate ? "Text" : "TextNoTranslate", _value);
            }
        }
    }

    /// <summary>
    /// The text an item in a list or menu shows for its object. A refresh or a hot reload writes the authored text over
    /// it, or replaces the text component; the text shown before is then written back.
    /// </summary>
    internal struct ShownItemText
    {
        private string? _text;
        private bool _isSet;
        private bool _isKept;

        public void Record(string? text)
        {
            _text = text;
            _isSet = true;
        }

        /// <summary>
        /// Remembers what is shown now, which code can have changed since <see cref="Record"/>. A refresh that starts
        /// inside another one keeps what the outer one remembered.
        /// </summary>
        public void Keep(global::RenderingLibrary.Graphics.IText? text)
        {
            if (_isSet && !_isKept && text != null)
            {
                _text = text.RawText;
            }
            _isKept = true;
        }

        public void PutBack(global::RenderingLibrary.Graphics.IText? text, bool isBound)
        {
            _isKept = false;
            if (_isSet && !isBound && text != null && text.RawText != _text)
            {
                text.RawText = _text;
            }
        }
    }

    /// <summary>
    /// A property whose setter translates: its recorded text, the text component it sets, and its
    /// no-translate method, so bindings capture and restore what was set rather than the translation.
    /// </summary>
    private protected readonly struct LocalizedTextProperty
    {
        public LocalizedTextProperty(CodeAssignedText text, GraphicalUiElement? textComponent, Action<string?> setNoTranslate)
        {
            Text = text;
            TextComponent = textComponent;
            SetNoTranslate = setNoTranslate;
        }

        public CodeAssignedText Text { get; }
        public GraphicalUiElement? TextComponent { get; }
        public Action<string?> SetNoTranslate { get; }
    }

    /// <summary>The localized text property named <paramref name="propertyName"/>, or null if it is not one.</summary>
    private protected virtual LocalizedTextProperty? GetLocalizedTextProperty(string propertyName) => null;

    object? ILocalizedTextTarget.GetUnboundValue(string propertyName, object? getterValue) =>
        GetLocalizedTextProperty(propertyName) is { } property
            ? property.Text.GetUnboundValue(property.TextComponent)
            : getterValue;

    bool ILocalizedTextTarget.TryRestoreUnboundValue(string propertyName, object? value)
    {
        if (value is NoTranslateText noTranslate && GetLocalizedTextProperty(propertyName) is { } property)
        {
            property.SetNoTranslate(noTranslate.Value);
            return true;
        }
        return false;
    }

    /// <summary>
    /// The text a "Text" assignment to <paramref name="textComponent"/> shows: a value containing markup is used
    /// as-is, a text component with LocalizeText false never translates, and anything else is translated.
    /// </summary>
    internal static string? TranslateAsTextAssignment(GraphicalUiElement? textComponent, string? text)
    {
        var localizationService = global::Gum.Localization.LocalizationRuntimeState.Current;
        if (localizationService == null || text == null || text.Contains("["))
        {
            return text;
        }

#if !FRB
        // LocalizeText lives on TextRuntime, which this project cannot see, so read it by name.
        // A component without the property is translated, as the Text assignment does. FRB has
        // no TextRuntime, and its Text assignment always translates.
        if (textComponent != null && textComponent.TryGetProperty("LocalizeText", out object? localizeText) && localizeText is false)
        {
            return text;
        }
#endif
        return localizationService.Translate(text);
    }

    #region Runtime Property Registration

    private interface IRuntimePropertyRegistration
    {
        void Save();
        void Restore();
    }

    private class LambdaRegistration<T> : IRuntimePropertyRegistration
    {
        private readonly Func<T> _getter;
        private readonly Action<T> _setter;
        private T? _savedValue;

        public LambdaRegistration(Func<T> getter, Action<T> setter)
        {
            _getter = getter;
            _setter = setter;
        }

        public void Save() => _savedValue = _getter();
        public void Restore() => _setter(_savedValue!);
    }

    private class ReflectionRegistration : IRuntimePropertyRegistration
    {
        private readonly object _target;
        private readonly System.Reflection.PropertyInfo _propertyInfo;
        private object? _savedValue;

        public ReflectionRegistration(
            object target,
            [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] Type targetType,
            string propertyName)
        {
            _target = target;
            _propertyInfo = targetType.GetProperty(propertyName)
                ?? throw new ArgumentException(
                    $"Property '{propertyName}' not found on type '{targetType.Name}'.");
        }

        public void Save() => _savedValue = _propertyInfo.GetValue(_target);
        public void Restore() => _propertyInfo.SetValue(_target, _savedValue);
    }

    private List<IRuntimePropertyRegistration>? _runtimePropertyRegistrations;

    /// <summary>
    /// Registers a property on the specified target for automatic preservation
    /// across <see cref="GraphicalUiElement.RefreshStyles"/> calls. The current
    /// value is captured before state re-application and restored afterward.
    /// </summary>
    [RequiresUnreferencedCode(
        "The property is resolved by name on the target's own type, so it may be removed under " +
        "PublishTrimmed if nothing else in the app references it. The GraphicalUiElement and " +
        "getter/setter overloads do not have this limitation.")]
    public void RegisterRuntimeProperty(object target, string propertyName)
    {
        _runtimePropertyRegistrations ??= new();
        _runtimePropertyRegistrations.Add(new ReflectionRegistration(target, target.GetType(), propertyName));
    }

    /// <summary>
    /// Registers a property on the specified visual for automatic preservation
    /// across <see cref="GraphicalUiElement.RefreshStyles"/> calls.
    /// </summary>
    public void RegisterRuntimeProperty(GraphicalUiElement target, string propertyName)
    {
        _runtimePropertyRegistrations ??= new();
        _runtimePropertyRegistrations.Add(new ReflectionRegistration(target, target.GetType(), propertyName));
    }

    /// <summary>
    /// Registers a property on this control for automatic preservation
    /// across <see cref="GraphicalUiElement.RefreshStyles"/> calls.
    /// </summary>
    public void RegisterRuntimeProperty(string propertyName)
    {
        _runtimePropertyRegistrations ??= new();
        _runtimePropertyRegistrations.Add(new ReflectionRegistration(this, GetType(), propertyName));
    }

    /// <summary>
    /// Registers a getter/setter pair for automatic preservation across
    /// <see cref="GraphicalUiElement.RefreshStyles"/> calls. Use this when the
    /// value to preserve is computed or not a simple reflected property.
    /// </summary>
    public void RegisterRuntimeProperty<T>(Func<T> getter, Action<T> setter)
    {
        _runtimePropertyRegistrations ??= new();
        _runtimePropertyRegistrations.Add(new LambdaRegistration<T>(getter, setter));
    }

    #endregion

    /// <summary>
    /// Saves runtime property values (such as text content and caret position)
    /// before <see cref="GraphicalUiElement.RefreshStyles"/> re-applies states.
    /// Override in controls whose runtime state is stored on the visual layer
    /// and would be lost during state re-application. Overrides must call
    /// <c>base.SaveRuntimeProperties()</c> so <see cref="BeforeRefreshStyles"/> fires
    /// and registered runtime properties are captured.
    /// </summary>
    public virtual void SaveRuntimeProperties()
    {
        if (_runtimePropertyRegistrations != null)
        {
            for (int i = 0; i < _runtimePropertyRegistrations.Count; i++)
            {
                _runtimePropertyRegistrations[i].Save();
            }
        }
        BeforeRefreshStyles?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Re-applies runtime property values (such as slider position or scroll offset)
    /// to the visual tree. Called by <see cref="GraphicalUiElement.RefreshStyles"/>
    /// after re-applying states, since state application may overwrite visual
    /// properties that were set programmatically at runtime. Overrides must call
    /// <c>base.ApplyRuntimeProperties()</c> so <see cref="AfterRefreshStyles"/> fires
    /// and registered runtime properties are restored.
    /// </summary>
    public virtual void ApplyRuntimeProperties()
    {
        if (_runtimePropertyRegistrations != null)
        {
            for (int i = 0; i < _runtimePropertyRegistrations.Count; i++)
            {
                _runtimePropertyRegistrations[i].Restore();
            }
        }
        AfterRefreshStyles?.Invoke(this, EventArgs.Empty);
    }

    // RefreshStyles writes the project's values over everything, including what this control wrote on its own parts and
    // what the player moved. A control that writes such values overrides these. A hot reload doesn't call them.
    // Values game code set on a visual are not kept (#8024, #9792).

    private GraphicalUiElement? _heldVisibility;

    internal void KeepOwnParts() => KeepOwnPartValues();

    internal void PutBackOwnParts()
    {
        try
        {
            PutBackOwnPartValues();
        }
        finally
        {
            GraphicalUiElement? held = _heldVisibility;
            _heldVisibility = null;
            held?.ReleaseVisibleChanged();
        }
    }

    /// <summary>
    /// Holds VisibleChanged of the one visual whose visibility this control puts back, so hiding it for a moment
    /// doesn't take its focus. Call from <see cref="KeepOwnPartValues"/>; it ends after <see cref="PutBackOwnPartValues"/>.
    /// </summary>
    private protected void HoldVisibility(GraphicalUiElement visual)
    {
        _heldVisibility = visual;
        visual.HoldVisibleChanged();
    }

    /// <summary>Remembers the values this control wrote, before the project's values go over them.</summary>
    private protected virtual void KeepOwnPartValues()
    {
        _draggedLayout?.Keep();
        if (StateOfOwnValue is { } own)
        {
            _ownState.Keep(Visual.GetAppliedState(own.Category));
        }
    }

    /// <summary>
    /// Writes the remembered values again, after the project's values. A value the project changed since stays
    /// (<see cref="ValueOverProject{T}"/>).
    /// </summary>
    private protected virtual void PutBackOwnPartValues()
    {
        // A visual with no element was not written to.
        if (Visual.ElementSave != null && StateOfOwnValue is { } own && _ownState.IsPutBackOver(Visual.GetAppliedState(own.Category)))
        {
            ApplyStateOfOwnValue();
            Visual.ReassertContainerOverrides(own.Category, own.State);
        }
        _draggedLayout?.PutBack();
    }

    /// <summary>
    /// The part this control keeps outside its visual, such as the drop-down of a ComboBox. Null for a control
    /// without one.
    /// </summary>
    internal virtual GraphicalUiElement? PartOutsideVisual => null;

    /// <summary>
    /// The state that draws a value this control holds, such as an orientation. Null for a control without one. The
    /// states of <see cref="UpdateState"/> don't belong here.
    /// </summary>
    private protected virtual (string Category, string State)? StateOfOwnValue => null;

    private ValueOverProject<string?> _ownState;

    private protected void ApplyStateOfOwnValue()
    {
        if (StateOfOwnValue is { } own)
        {
            _ownState.Written(Visual.GetAppliedState(own.Category), own.State, Visual, own.Category + "State");
            Visual.SetProperty(own.Category + "State", own.State);
        }
    }

    /// <summary>Places again what this control measures from the layout, once that is up to date.</summary>
    internal virtual void PlaceOwnPartsAgain() { }

#if !FRB
    // True while a refresh places an open popup again. The popup leaves its root for a moment, which is no reason for
    // Loaded, for losing focus or for a new place in the draw order.
    internal static bool IsPlacingPopupAgain { get; private set; }

    private protected static void PlacePopupAgain(GraphicalUiElement popup, Action place)
    {
        GraphicalUiElement? root = popup.Parent;
        int index = root?.Children.IndexOf(popup) ?? -1;
        bool wasPlacing = IsPlacingPopupAgain;
        IsPlacingPopupAgain = true;
        try
        {
            place();
            int newIndex = root?.Children.IndexOf(popup) ?? -1;
            if (newIndex > -1 && newIndex != index)
            {
                root!.Children.Move(newIndex, index);
            }
        }
        finally
        {
            IsPlacingPopupAgain = wasPlacing;
        }
    }
#endif

    private DraggedLayout? _draggedLayout;

    /// <summary>Remembers what a drag by the player changed on a visual since <paramref name="before"/>.</summary>
    private protected void RecordDrag(GraphicalUiElement? visual, VisualLayout before)
    {
        if (visual != null)
        {
            (_draggedLayout ??= new DraggedLayout()).Record(visual, before);
        }
    }

    internal readonly record struct VisualLayout(float X, float Y, float Width, float Height)
    {
        public static VisualLayout Of(GraphicalUiElement? visual) => visual == null
            ? default
            : new VisualLayout(visual.X, visual.Y, visual.Width, visual.Height);
    }

    /// <summary>
    /// A value that a control or the player wrote over the project's. A refresh puts it back only while it is still
    /// the current one and the project's value under it did not change.
    /// </summary>
    private protected struct ValueOverProject<T>
    {
        private bool _isWritten;
        private bool _isKept;
        // What the value was written over, and what the project gives it. They differ when game code set it in between.
        private T _before;
        private object? _project;

        public T Own { get; private set; }

        /// <summary>Call on every write, with the value that was there before and the variable it belongs to.</summary>
        public void Written(T before, T own, GraphicalUiElement visual, string variableName)
        {
            if (!_isWritten || !AreEqual(before, Own))
            {
                _before = before;
                _project = visual.FindProjectValue(variableName);
            }
            Own = own;
            _isWritten = true;
        }

        public void Keep(T current) => _isKept = _isWritten && AreEqual(current, Own);

        /// <summary>Whether <see cref="Own"/> goes over the value the refresh left.</summary>
        public bool IsPutBackOver(T refreshed)
        {
            if (!_isKept)
            {
                return false;
            }
            if (!AreEqual(refreshed, Own))
            {
                _isWritten = !DidProjectValueChange(refreshed, _before, _project);
                _before = refreshed;
                _project = null;
            }
            return _isWritten;
        }

        /// <summary>
        /// Whether the project now gives another value than it did when a control or the player wrote over it.
        /// <paramref name="refreshed"/> is what the project's values left on the visual,
        /// <paramref name="writtenOver"/> what was there before the write, and <paramref name="project"/> what
        /// <see cref="GraphicalUiElement.FindProjectValue"/> found then, null when it found nothing.
        /// </summary>
        private static bool DidProjectValueChange(T refreshed, T writtenOver, object? project) =>
            ProjectValueRule.DidChange(writtenOver, refreshed) && (project == null || ProjectValueRule.DidChange(project, refreshed));

        private static bool AreEqual(T first, T second) => EqualityComparer<T>.Default.Equals(first, second);
    }

    // The position and size values the player dragged. The visuals are held weakly: a Splitter's neighbors can be
    // replaced while the Splitter stays.
    private sealed class DraggedLayout
    {
        private sealed class Entry
        {
            public ValueOverProject<float> X, Y, Width, Height;
        }

        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<GraphicalUiElement, Entry> _entries = new();

        public void Record(GraphicalUiElement visual, VisualLayout before)
        {
            Entry entry = _entries.GetValue(visual, static _ => new Entry());
            if (visual.X != before.X) { entry.X.Written(before.X, visual.X, visual, "X"); }
            if (visual.Y != before.Y) { entry.Y.Written(before.Y, visual.Y, visual, "Y"); }
            if (visual.Width != before.Width) { entry.Width.Written(before.Width, visual.Width, visual, "Width"); }
            if (visual.Height != before.Height) { entry.Height.Written(before.Height, visual.Height, visual, "Height"); }
        }

        public void Keep()
        {
            foreach (KeyValuePair<GraphicalUiElement, Entry> pair in _entries)
            {
                pair.Value.X.Keep(pair.Key.X);
                pair.Value.Y.Keep(pair.Key.Y);
                pair.Value.Width.Keep(pair.Key.Width);
                pair.Value.Height.Keep(pair.Key.Height);
            }
        }

        public void PutBack()
        {
            foreach (KeyValuePair<GraphicalUiElement, Entry> pair in _entries)
            {
                if (pair.Value.X.IsPutBackOver(pair.Key.X)) { pair.Key.X = pair.Value.X.Own; }
                if (pair.Value.Y.IsPutBackOver(pair.Key.Y)) { pair.Key.Y = pair.Value.Y.Own; }
                if (pair.Value.Width.IsPutBackOver(pair.Key.Width)) { pair.Key.Width = pair.Value.Width.Own; }
                if (pair.Value.Height.IsPutBackOver(pair.Key.Height)) { pair.Key.Height = pair.Value.Height.Own; }
            }
        }
    }

    public void UpdateStateRecursively()
    {
        UpdateStateRecursively(this.Visual);
    }

    private static void UpdateStateRecursively(GraphicalUiElement gue)
    { 
        if(gue is InteractiveGue interactiveGue &&
            interactiveGue.FormsControlAsObject is FrameworkElement frameworkElement)
        {
            frameworkElement.UpdateState();
        }

        if (gue.Children != null)
        {
            foreach (var child in gue.Children)
            {
                UpdateStateRecursively(child);
            }
        }
    }


    [Obsolete("Use DisabledStateName")]
    public const string DisabledState = "Disabled";
    [Obsolete("Use DisabledFocusedStateName")]
    public const string DisabledFocusedState = "DisabledFocused";
    [Obsolete("Use EnabledStateName")]
    public const string EnabledState = "Enabled";
    [Obsolete("Use FocusedStateName")]
    public const string FocusedState = "Focused";
    [Obsolete("Use HighlightedStateName")]
    public const string HighlightedState = "Highlighted";
    [Obsolete("Use HighlightedFocusedStateName")]
    public const string HighlightedFocusedState = "HighlightedFocused";
    [Obsolete("Use PushedStateName")]
    public const string PushedState = "Pushed";

    public const string DisabledStateName = "Disabled";
    public const string DisabledFocusedStateName = "DisabledFocused";
    public const string EnabledStateName = "Enabled";
    public const string FocusedStateName = "Focused";
    public const string HighlightedStateName = "Highlighted";
    public const string HighlightedFocusedStateName = "HighlightedFocused";
    public const string PushedStateName = "Pushed";

    public const string SelectedStateName = "Selected";
    // New as of April 3, 2026
    public const string SelectedHighlightedStateName = "SelectedHighlighted";

    // These are used in ScrollBarVisual for the OrientationCategory
    public const string VerticalStateName = "Vertical";
    public const string HorizontalStateName = "Horizontal";

    /// <summary>
    /// The order in which the states of a Forms state category are listed, shared by every control,
    /// default visual and theme so the same states always appear in the same order. A category lists
    /// only the states it has, keeping their relative order here. Bare states come first, then every
    /// state with an "On" suffix, then "Off", then "Indeterminate", each group in the bare order.
    /// States not named here (Collapsed, Single, ...) belong to a single control and keep their place.
    /// </summary>
    public static IReadOnlyList<string> CanonicalStateOrder { get; } = CreateCanonicalStateOrder();

    private static IReadOnlyList<string> CreateCanonicalStateOrder()
    {
        string[] bareStates =
        {
            EnabledStateName,
            DisabledStateName,
            HighlightedStateName,
            PushedStateName,
            SelectedStateName,
            SelectedHighlightedStateName,
            "Unselected",
            HighlightedFocusedStateName,
            FocusedStateName,
            DisabledFocusedStateName
        };
        string[] suffixes = { "", "On", "Off", "Indeterminate" };
        return suffixes.SelectMany(suffix => bareStates.Select(state => state + suffix)).ToArray();
    }

    protected string GetDesiredState()
    {
        var cursor = MainCursor;

        // A render-only host (SkiaGum's GumService, headless SVG export) has no cursor by design,
        // so a pointer never hovers or pushes anything: only enabled/focused state applies.
        if (cursor == null)
        {
            if (IsEnabled == false)
            {
                return isFocused ? DisabledFocusedStateName : DisabledStateName;
            }
            return IsFocused ? FocusedStateName : EnabledStateName;
        }

        bool isPushInputHeldDown = GetIfPushInputIsHeld();

        var primaryDown = cursor.PrimaryDown;

        var isTouchScreen = cursor.LastInputDevice == InputDevice.TouchScreen;

        if (IsEnabled == false)
        {
            if (isFocused)
            {
                return DisabledFocusedStateName;
            }
            else
            {
                return DisabledStateName;
            }
        }
        else if (IsFocused)
        {
            if (cursor.WindowPushed == visual && primaryDown)
            {
                return PushedStateName;
            }
            else if (isPushInputHeldDown)
            {
                return PushedStateName;
            }
            // Even if the cursor is reported as being over the button, if the
            // cursor got its input from a touch screen then the cursor really isn't
            // over anything. Therefore, we only show the highlighted state if the cursor
            // is a physical on-screen cursor
            else if (GetIfIsOnThisOrChildVisual(cursor) &&
                !isTouchScreen)
            {
                return HighlightedFocusedStateName;
            }
            else
            {
                return FocusedStateName;
            }
        }
        else if (GetIfIsOnThisOrChildVisual(cursor))
        {
            if (cursor.WindowPushed == visual && primaryDown)
            {
                return PushedStateName;
            }
            // Even if the cursor is reported as being over the button, if the
            // cursor got its input from a touch screen then the cursor really isn't
            // over anything. Therefore, we only show the highlighted state if the cursor
            // is a physical on-screen cursor
            else if (!isTouchScreen && (cursor.WindowPushed == null || cursor.WindowPushed == visual))
            {
                return HighlightedStateName;
            }
            else
            {
                return EnabledStateName;
            }
        }
        else if (KeepsPushedStateWhenCursorLeaves && cursor.WindowPushed == visual && primaryDown)
        {
            // Grabbed, then dragged off. The cursor still owns this visual until release.
            return PushedStateName;
        }
        else
        {
            return EnabledStateName;
        }
    }

    /// <summary>
    /// Whether this control keeps its Pushed state while it is the cursor's pushed window with the
    /// primary button down, even after the cursor moves off it. False by default, so controls drop back
    /// to Enabled when the cursor leaves. Drag handles (slider and scroll bar thumbs) opt in.
    /// </summary>
    internal virtual bool KeepsPushedStateWhenCursorLeaves => false;

    /// <summary>
    /// Offered a value the project defines for a Forms property when the control is built, before the
    /// element that owns it has put its children in. Returns true when the control keeps the value to
    /// apply once it can, so the caller does not write it now.
    /// </summary>
    internal virtual bool TryDeferDesignDefault(string propertyName, object value) => false;

    protected virtual bool GetIfPushInputIsHeld() =>
        GetIfGamepadOrKeyboardPrimaryPushInputIsHeld();

    protected bool GetIfGamepadOrKeyboardPrimaryPushInputIsHeld()
    {
        bool isPushInputHeldDown = false;

        for (int i = 0; i < GamePadsForUiControl.Count; i++)
        {
            isPushInputHeldDown = isPushInputHeldDown || (GamePadsForUiControl[i].ButtonDown(GamepadButton.A));
        }

#if !FRB
        if (!isPushInputHeldDown)
        {
            for (int i = 0; i < KeyboardsForUiControl.Count; i++)
            {
                foreach (var combo in FrameworkElement.ClickCombos)
                {
                    if (combo.IsComboDown() && InteractiveGue.LastVisualPushed == this.Visual)
                    {
                        isPushInputHeldDown = true;
                        break;
                    }
                }
            }
        }
#endif
        return isPushInputHeldDown;
    }

    /// <summary>
    /// Applies a state from <see cref="GetDesiredState"/> (optionally with a suffix such as On) to the
    /// category. Visuals made before the Focused states lack them, so when the category has no such state
    /// the matching non-focused one is applied instead (FocusedOn becomes EnabledOn, HighlightedFocused
    /// becomes Highlighted, DisabledFocused becomes Disabled). A category without
    /// Highlighted gets the state it has without the cursor. <paramref name="statePropertyName"/> is
    /// the category name plus "State", passed in so the call allocates nothing.
    /// </summary>
    private protected void ApplyInteractionState(string categoryName, string statePropertyName, string stateName)
    {
        if (Visual.TryGetCategory(categoryName, out StateSaveCategory? category) &&
            !ContainsState(category, stateName))
        {
            if (stateName.StartsWith(FocusedStateName))
            {
                stateName = EnabledStateName + stateName.Substring(FocusedStateName.Length);
            }
            else
            {
                stateName = stateName.Replace(FocusedStateName, string.Empty);
            }
        }
        // A list has no look for the cursor over it, so it keeps the one it has without the cursor. A state that game
        // code added and applied stays.
        if (stateName == HighlightedStateName && category != null && !ContainsState(category, stateName)
            && Visual.GetAppliedState(categoryName) is null or EnabledStateName or FocusedStateName
                or DisabledStateName or DisabledFocusedStateName)
        {
            string withoutCursor = isFocused ? FocusedStateName : EnabledStateName;
            if (ContainsState(category, withoutCursor))
            {
                stateName = withoutCursor;
            }
        }
        Visual.SetProperty(statePropertyName, stateName);
    }

    private static bool ContainsState(StateSaveCategory category, string stateName)
    {
        foreach (StateSave state in category.States)
        {
            if (state.Name == stateName)
            {
                return true;
            }
        }
        return false;
    }

    protected string GetDesiredStateWithChecked(bool? isChecked)
    {
        var baseState = GetDesiredState();

        if (isChecked == true)
        {
            return baseState + "On";
        }
        else if (isChecked == false)
        {
            return baseState + "Off";
        }
        else
        {
            return baseState + "Indeterminate";
        }
    }


    private void HandleParentChanged(object? sender, GraphicalUiElement.ParentChangedEventArgs e)
    {
#if !FRB
        if (IsPlacingPopupAgain)
        {
            return;
        }
#endif
        var parentGue = Visual?.Parent as GraphicalUiElement;
        if (parentGue?.EffectiveManagers != null)
        {
            CallLoadedRecursively(Visual!);
        }
    }

    private void CallLoadedRecursively(GraphicalUiElement gue)
    {
        var frameworkElement = (gue as InteractiveGue)?.FormsControlAsObject as FrameworkElement;
        frameworkElement?.Loaded?.Invoke(this, EventArgs.Empty);

        foreach(var child in gue.Children)
        {
            CallLoadedRecursively(child);
        }
    }

#if FRB
    void HandleEnabledChanged(IWindow window)
#else
    void HandleEnabledChanged(object? sender, EventArgs args)
#endif
    {
        if (Visual != null)
        {
            this.IsEnabled = Visual.IsEnabled;
        }
    }

    #endregion

    public override string ToString()
    {
        return $"{this.Visual?.Name} ({this.GetType().Name})";
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    public bool IsDataBound(string propertyName) => PropertyRegistry.GetBindingExpression(propertyName) != null;

    // Item display text (UpdateToObject) never overwrites a text visual whose Text is bound,
    // on the visual itself or on the Forms control wrapping it. FRB's GraphicalUiElement binding
    // comes from Glue's embedded copy, so only the Forms-level check applies there.
    private protected static bool IsTextDataBound(GraphicalUiElement? textVisual)
    {
        if (textVisual == null)
        {
            return false;
        }
#if !FRB
        if (textVisual.IsDataBound("Text"))
        {
            return true;
        }
#endif
        return ((textVisual as InteractiveGue)?.FormsControlAsObject as FrameworkElement)?.IsDataBound("Text") == true;
    }

    // True while a BindingContext change is being relayed to this control's bindings, before
    // OnBindingContextChanged runs.
    bool _isRelayingBindingContextChange;

    /// <summary>
    /// True while a BindingContext change is relayed to the bindings of a selector (ListBox, ComboBox)
    /// whose SelectedObject and SelectedIndex are both bound. The selector holds its view-model pushes
    /// until <see cref="ApplySelectionBindingsAfterRebind"/>, because the new view model's two values
    /// can disagree and SelectedObject wins whatever the bind order (#7856).
    /// </summary>
    internal bool IsRebindingBothSelectionBindings =>
        _isRelayingBindingContextChange &&
        IsDataBound("SelectedObject") &&
        IsDataBound("SelectedIndex");

    /// <summary>
    /// Runs once a BindingContext change has reached every binding, before PropertyChanged and
    /// OnBindingContextChanged. Internal so a subclass overriding OnBindingContextChanged can't skip it.
    /// </summary>
    internal virtual void OnBindingContextRelayed() { }

    /// <summary>
    /// After a BindingContext change, re-applies the bound SelectedObject when SelectedIndex is also
    /// bound, so SelectedObject wins. Returns whether it did; the caller then pushes both values.
    /// </summary>
    internal bool ApplySelectionBindingsAfterRebind()
    {
        if (!IsDataBound("SelectedIndex") ||
            PropertyRegistry.GetBindingExpression("SelectedObject") is not NpcBindingExpression selectedObjectBinding)
        {
            return false;
        }

        selectedObjectBinding.RefreshTarget();
        return true;
    }
}
