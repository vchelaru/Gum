using Gum.Converters;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.RenderingLibrary;
using GumDataTypes.Variables;

using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Math;


using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.ComponentModel;
using ToolsUtilitiesStandard.Helpers;
using MathHelper = ToolsUtilitiesStandard.Helpers.MathHelper;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;
using Color = System.Drawing.Color;
using Rectangle = System.Drawing.Rectangle;
using Matrix = System.Numerics.Matrix4x4;
using GumRuntime;
using Gum.Collections;

#if FRB

using InteractiveGue = Gum.Wireframe.GraphicalUiElement;
#endif


#if !FRB
using Gum.StateAnimation.Runtime;
#endif

namespace Gum.Wireframe;

#region Enums

public enum MissingFileBehavior
{
    ConsumeSilently,
    ThrowException
}

public enum Anchor
{
    TopLeft,
    Top,
    TopRight,
    Left,
    Center,
    Right,
    BottomLeft,
    Bottom,
    BottomRight,
    CenterHorizontally,
    CenterVertically
}

public enum Dock
{
    Top,
    Left,
    Fill,
    Right,
    Bottom,
    FillHorizontally,
    FillVertically,
    SizeToChildren
}

#endregion

/// <summary>
/// The base object for all Gum runtime objects. It contains functionality for
/// setting variables, states, and performing layout. The GraphicalUiElement can
/// wrap an underlying rendering object.
/// GraphicalUiElements are also considered "Visuals" for Forms objects such as Button and TextBox.
/// </summary>
/// <remarks>
/// The type annotation makes the trimmer keep the public properties and methods of every derived runtime type,
/// including the ones the Gum tool generates. Binding and state application resolve properties by name through
/// reflection, and an event binding does the same with a method, so they would stop working if they were trimmed.
/// </remarks>
[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicMethods)]
public partial class GraphicalUiElement : IRenderableIpso, IVisible, INotifyPropertyChanged, IHasRenderableComponent, IDrawnBoundsRenderable, global::RenderingLibrary.IClipModeSource
{
    #region Enums/Internal Classes

    enum ChildType
    {
        Absolute = 1,
        Relative = 1 << 1,
        BothAbsoluteAndRelative = Absolute | Relative,
        StackedWrapped = 1 << 2,
        All = Absolute | Relative | StackedWrapped
    }

    class DirtyState
    {
        // Indicates situations where a parent should be updated. If None is specified, then only this object
        // is updated and its parent is not.
        public ParentUpdateType ParentUpdateType;
        public int ChildrenUpdateDepth;
        public XOrY? XOrY;
        public long LastDeferredInvalidationSession;
    }

    public enum ParentUpdateType
    {
        None = 0,
        IfParentStacks = 1,
        IfParentWidthHeightDependOnChildren = 2,
        IfParentIsAutoGrid = 4,
        IfParentHasRatioSizedChildren = 8,
        All = 16

    }

    #endregion

    #region Fields

    public static float GlobalFontScale = 1;

    private DirtyState? currentDirtyState;
    // The instance MakeDirty reuses for currentDirtyState; never shared with another element.
    private DirtyState? _spareDirtyState;
    private ParentUpdateType EffectiveDirtyStateParentUpdateType
    {
        get
        {
            // Every case is named, not just the ones this element's parent matches. Each is checked against the
            // real parent when the update runs, and the update climbs to ancestors with the same flags: an ancestor
            // that stacks, or is sized from its children, has to hear about a change that was skipped here even
            // when this element's own parent does neither (#6307).
            var toReturn = currentDirtyState?.ParentUpdateType ?? ParentUpdateType.None;

            return toReturn |
                ParentUpdateType.IfParentHasRatioSizedChildren |
                ParentUpdateType.IfParentStacks |
                ParentUpdateType.IfParentIsAutoGrid |
                ParentUpdateType.IfParentWidthHeightDependOnChildren;
        }
    }
    // Deferred font loading flag. Set to true when a font-related property is changed while
    // layout is suspended (see UpdateToFontValues). Cleared once the actual font load runs.
    // Two code paths consume this flag and perform the real load:
    //   1. WireframeObjectManager calls RootGue.UpdateFontRecursive() after IsAllLayoutSuspended = false.
    //   2. ResumeLayoutUpdateIfDirtyRecursive() calls UpdateFontRecursive() when instance-level
    //      suspension is lifted via ResumeLayout(recursive: true).
    // Both the direct setters and the set-by-string path defer for IsAllLayoutSuspended and
    // IsLayoutSuspended (#4567). UpdateLayout and a non-recursive ResumeLayout load the font too.
    bool isFontDirty = false;

    // Hidden descendants hold the layout they skipped, and the walk that gives it to them did not reach this
    // element's subtree: the element was shown while its own layout was suspended, or a walk from a shown
    // ancestor skipped it because the user suspended it. Its non-recursive resume runs the walk (#6316).
    bool resumeDescendantsOnResume = false;
    public bool IsFontDirty
    {
        get => isFontDirty;
        internal set
        {
            isFontDirty = value;
            if (value)
            {
                MarkLayoutInputChanged();
            }
        }
    }

    // True while the font properties are loaded into the contained text. The load wraps the text on its previous
    // font first (undoing oversampling does), so until it ends the text's font may not be the one the properties
    // name. Separate from isFontDirty, which would make a layout run by the load start the load again.
    internal bool IsLoadingFont { get; private set; }

    // Set true while UpdateLayout realizes a deferred font (see the isFontDirty flush in
    // UpdateLayout). While set, the font assignment in CustomSetPropertyOnRenderable skips the
    // UpdateLayout call it would otherwise make for RelativeToChildren text — the in-progress
    // layout pass already sizes the element, so that extra call would be redundant (and, because
    // a no-arg UpdateLayout requests a parent update, would re-enter the current pass). See #2999.
    internal static bool SuppressLayoutFromFontChange = false;

    /// <summary>
    /// While true, <c>CustomSetPropertyOnRenderable</c>'s font-value update (bitmap font
    /// resolution/regeneration, including KernSmith dropshadow baking) is skipped entirely on every
    /// font-property assignment (both the direct-setter and string <c>SetProperty</c> paths). Set by
    /// the tool's Variable Grid while a numeric drag-scrub is mid-gesture (<c>VariablePropertyCommitType
    /// .Intermediate</c>) so a continuous drag doesn't regenerate a font file per tick; cleared before
    /// the final committed <c>SetProperty</c> call so that one performs the real (and only) generation.
    /// Public (not internal, unlike the sibling flags above) because the tool code that sets it lives
    /// in the separate Gum.Presentation assembly.
    /// </summary>
    public static bool SuppressFontRegeneration = false;

    /// <summary>
    /// The total number of layout calls that have been performed since the application has started running.
    /// This value can be used as a rough indication of the layout cost and to measure whether efforts to reduce
    /// layout calls have been effective.
    /// </summary>
    public static int UpdateLayoutCallCount;
    public static int ChildrenUpdatingParentLayoutCalls;
    // Times a layout walked its parent's children looking for a Ratio size; a skipped layout must not (#8616).
    internal static int ParentRatioSiblingScanCount;

    // Elements checked for a deferred font load. Tests read it to prove a recursive resume checks each element once (#7732).
    internal static int FontCheckCount;

    // Work counters for tests and the layout benchmarks. Each counts a unit of work that UpdateLayoutCallCount
    // does not see.
    // Children placed again instead of laid out, because their earlier layout in the session changed nothing.
    internal static int PlaceOnlyVisitCount;
    // Children placed instead of laid out because nothing in them changed since their last layout.
    internal static int SubtreeReuseCount;
    // Siblings visited while a stack finds a row or column's size again after a child came in under it.
    internal static int RowColumnSiblingScanCount;
    // Siblings visited while a Ratio size works out the space and the ratios its siblings take.
    internal static int RatioSiblingVisitCount;
    // Elements RunWithAllLayoutSuspended recorded as having deferred work.
    internal static int DeferredLayoutRecordedCount;
    // Times RunWithAllLayoutSuspended ran the work it deferred.
    internal static int DeferredLayoutFlushCount;
    // Times a resume reached the point where LayoutResumed is raised, subscribed or not.
    internal static int LayoutResumedRaiseCount;

    // This used to be true until Jan 26, 2024, but it's
    // confusing for new users. Let's keep this off and document
    // how to use it (eventually).
    public static bool ShowLineRectangles = false;

    // to save on casting:
    protected IRenderableIpso? mContainedObjectAsIpso;
    protected IVisible? mContainedObjectAsIVisible;

    // Rendering and layout sizing of this element's own renderable only happen when it has one.
    // A GraphicalUiElement with no contained renderable (such as a Screen) never reaches them.
    IRenderableIpso RequiredContainedObject => mContainedObjectAsIpso ??
        throw new InvalidOperationException("This GraphicalUiElement has not had its visual set, so it has no renderable. " +
            "This can happen if a GraphicalUiElement was added as a child without its contained renderable having been set.");

    GraphicalUiElement? mWhatContainsThis;

    /// <summary>
    /// A flat list of all GraphicalUiElements contained by this element. For example, if this GraphicalUiElement
    /// is a Screen, this list is all GraphicalUielements for every instance contained regardless of hierarchy.
    /// </summary>
    List<GraphicalUiElement> mWhatThisContains = new List<GraphicalUiElement>();

    protected List<GraphicalUiElement> WhatThisContains => mWhatThisContains;

    Dictionary<string, string>? mExposedVariables;

    GeneralUnitType mXUnits;
    GeneralUnitType mYUnits;
    HorizontalAlignment mXOrigin;
    VerticalAlignment mYOrigin;
    DimensionUnitType mWidthUnit;
    DimensionUnitType mHeightUnit;

    protected ISystemManagers? mManagers;

    // hack for FRB:
    [Obsolete("Don't use this, it exists only for FRB")]
    public void ClearManagers() => mManagers = null;

    int mTextureTop;
    int mTextureLeft;
    int mTextureWidth;
    int mTextureHeight;
    bool mWrap;

    bool mWrapsChildren = false;
    bool mReversesChildren = false;
    // The longest stacked line the last children-based measure found, before padding.
    float _measuredLineWidth;
    float _measuredLineHeight;

    float mTextureWidthScale = 1;
    float mTextureHeightScale = 1;

    TextureAddress mTextureAddress;

    float mX;
    float mY;
    // Since these are protected, we can't change them to _width and _height 
    // FRB already uses mWidth and mHeight in its codegen
    protected float mWidth;
    protected float mHeight;
    float mRotation;

    GraphicalUiElement? _parent;
    bool _isSettingParent;

    protected bool mIsLayoutSuspended = false;
    public bool IsLayoutSuspended => mIsLayoutSuspended;

    // We need ThreadStatic in case screens are being loaded
    // in the background - we don't want to interrupt the foreground
    // layout behavior.
    [ThreadStatic]
    public static bool IsAllLayoutSuspended = false;

    // A build may point these at a set shared by every visual built from the same element
    // (AddStatesAndCategoriesRecursivelyToGue); the public getters copy it before handing it out.
    internal Dictionary<string, Gum.DataTypes.Variables.StateSave>? mStates;
    internal Dictionary<string, Gum.DataTypes.Variables.StateSaveCategory>? mCategories;
    internal bool _statesAndCategoriesShared;

    public Dictionary<string, Gum.DataTypes.Variables.StateSave> States
    {
        get
        {
            UnshareStatesAndCategories();
            return mStates ??= new Dictionary<string, DataTypes.Variables.StateSave>();
        }
    }

    // This needs to be made public so that individual Forms objects can be customized:
    public Dictionary<string, Gum.DataTypes.Variables.StateSaveCategory> Categories
    {
        get
        {
            UnshareStatesAndCategories();
            return mCategories ??= new Dictionary<string, Gum.DataTypes.Variables.StateSaveCategory>();
        }
    }

    void UnshareStatesAndCategories()
    {
        if (_statesAndCategoriesShared)
        {
            _statesAndCategoriesShared = false;
            mStates = mStates == null ? null : new Dictionary<string, StateSave>(mStates);
            mCategories = mCategories == null ? null : new Dictionary<string, StateSaveCategory>(mCategories);
        }
    }

    // The state last applied in each category through SetProperty("<Category>State", name) or
    // ApplyState(category, name). A hot reload re-applies the new default state, which overwrites
    // what a categorical state set; this is how it puts the visual back into that state (#6855).
    // Null until a categorical state is applied, so a visual that never uses one pays nothing.
    Dictionary<string, string>? _appliedCategoryStates;

    // the row or column index when anobject is sorted.
    // This is used by the stacking logic to properly sort objects
    public int StackedRowOrColumnIndex { get; set; } = -1;

    // Cached index of this element within its parent's Children list.
    // Set by UpdateChildren before each child's UpdateLayout call to avoid
    // an O(n) IndexOf lookup in GetWhatToStackAfter. A value of -1 means
    // unset; GetWhatToStackAfter will fall back to IndexOf in that case.
    private int _cachedSiblingIndex = -1;

    // The size of the wrapped line this was last positioned in, when its cross-axis position is
    // measured from that line (#5802); NaN otherwise. A line's size is final only after its last
    // child is measured, so the parent repositions this child when the line ends up a different size.
    private float _wrappedLineSizeUsedForPosition = float.NaN;

    // The cross-axis start of the wrapped line this was last positioned in, unflipped.
    private float _wrappedLineStart;

    // null by default, non-null if an object uses
    // stacked layout for its children.
    public List<float>? StackedRowOrColumnDimensions { get; private set; }

    // Custom variables that arrived before this had a Forms control to receive them.
    // See TrySetCustomVariableOnFormsControl.
    private Dictionary<string, object?>? _pendingCustomVariables;
    #endregion


    #region Events

    // It's possible that a size change could result in a layout which 
    // results in a further size change. This recursive call of size changes
    // could happen indefinitely so we only want to do this one time.
    // This prevents the size change from happening over and over:
    bool isInSizeChange;
    /// <summary>
    /// Event raised whenever this instance's absolute size changes. This size change can occur by a direct value being
    /// set (such as Width or WidthUnits), or by an indirect value changing, such as if a Parent is resized and if
    /// this uses a WidthUnits depending on the parent.
    /// </summary>
    public event EventHandler? SizeChanged;
    public event EventHandler? PositionChanged;
    public event EventHandler? VisibleChanged;

    /// <summary>
    /// Raised after this element and its descendants have been given the layout they skipped while
    /// hidden or suspended (for example when this element or an ancestor is shown). Lets a control
    /// finish work that needed a laid-out subtree, such as scrolling an item into view.
    /// </summary>
    internal event EventHandler? LayoutResumed;
    public event EventHandler<ParentChangedEventArgs>? ParentChanged;

    public class ParentChangedEventArgs
    {
        public IRenderableIpso? OldValue { get; set; }
        public IRenderableIpso? NewValue { get; set; }
    };

    public event PropertyChangedEventHandler? PropertyChanged;
    protected virtual void NotifyPropertyChanged([System.Runtime.CompilerServices.CallerMemberName] string propertyName = null!)
    {
        // Every typed setter that raises PropertyChanged also updates the variable references that read it.
        if (MayHaveReferenceAudience && HasReferenceRowsToNotify())
        {
            ReportTypedPropertyChanged(propertyName);
            ReportColorChannels(propertyName);
        }

        if (PropertyChanged != null)
        {
            PropertyChanged(this, GetPropertyChangedEventArgs(propertyName));
        }
    }

    // PropertyChangedEventArgs is immutable, so one instance per property name serves every raise (#8675).
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, PropertyChangedEventArgs>
        propertyChangedEventArgsByName = new();

    private static PropertyChangedEventArgs GetPropertyChangedEventArgs(string? propertyName) =>
        propertyName == null
            ? new PropertyChangedEventArgs(null)
            : propertyChangedEventArgsByName.GetOrAdd(propertyName, static name => new PropertyChangedEventArgs(name));

    /// <summary>
    /// Raises <see cref="PropertyChanged"/> without reporting to variable references. For a color channel
    /// setter that assigns its color, which already reported the channel.
    /// </summary>
    private protected void RaisePropertyChangedEvent([System.Runtime.CompilerServices.CallerMemberName] string propertyName = null!)
    {
        PropertyChanged?.Invoke(this, GetPropertyChangedEventArgs(propertyName));
    }

    // A color is its channels: assigning Color changes Red, Green, Blue and Alpha, which are variables, so the
    // references that read a channel must follow a color assigned in code (#6410). The same holds for the
    // shape and text colors whose channels are prefixed (FillColor: FillRed, ...). The names are literals so a
    // color set builds no strings (#8218).
    private void ReportColorChannels(string propertyName)
    {
        switch (propertyName)
        {
            case "FillColor":
                ReportChannels("FillRed", "FillGreen", "FillBlue", "FillAlpha");
                break;
            case "StrokeColor":
                ReportChannels("StrokeRed", "StrokeGreen", "StrokeBlue", "StrokeAlpha");
                break;
            case "DropshadowColor":
                ReportChannels("DropshadowRed", "DropshadowGreen", "DropshadowBlue", "DropshadowAlpha");
                break;
            case "Color":
                ReportChannels("Red", "Green", "Blue", "Alpha");
                break;
            case "Color1":
                ReportChannels("Red1", "Green1", "Blue1", "Alpha1");
                break;
            case "Color2":
                ReportChannels("Red2", "Green2", "Blue2", "Alpha2");
                break;
        }
    }

    private void ReportChannels(string red, string green, string blue, string alpha)
    {
        ReportTypedPropertyChanged(red);
        ReportTypedPropertyChanged(green);
        ReportTypedPropertyChanged(blue);
        ReportTypedPropertyChanged(alpha);
    }

    public static Action<IText, GraphicalUiElement>? UpdateFontFromProperties;
    public static Action<GraphicalUiElement>? ThrowExceptionsForMissingFiles;
    public static Action<IRenderableIpso, ISystemManagers>? RemoveRenderableFromManagers;
    public static Action<IRenderableIpso, ISystemManagers, Layer?>? AddRenderableToManagers;
    public static Action<string, GraphicalUiElement>? ApplyMarkup;

    /// <summary>
    /// Applies constant RGBA pixel data (width*height*4 bytes) to the sprite renderable of the target
    /// as a texture shared/cached under the given key. For backgrounds identical across every instance
    /// (e.g. a color picker hue bar). Assigned per rendering backend; null on backends that don't support it.
    /// </summary>
    public static Action<GraphicalUiElement, string, byte[], int, int>? ApplyCachedTextureFromPixelData;

    /// <summary>
    /// Applies changing RGBA pixel data (width*height*4 bytes) to the sprite renderable of the target
    /// using a texture pooled per owner (second argument). Pooled textures whose owner has detached from
    /// the visual tree are reclaimed when they have the requested width and height (a different size gets its
    /// own texture), so repeated create/destroy cycles reuse a bounded set. For per-instance
    /// procedural backgrounds (e.g. a color picker saturation/value square). Assigned per rendering backend.
    /// </summary>
    public static Action<GraphicalUiElement, GraphicalUiElement, byte[], int, int>? ApplyPooledTextureFromPixelData;

    // bool return: whether the assignment was actually handled, so SetProperty can fall back to
    // TrySetCustomVariableOnThis when nothing along this dispatch claims the name (issue #4891).
    public static Func<IRenderableIpso, GraphicalUiElement, string, object?, bool> SetPropertyOnRenderable =
        // This is the default fallback to make Gum work. Specific rendering libraries can change this to provide
        // better performance.
        SetPropertyThroughReflection;

    public static Func<IRenderable, IRenderable>? CloneRenderableFunction;

    /// <summary>
    /// Resolves the popup and modal root containers used when showing a popup (for example a
    /// ComboBox or MenuItem dropdown), keyed off the element being shown. When null, callers
    /// fall back to their own default global popup/modal roots. Override this to support
    /// multiple popup/modal root pairs, for example one pair per camera/viewport in a host
    /// that embeds several independent Gum viewports.
    /// A resolved root only receives content — it is the caller's responsibility to also add
    /// it to whatever list drives input dispatch (the same mechanism used for any other root).
    /// To also opt into Gum's automatic z-order raising, canvas sizing, and modal-exclusivity
    /// handling for a resolved pair (the behavior Gum's input loop otherwise only applies to the
    /// global default popup/modal roots), register the pair in
    /// FrameworkElement.AdditionalPopupRootPairs — see that property's docs for the canvas-sizing
    /// tradeoff a per-camera root should consider before opting in.
    /// </summary>
    public static Func<GraphicalUiElement, (InteractiveGue popup, InteractiveGue modal)>? ResolvePopupRoots;


    #endregion

    #region Constructor / Clone

    public GraphicalUiElement()
        : this(null, null)
    {
    }

    public GraphicalUiElement(IRenderable? containedObject, GraphicalUiElement? whatContainsThis = null)
    {
        // Free with one service. With two or more, remembers which service the element was built under so
        // adding it to another service's tree can be caught.
        GumContext.StampIfMultipleLive(this);

        mIsLayoutSuspended = true;
        // The same record the Width and Height setters leave on a suspended element, without their layout calls.
        mWidth = 32;
        mHeight = 32;
        MakeDirty(ParentUpdateType.IfParentWidthHeightDependOnChildren | ParentUpdateType.IfParentStacks |
            ParentUpdateType.IfParentHasRatioSizedChildren, FullUpdateDepth, xOrY: null);
#if FULL_DIAGNOSTICS
        if (containedObject is GraphicalUiElement)
        {
            throw new InvalidOperationException("GraphicalUiElements cannot contain other GraphicalUiElements as their renderable. " +
                $"The contained object should be a renderable, such as a (platform specific) Sprite or Text. " +
                $"It cannot be {containedObject.GetType()}");
        }
#endif
        SetContainedObject(containedObject);

        mWhatContainsThis = whatContainsThis;
        if (mWhatContainsThis != null)
        {
            mWhatContainsThis.mWhatThisContains.Add(this);

            // I don't think we want to do this. 
            if (mWhatContainsThis.mContainedObjectAsIpso != null)
            {
                this.Parent = mWhatContainsThis;
            }
            else
            {
                // Setting Parent refreshes the inherited snap; a container with no renderable is the effective parent.
                RefreshEffectiveSnap();
            }
        }

        mIsLayoutSuspended = false;
        // This is a bit of a hack to support GraphicalUiElement.IWindow.
        // This isn't needed in MonoGame:
        OnConstructor();
    }

    partial void OnConstructor();

    // Instances held through ElementGueContainingThis while this element had no renderable are not
    // reparented when a renderable is assigned here: they keep a null Parent, stay out of Children,
    // and keep laying out against the canvas. This is intended (#5772). Only code-only construction
    // reaches this; project load, generated code and FRB all assign the renderable before instances.
    public void SetContainedObject(IRenderable? containedObject)
    {
        if (containedObject == this)
        {
            throw new ArgumentException("The argument containedObject cannot be 'this'");
        }

        InvalidateSubtreeCaches();
        // Only a link to this element is cut: a clone starts with its source's renderable here, still linked to the source.
        if (mContainedObjectAsIpso is ILayoutInputRenderable previousLayoutInput && previousLayoutInput != containedObject
            && previousLayoutInput.LayoutInputChanged?.Target == this)
        {
            previousLayoutInput.LayoutInputChanged = null;
        }
        mContainedObjectAsIpso = containedObject as IRenderableIpso;
        if (containedObject is ILayoutInputRenderable layoutInput)
        {
            layoutInput.LayoutInputChanged = _markLayoutInputChangedAction ??= MarkLayoutInputChanged;
        }

        if (containedObject is IAnimationChainRenderable chainRenderable)
        {
            chainRenderable.SetChainAnimationEnabledCallback(_invalidateSubtreeCachesAction ??= InvalidateSubtreeCaches);
        }

        if (mContainedObjectAsIpso == null)
        {
            _childrenWrapper = GraphicalUiElementCollection.Empty;
        }
        else
        {
            _childrenWrapper = new GraphicalUiElementCollection(mContainedObjectAsIpso.Children);
            _childrenWrapper.CollectionChanged += HandleCollectionChanged;
        }

        mContainedObjectAsIVisible = containedObject as IVisible;

        if (mContainedObjectAsIpso != null)
        {
            mContainedObjectAsIpso.Name ??= name;
            name = mContainedObjectAsIpso.Name;
        }

        // in case this had been changed before the Text was assigned, or in case the text
        // default differs.
        if (containedObject is IText asText)
        {
            asText.TextOverflowVerticalMode = this.TextOverflowVerticalMode;
        }

        OnContainedObjectSet(containedObject);

        if (containedObject != null)
        {
            UpdateLayout();
        }
    }

    /// <summary>
    /// Called by <see cref="SetContainedObject"/>, including from <see cref="Clone"/>, once
    /// <paramref name="containedObject"/> is this element's renderable and before layout runs.
    /// </summary>
    /// <param name="containedObject">The new renderable, or null.</param>
    protected virtual void OnContainedObjectSet(IRenderable? containedObject)
    {
    }

    public virtual void CreateChildrenRecursively(ElementSave elementSave, ISystemManagers systemManagers)
    {
        bool isScreen = elementSave is ScreenSave;

        foreach (var instance in elementSave.Instances)
        {
            var childGue = instance.ToGraphicalUiElement(systemManagers);

            if (childGue != null)
            {
                // As of November 22, 2024 we now add children
                // to Screen GraphicalUiElements to make Entities
                // and Screens consistent.
                if (!isScreen || this.Children != null)
                {
                    childGue.Parent = this;
                }
                childGue.ElementGueContainingThis = this;
            }
        }
    }

    /// <summary>
    /// Creates a copy of this element. The clone starts detached, with no children or parent. It gets its
    /// own copies of this element's property bindings, built from each binding's path and format, but not
    /// this element's <see cref="BindingContext"/>, so whoever places the clone supplies its context.
    /// </summary>
    public virtual GraphicalUiElement Clone()
    {

        IRenderable? clonedRenderable = (this.mContainedObjectAsIpso as ICloneable)?.Clone() as IRenderable;

        if (clonedRenderable == null)
        {
            if (CloneRenderableFunction == null)
            {
                throw new InvalidOperationException($"{this.mContainedObjectAsIpso?.GetType()} needs to implement ICloneable or " +
                    $"GraphicalUiElement.CloneRenderableFunction must be set before calling clone");
            }
            clonedRenderable = this.mContainedObjectAsIpso == null
                ? null
                : GraphicalUiElement.CloneRenderableFunction(this.mContainedObjectAsIpso);
        }

        GraphicalUiElement newClone = (GraphicalUiElement)this.MemberwiseClone();

        // MemberwiseClone copies the source's place in the hierarchy. The clone starts detached
        // with no children, matching the renderable clones: otherwise layout parents the clone's
        // renderable to the source's parent, and assigning that parent is a no-op.
        newClone._parent = null;
        newClone.mWhatContainsThis = null;
        newClone.mWhatThisContains = new List<GraphicalUiElement>();
        // Detached, the clone has no parent to inherit the snap from. Cloned children inherit when added.
        newClone._effectiveSnapLayoutToWholePixels = _snapLayoutToWholePixels ?? _snapLayoutToWholePixelsFromProject;
        // The source's managers and layer describe where the source was added. Keeping them makes
        // AddToManagers treat the clone as already added, so it never reaches a layer.
        newClone.mManagers = null;
        newClone.mLayer = null;
        // Skip-cache state and the controller belong to the source: the clone starts not idle and builds its own.
        newClone._isIdle = false;
        newClone._isIdleWhileHidden = false;
        // The source's place in a global-suspension flush list (#6736) is not the clone's.
        newClone.isListedAsGloballyDeferred = false;
        newClone._subtreeEventsState = 0;
        newClone._invalidateSubtreeCachesAction = null;
        newClone._markLayoutInputChangedAction = null;
#if !FRB
        newClone._animationController = null;
#endif
        newClone.SetContainedObject(clonedRenderable);
        // Per-instance state gets its own copy, so changes to one element can't reach the other.
        // The clone keeps the source's pending layout, definitions and pending Forms values; the
        // scratch sets and row sizes are only meaningful mid-layout or for its own children.
        newClone.currentDirtyState = currentDirtyState == null ? null : new DirtyState
        {
            ParentUpdateType = currentDirtyState.ParentUpdateType,
            ChildrenUpdateDepth = currentDirtyState.ChildrenUpdateDepth,
            XOrY = currentDirtyState.XOrY
        };
        newClone._spareDirtyState = newClone.currentDirtyState;
        newClone.fullyUpdatedChildren = null;
        newClone.statesInStack = null;
        newClone.StackedRowOrColumnDimensions = null;
        // Layout bookkeeping of the source's own layouts, not the clone's.
        newClone._firstAppendedIndex = -1;
        newClone._appendWalk = AppendWalk.None;
        newClone._settledAppendWalk = AppendWalk.None;
        newClone._lastResumeWalk = 0;
        newClone._settledPlacementVersion = 0;
        newClone._settledStackedEnd = 0;
        newClone._settledRowSize = 0;
        newClone._placementInputs = null;
        newClone._lastLaidOutSession = 0;
        newClone._lastLayoutChangedNothing = false;
        newClone._settledSession = -1;
        newClone._subtreeLayoutClean = false;
        newClone._cleanEpoch = 0;
        newClone._settledParentRotation = 0;
        newClone._settledParentFlipHorizontal = false;
        newClone._rowColumnPassSession = -1;
        newClone._rowColumnPassChild = null;
        newClone._ratioSiblingTotals = null;
        newClone._pendingCustomVariables = _pendingCustomVariables == null
            ? null
            : new Dictionary<string, object?>(_pendingCustomVariables);
        newClone._projectFormsValues = _projectFormsValues == null
            ? null
            : new Dictionary<string, ProjectFormsValue>(_projectFormsValues);
        newClone._referenceInputs = _referenceInputs == null
            ? null
            : new Dictionary<string, object?>(_referenceInputs);
        newClone.mExposedVariables = mExposedVariables == null ? null : new Dictionary<string, string>(mExposedVariables);
        newClone.mStates = mStates == null ? null : new Dictionary<string, StateSave>(mStates);
        newClone.mCategories = mCategories == null ? null : new Dictionary<string, StateSaveCategory>(mCategories);
        newClone._statesAndCategoriesShared = false;
        newClone._appliedCategoryStates = _appliedCategoryStates == null
            ? null
            : new Dictionary<string, string>(_appliedCategoryStates);
        newClone._settledDefaultPicks = _settledDefaultPicks == null
            ? null
            : new HashSet<string>(_settledDefaultPicks);
        newClone._buildTimeCategoryStates = _buildTimeCategoryStates == null
            ? null
            : new HashSet<string>(_buildTimeCategoryStates);
        newClone._pickedReferenceStates = _pickedReferenceStates == null
            ? null
            : new List<KeyValuePair<string, string>>(_pickedReferenceStates);
#if !FRB
        newClone.Animations = Animations == null ? null : new List<AnimationRuntime>(Animations);
        newClone.AnimationsFromProject = AnimationsFromProject == null
            ? null
            : new List<AnimationRuntime>(AnimationsFromProject);
#endif
        // The copied handlers belong to whoever subscribed to the source (its binding handler, its
        // Forms control, user code), so raising them on the clone would act on the source. Re-run
        // the constructor's per-instance wiring so the clone's own binding handler is the only subscriber.
        newClone.SizeChanged = null;
        newClone.PositionChanged = null;
        newClone.VisibleChanged = null;
        newClone.LayoutResumed = null;
        newClone._contentWatch = null;
        newClone._visibleChangeHold = VisibleChangeHold.None;
        newClone.ParentChanged = null;
        newClone.PropertyChanged = null;
        newClone.ResetBindingStateForClone();
        newClone.OnConstructor();
        return newClone;
    }

    partial void ResetBindingStateForClone();

    #endregion

    public override string ToString()
    {
        if (string.IsNullOrEmpty(Name))
        {
            return GetType().Name;
        }
        else
        {
            return Name;
        }
    }

}

#region GraphicalUiElementExtensions
public static class GraphicalUiElementExtensions
{
    #region State Lookup Extensions

    /// <summary>
    /// Attempts to resolve a state by its bare name, mirroring the lookup
    /// <see cref="GraphicalUiElement.ApplyState(string)"/> uses: first the element's uncategorized
    /// <see cref="GraphicalUiElement.States"/>, then every <see cref="GraphicalUiElement.Categories"/>
    /// category's own states. Unlike <c>ApplyState(string)</c> (which applies every same-named match
    /// it finds across categories), this returns only the first match - the right semantics for a
    /// single lookup rather than an apply-everything call.
    /// </summary>
    public static bool TryGetStateByName(this GraphicalUiElement graphicalUiElement, string name,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Gum.DataTypes.Variables.StateSave? state)
    {
        if (graphicalUiElement.mStates?.TryGetValue(name, out state) == true)
        {
            return true;
        }

        foreach (var category in (graphicalUiElement.mCategories ?? GraphicalUiElement.EmptyCategories).Values)
        {
            state = category.States.FindByName(name);
            if (state != null)
            {
                return true;
            }
        }

        state = null;
        return false;
    }

    #endregion

    #region Animation Extensions
#if !FRB

    /// <summary>
    /// Sets variables on the argument GraphicalUiElement from the animation at the specified index based on the given time.
    /// </summary>
    /// <param name="graphicalUiElement">The GraphicalUiElement on which to apply the animation.</param>
    /// <param name="index">The index of the animation to apply.</param>
    /// <param name="timeInSeconds">The elapsed time since the animation started, in seconds.</param>
    public static void ApplyAnimation(this GraphicalUiElement graphicalUiElement, int index, double timeInSeconds)
    {
        var animation = graphicalUiElement.GetAnimation(index);
        if (animation == null)
        {
            throw new ArgumentException(BuildMissingAnimationMessage(graphicalUiElement, index), nameof(index));
        }
        graphicalUiElement.ApplyAnimation(animation, timeInSeconds);
    }

    /// <summary>
    /// Sets variables on the argument GraphicalUiElement from the animation with the specified name based on the given time.
    /// </summary>
    /// <param name="graphicalUiElement">The GraphicalUiElement on which to apply the animation.</param>
    /// <param name="name">The name of the animation to apply.</param>
    /// <param name="timeInSeconds">The elapsed time since the animation started, in seconds.</param>
    public static void ApplyAnimation(this GraphicalUiElement graphicalUiElement, string name, double timeInSeconds)
    {
        var animation = graphicalUiElement.GetAnimation(name);
        if (animation == null)
        {
            throw new ArgumentException(BuildMissingAnimationMessage(graphicalUiElement, name), nameof(name));
        }
        graphicalUiElement.ApplyAnimation(animation, timeInSeconds);
    }

    /// <summary>
    /// Sets variables on the argument GraphicalUiElement from the specified AnimationRuntime based on the given time.
    /// </summary>
    /// <param name="graphicalUiElement">The GraphicalUiElement on which to apply the animation</param>
    /// <param name="animation">The AnimationRuntime object to apply</param>
    /// <param name="timeInSeconds">The elapesd time since the animation started, in seconds.</param>
    /// <exception cref="ArgumentNullException">Thrown when animation is null.</exception>
    public static void ApplyAnimation(this GraphicalUiElement graphicalUiElement, AnimationRuntime animation, double timeInSeconds)
    {
        if (animation != null)
        {
            animation.ApplyAtTimeTo(timeInSeconds, graphicalUiElement);
        }
        else
        {
            throw new ArgumentNullException(nameof(animation), "the AnimationRuntime cannot be null");
        }
    }

    /// <summary>
    /// Starts playing the animation at the specified index.
    /// </summary>
    /// <param name="graphicalUiElement">The GraphicalUiElement on which to play the animation.</param>
    /// <param name="index">The index of the animation to play.</param>
    public static void PlayAnimation(this GraphicalUiElement graphicalUiElement, int index)
    {
        var animation = graphicalUiElement.GetAnimation(index);
        if (animation == null)
        {
            throw new ArgumentException(BuildMissingAnimationMessage(graphicalUiElement, index), nameof(index));
        }
        graphicalUiElement.PlayAnimation(animation);
    }

    /// <summary>
    /// Starts playing the animation with the specified name.
    /// </summary>
    /// <param name="graphicalUiElement">The GraphicalUiElement on which to play the animation.</param>
    /// <param name="name">The name of the animation to play.</param>
    public static void PlayAnimation(this GraphicalUiElement graphicalUiElement, string name)
    {
        var animation = graphicalUiElement.GetAnimation(name);
        if (animation == null)
        {
            throw new ArgumentException(BuildMissingAnimationMessage(graphicalUiElement, name), nameof(name));
        }
        graphicalUiElement.PlayAnimation(animation);
    }

    /// <summary>
    /// Builds the message for a null animation passed to <c>PlayAnimation</c>, which usually comes from a
    /// <c>GetAnimation</c> lookup (including generated animation fields) that found nothing.
    /// </summary>
    internal static string BuildNullAnimationMessage(GraphicalUiElement graphicalUiElement)
    {
        if (graphicalUiElement.Animations == null)
        {
            return "The animation to play is null. " + BuildNoAnimationsLoadedMessage(graphicalUiElement);
        }

        var elementName = (graphicalUiElement.Tag as ElementSave)?.Name;
        var elementSuffix = elementName != null ? $" for element '{elementName}'" : "";
        return $"The animation to play is null. GetAnimation did not find it{elementSuffix}; check the animation name.";
    }

    private static string BuildMissingAnimationMessage(GraphicalUiElement graphicalUiElement, object searchKey)
    {
        var elementName = (graphicalUiElement.Tag as ElementSave)?.Name;
        var elementSuffix = elementName != null ? $" for element '{elementName}'" : "";
        var searchedFor = searchKey is string s ? $"name '{s}'" : $"index {searchKey}";

        if (graphicalUiElement.Animations == null)
        {
            return $"{BuildNoAnimationsLoadedMessage(graphicalUiElement)} Searched for {searchedFor}.";
        }

        if (graphicalUiElement.Animations.Count == 0)
        {
            return $"The animation list{elementSuffix} is empty. Searched for {searchedFor}.";
        }

        var available = string.Join(", ", graphicalUiElement.Animations.Select(a => $"'{a.Name}'"));
        return $"Could not find an animation with {searchedFor}{elementSuffix}. Available animations: {available}.";
    }

    /// <summary>
    /// Explains why an element has no animations. The fix depends on the project version: a version 11+
    /// project loads the files its elements list when the project loads, while an older one needs
    /// <c>LoadAnimations</c> before the element is created.
    /// </summary>
    private static string BuildNoAnimationsLoadedMessage(GraphicalUiElement graphicalUiElement)
    {
        var element = graphicalUiElement.Tag as ElementSave;
        var elementSuffix = element != null ? $" for element '{element.Name}'" : "";
        var start = $"No animations have been loaded{elementSuffix}.";

        var project = ObjectFinder.Self.GumProjectSave;
        if (project == null)
        {
            return $"{start} No Gum project is loaded.";
        }

        var extension = project.FullFileName == null
            ? "ganx' or '.ganj"
            : GumProjectSave.IsJsonFormat(project.FullFileName) ? "ganj" : "ganx";
        var expectedFile = $"{element?.Name ?? "<elementName>"}Animations.{extension}";

        if (project.UsesExplicitAnimationFileReferences)
        {
            var listedFile = element?.AnimationFiles?.FirstOrDefault();
            return listedFile != null
                ? $"{start} Its animation file '{listedFile}' was not found when the project loaded."
                : $"{start} Its element file lists no animation file (expected '{expectedFile}'); add or re-save its animations in the Gum tool.";
        }

        return $"{start} This project is older than version 11, so call GumService.LoadAnimations() after Initialize " +
               $"and before creating this element, and check that '{expectedFile}' exists. " +
               "See https://docs.flatredball.com/gum/code/animationruntime#projects-older-than-version-11";
    }


    /// <summary>
    /// Gets the animation at the specified index.
    /// </summary>
    /// <param name="graphicalUiElement">the GraphicalUiElement to get the animation from</param>
    /// <param name="index">the index of the animation to get</param>
    /// <returns>The animation if found, otherwise returns null.</returns>
    public static AnimationRuntime? GetAnimation(this GraphicalUiElement graphicalUiElement, int index)
    {
        if (graphicalUiElement.Animations != null && index >= 0 && index < graphicalUiElement.Animations.Count)
        {
            return graphicalUiElement.Animations[index];
        }

        return null;
    }

    /// <summary>
    /// Get the animation at the specified name.
    /// </summary>
    /// <param name="graphicalUiElement">The GraphicalUiElement to get the animation from</param>
    /// <param name="animationName">The name of the animation to get</param>
    /// <returns>The animation if found, otherwise returns null.</returns>
    public static AnimationRuntime? GetAnimation(this GraphicalUiElement graphicalUiElement, string animationName)
    {
        return graphicalUiElement.Animations?.FirstOrDefault(item => item.Name == animationName);
    }


#endif
#endregion

}
#endregion

#region Interfaces

// additional interfaces, added here to make it easier to manage multiple projects.
public interface IManagedObject
{
    void AddToManagers();
    void RemoveFromManagers();
}

#endregion