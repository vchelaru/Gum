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
using System.Runtime.ExceptionServices;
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

public partial class GraphicalUiElement
{

    #region UpdateLayout calls
    // The children depth that reaches every descendant.
    private const int FullUpdateDepth = int.MaxValue / 2;
    // Any depth this large reaches every descendant of a real tree.
    private const int UnlimitedDepth = FullUpdateDepth / 2;

    public void UpdateLayout()
    {
        UpdateLayout(true, true);
    }

    public void UpdateLayout(bool updateParent, bool updateChildren)
    {
        int value = int.MaxValue / 2;
        if (!updateChildren)
        {
            value = 0;
        }
        UpdateLayout(updateParent, value);
    }

    public void UpdateLayout(bool updateParent, int childrenUpdateDepth, XOrY? xOrY = null)
    {
        if (updateParent)
        {
            UpdateLayout(ParentUpdateType.All, childrenUpdateDepth, xOrY);
        }
        else
        {
            UpdateLayout(ParentUpdateType.None, childrenUpdateDepth, xOrY);
        }

    }

    // Created on first use: most elements never lay out children that depend on them, and a null set reads as empty.
    HashSet<GraphicalUiElement>? fullyUpdatedChildren;

    #region Repeated child layouts (#5927)

    // A parent lays each child out more than once per UpdateLayout (to measure it, then to place it), and a
    // child that does the same for its own children doubles the work at every level. The later visit of a
    // child is cut down to placing it when the earlier one, in the same session, left everything in the
    // child as it found it and the child would read the same from its parent now: laying out an element
    // that is already laid out, from the same inputs, changes nothing.
    //
    // A session is one outermost UpdateLayout. Any entry other than a parent laying out its child (a property
    // setter, a climb from a descendant, an event handler's edit) starts a new one, so nothing recorded
    // before it is trusted after it, except a subtree found converged (see Subtree reuse across sessions).

    /// <summary>
    /// Test hook. When false every visit of a child is a full layout, which is the result the shortcut has to
    /// reproduce exactly.
    /// </summary>
    internal static bool SkipRepeatedChildLayouts = true;

    // Session numbers come from one counter so that a number recorded on one thread never matches another's.
    private static long s_lastSession;
    [ThreadStatic] private static long s_session;

    // Counts every size or position change a layout makes, a child placed somewhere else included. An element
    // counts its own change after its children's, so the count up to then tells whether anything inside it moved.
    [ThreadStatic] private static int s_layoutChangeCount;

    private const int MaxPassesForChangedChildren = 4;

    // Set once UpdateLayout gets past its early outs, so a parent can tell a layout from a skipped call.
    private bool _layoutRan;

    // Whether the last layout placed this element while it was already the size it ended at. A layout measures
    // twice, and where the element is placed follows the size at that moment.
    private bool _placedAtFinalSize;

    // What the last layout read from the parent, and (once the parent finds that the visit changed nothing)
    // the session and axis it ran for. A session of -1 means there is nothing to skip.
    private float _settledParentWidth;
    private float _settledParentHeight;
    private long _settledSession = -1;
    private int _settledAxis;

    // The session of this element's last layout that got past the early outs; 0 if it was never laid out.
    private long _lastLaidOutSession;

    // Whether that layout changed no size or position, here or below, and nothing here or below was edited since.
    // Only then is laying this out again with the same inputs known to give the same result; an element whose
    // layout keeps changing it (circular input) has to be laid out again.
    private bool _lastLayoutChangedNothing;

    // Set on a stack while the layout for children appended at its end runs: the index of the first appended
    // child, or -1. The children before it were laid out before the append and appended children cannot change
    // them, so they are placed again (or laid out, if what they read from this stack changed) instead of being
    // laid out again every time (#6702).
    private int _firstAppendedIndex = -1;

    private bool IsBeforeAppendedChildren(GraphicalUiElement child) =>
        _firstAppendedIndex >= 0 && child._cachedSiblingIndex >= 0 && child._cachedSiblingIndex < _firstAppendedIndex &&
        child._cachedSiblingIndex < Children.Count && Children[child._cachedSiblingIndex] == child;

    // Whether children appended to this stack now leave the ones before them as they are.
    private bool CanSkipChildrenBeforeAppend() =>
        _firstAppendedIndex < 0 && currentDirtyState == null &&
        (ChildrenLayout == ChildrenLayout.TopToBottomStack || ChildrenLayout == ChildrenLayout.LeftToRightStack);

    /// <summary>
    /// <see cref="ResumeDeferredLayoutKeepingSuspensions"/> for a stack whose children from
    /// <paramref name="firstAppendedIndex"/> on were appended while layout was suspended, and which was clean
    /// before (<paramref name="wasCleanBeforeAppend"/>): the children before them are not laid out again (#6702).
    /// </summary>
    internal void ResumeDeferredLayoutAfterAppend(int firstAppendedIndex, bool wasCleanBeforeAppend)
    {
        AppendWalk outerWalk = _appendWalk;
        _appendWalk = !SkipUnchangedChildrenOnAppend ? AppendWalk.None
            : this.IsHiddenWithinRenderTarget() ? AppendWalk.Hidden : AppendWalk.Shown;
        try
        {
            RunWithAppendHint(firstAppendedIndex, wasCleanBeforeAppend, ResumeDeferredLayoutKeepingSuspensions);
        }
        finally
        {
            _appendWalk = outerWalk;
        }
    }

    /// <summary>
    /// <see cref="ResumeLayout(bool)"/> (not recursive) for a stack suspended with <see cref="SuspendLayout(bool)"/>
    /// whose children from <paramref name="firstAppendedIndex"/> on were appended while it was suspended. Like
    /// <see cref="ResumeDeferredLayoutAfterAppend"/>, the children before them are not laid out again (#6702).
    /// </summary>
    internal void ResumeLayoutAfterAppend(int firstAppendedIndex, bool wasCleanBeforeAppend) =>
        RunWithAppendHint(firstAppendedIndex, wasCleanBeforeAppend, () => ResumeLayout());

    private void RunWithAppendHint(int firstAppendedIndex, bool wasCleanBeforeAppend, System.Action layout)
    {
        bool useHint = wasCleanBeforeAppend && firstAppendedIndex > 0 && _firstAppendedIndex < 0 &&
            (ChildrenLayout == ChildrenLayout.TopToBottomStack || ChildrenLayout == ChildrenLayout.LeftToRightStack);
        if (useHint)
        {
            _firstAppendedIndex = firstAppendedIndex;
        }
        try
        {
            layout();
        }
        finally
        {
            if (useHint)
            {
                _firstAppendedIndex = -1;
            }
        }
    }

    internal bool IsCleanForAppend => CanSkipChildrenBeforeAppend();

    #endregion

    #region Children unchanged between appends

    // Appending to a stack one child at a time would otherwise place every earlier child again and walk its
    // whole subtree for pending work on each append, so filling a list cost the square of its rows (#9639).
    // Both records below are dropped on an element, and on every ancestor, when anything in it changes
    // (see InvalidateLayoutPath).

    /// <summary>
    /// Test hook. When false an append places and walks every earlier child, which is the result skipping the
    /// unchanged ones has to reproduce exactly.
    /// </summary>
    internal static bool SkipUnchangedChildrenOnAppend = true;

    private enum AppendWalk : byte
    {
        None,
        Shown,
        Hidden,
    }

    // On a stack: the resume walk for an append that is running now. On its child: the kind of walk that last
    // found nothing left to do in the child. Work left on a hidden element waits for it to be shown, so a walk
    // of a hidden stack says nothing about one of a shown stack.
    private AppendWalk _appendWalk;
    private AppendWalk _settledAppendWalk;

    // The stack's PlacementInputs version this child was last placed under, or 0. While it holds and no child
    // before this one changed, placing this child again would leave it where it is.
    private int _settledPlacementVersion;
    // What the children after this one were placed from: where it ended along the stacking axis, and the size of
    // its row (or column) up to and including it.
    private float _settledStackedEnd;
    private float _settledRowSize;

    // What the stack's children read from it to be placed, when none of them reads its size along the stacking axis.
    // A change to the stack itself does not clear its children's records, and one made while its parent is suspended,
    // or by a layout event during an append, is first seen by an append's layout. So each input is compared here, and a
    // change to the order of the children sets Version to 0 (see HandleCollectionChanged).
    private PlacementInputs? _placementInputs;
    private static int s_lastPlacementInputsVersion;

    private sealed class PlacementInputs
    {
        public int Version;
        public ChildrenLayout Layout;
        public float CrossAxisSize;
        public float StackSpacing;
        public bool UseFixedStackChildrenSize;
        public float Rotation;
        public int GlobalInputsEpoch;
    }

    /// <summary>
    /// The version of what this stack's children are placed from, for the append layout running now, or 0 when
    /// every child has to be placed.
    /// </summary>
    private int GetPlacementInputsVersion()
    {
        if (_firstAppendedIndex <= 0 || !SkipUnchangedChildrenOnAppend || mWrapsChildren || mReversesChildren ||
            _effectiveSnapLayoutToWholePixels || this.GetAbsoluteFlipHorizontal() || this.IsHiddenWithinRenderTarget())
        {
            return 0;
        }

        float crossAxisSize = ChildrenLayout == ChildrenLayout.TopToBottomStack ? AbsoluteWidth : AbsoluteHeight;
        float rotation = this.GetAbsoluteRotation();
        int epoch = GetGlobalLayoutInputsEpoch();
        PlacementInputs inputs = _placementInputs ??= new PlacementInputs();
        if (inputs.Version == 0 || inputs.Layout != ChildrenLayout || inputs.CrossAxisSize != crossAxisSize ||
            inputs.StackSpacing != StackSpacing || inputs.UseFixedStackChildrenSize != UseFixedStackChildrenSize ||
            inputs.Rotation != rotation || inputs.GlobalInputsEpoch != epoch)
        {
            inputs.Version = System.Threading.Interlocked.Increment(ref s_lastPlacementInputsVersion);
            inputs.Layout = ChildrenLayout;
            inputs.CrossAxisSize = crossAxisSize;
            inputs.StackSpacing = StackSpacing;
            inputs.UseFixedStackChildrenSize = UseFixedStackChildrenSize;
            inputs.Rotation = rotation;
            inputs.GlobalInputsEpoch = epoch;
        }
        return inputs.Version;
    }

    // Whether this child's place in the stack depends only on the children before it and on PlacementInputs.
    private bool IsPlacedFromCrossAxisOnly(ChildrenLayout stackLayout)
    {
        bool isVertical = stackLayout == ChildrenLayout.TopToBottomStack;
        GeneralUnitType positionUnits = isVertical ? mYUnits : mXUnits;
        HierarchyDependencyType sizeDependency = (isVertical ? mHeightUnit : mWidthUnit).GetDependencyType();
        return IsPlacedByParentLayout && !_effectiveSnapLayoutToWholePixels &&
            positionUnits == GeneralUnitType.PixelsFromSmall &&
            sizeDependency != HierarchyDependencyType.DependsOnParent;
    }

    #endregion

    #region Subtree reuse across sessions

    // Whether this element's last layout left it and everything under it converged: laid out in full, on both
    // axes, changing nothing below it, with every shown child converged too, and nothing has changed it or
    // anything under it since. A parent places such a child instead of laying it out again, if what the child
    // reads from it is the same. Every change to an element clears this on it and on every ancestor.
    private bool _subtreeLayoutClean;

    // Explicit requests can cover direct changes to descendant renderables. Keep their largest depth
    // until layout actually runs, even if it is a parent's visit rather than an explicit resume.
    private int _pendingSubtreeInvalidationDepth;

    /// <summary>
    /// Whether this element and everything under it are as their last layout left them, so a parent places it
    /// instead of laying it out again. Tests read it.
    /// </summary>
    internal bool IsSubtreeLayoutClean => _subtreeLayoutClean;

    // The global inputs (see GetGlobalLayoutInputsEpoch) this element was found converged under. 0 is never one.
    private int _cleanEpoch;

    // The parent's rotation and flip the last layout read. A child's position turns with them.
    private float _settledParentRotation;
    private bool _settledParentFlipHorizontal;

    // Counts every change to an element's layout inputs. A layout during which it moved may have read an input
    // from before the change, so it does not leave the element converged.
    [ThreadStatic] private static int s_layoutInvalidationCount;

    // What every layout reads besides the element tree. A change to any of them is a new epoch, and an element
    // found converged under an earlier one is laid out again.
    [ThreadStatic] private static bool s_hasGlobalLayoutInputs;
    [ThreadStatic] private static float s_globalFontScaleAtEpoch;
    [ThreadStatic] private static float s_canvasWidthAtEpoch;
    [ThreadStatic] private static float s_canvasHeightAtEpoch;
    [ThreadStatic] private static bool s_areUpdatesAppliedWhenInvisibleAtEpoch;
    [ThreadStatic] private static int s_textWrapSettingsVersionAtEpoch;
    [ThreadStatic] private static int s_globalLayoutInputsEpoch;
    private static int s_lastGlobalLayoutInputsEpoch;

    private static int GetGlobalLayoutInputsEpoch()
    {
        if (!s_hasGlobalLayoutInputs ||
            s_globalFontScaleAtEpoch != GlobalFontScale ||
            s_canvasWidthAtEpoch != CanvasWidth ||
            s_canvasHeightAtEpoch != CanvasHeight ||
            s_areUpdatesAppliedWhenInvisibleAtEpoch != AreUpdatesAppliedWhenInvisible ||
            s_textWrapSettingsVersionAtEpoch != TextWrapSettings.Version)
        {
            s_hasGlobalLayoutInputs = true;
            s_globalFontScaleAtEpoch = GlobalFontScale;
            s_canvasWidthAtEpoch = CanvasWidth;
            s_canvasHeightAtEpoch = CanvasHeight;
            s_areUpdatesAppliedWhenInvisibleAtEpoch = AreUpdatesAppliedWhenInvisible;
            s_textWrapSettingsVersionAtEpoch = TextWrapSettings.Version;
            s_globalLayoutInputsEpoch = System.Threading.Interlocked.Increment(ref s_lastGlobalLayoutInputsEpoch);
        }
        return s_globalLayoutInputsEpoch;
    }

    /// <summary>
    /// Records that something this element's layout reads changed, so neither it nor any element it lies in
    /// is placed again instead of being laid out.
    /// </summary>
    internal void MarkLayoutInputChanged() => InvalidateLayoutPath(markInput: true, flushPending: false);

    // isMoveOnly: this element was asked to place itself without laying out its children, so what it holds is the same.
    private void InvalidateLayoutPath(bool markInput, bool flushPending, bool isMoveOnly = false)
    {
        if (markInput)
        {
            s_layoutInvalidationCount++;
        }
        // No early stop: a hidden element is not part of its parent's convergence, so an ancestor above an
        // element that is not converged can still be.
        for (GraphicalUiElement? element = this; element != null; element = element.EffectiveParentGue)
        {
            if (markInput)
            {
                element._subtreeLayoutClean = false;
                // An event handler can change something inside an earlier child while a stack lays out an appended one.
                element._lastLayoutChangedNothing = false;
                element._settledPlacementVersion = 0;
                element._settledAppendWalk = AppendWalk.None;
                if (element._contentWatch != null && !(isMoveOnly && element == this) && CanChangeSizeOf(element))
                {
                    element._contentWatch.ContentVersion++;
                    if (s_layoutDepth > 0 && !IsAllLayoutSuspended)
                    {
                        element._contentWatch.QueueCheck();
                    }
                    else
                    {
                        // A check does nothing while all layout is suspended. With no layout running, this thread may
                        // never lay this element out again, and the queue is per thread.
                        element._contentWatch.IsQueuedByNextLayout = true;
                    }
                }
            }
            if (flushPending && element._pendingSubtreeInvalidationDepth > 0)
            {
                element.FlushPendingSubtreeInvalidation();
            }
        }
    }

    private void FlushPendingSubtreeInvalidation()
    {
        ClearSubtreeLayoutCleanDownward(_pendingSubtreeInvalidationDepth);
        _pendingSubtreeInvalidationDepth = 0;
    }

    // An explicit layout of this element lays out what it was asked to, however deep: a change made straight to
    // a renderable below is seen only by a layout that reaches it.
    private void ClearSubtreeLayoutCleanDownward(int depth)
    {
        if (depth <= 0)
        {
            return;
        }
        var children = _childrenWrapper;
        for (int i = 0; i < children.Count; i++)
        {
            var child = children[i];
            child._subtreeLayoutClean = false;
            child.ClearSubtreeLayoutCleanDownward(depth - 1);
        }
        for (int i = 0; i < mWhatThisContains.Count; i++)
        {
            var contained = mWhatThisContains[i];
            if (contained._parent == null)
            {
                contained._subtreeLayoutClean = false;
                contained.ClearSubtreeLayoutCleanDownward(depth - 1);
            }
        }
    }

    #region Content watch

    // Lets a control decide something from the content of an element once per outermost layout, including after an
    // edit that leaves the element's own size as it was and so raises no SizeChanged. Null on almost every element.
    private ContentWatch? _contentWatch;

    private const int MaxChecksPerRun = 3;
    [ThreadStatic] private static List<ContentWatch>? s_queuedContentWatches;
    [ThreadStatic] private static ContentWatch? s_runningContentWatch;
    private static int s_lastContentCheckRun;

    /// <summary>
    /// Calls <paramref name="check"/> when the outermost layout ends if anything inside this element changed,
    /// except behind an element whose own size does not come from its children.
    /// Replaces an earlier watch.
    /// </summary>
    internal ContentWatch WatchContent(System.Action check) => _contentWatch = new ContentWatch(this, check);

    /// <summary>Ends <see cref="WatchContent"/>.</summary>
    internal void StopWatchingContent() => _contentWatch = null;

    // Whether this element is inside ancestor and a change of it can reach the size of what is there. It cannot get
    // past an element in between whose own size does not come from its children, such as a viewer nested in another one.
    private bool CanChangeSizeOf(GraphicalUiElement ancestor)
    {
        if (this == ancestor)
        {
            return true;
        }
        GraphicalUiElement? element = EffectiveParentGue;
        while (element != null && element != ancestor && element.IsSizedFromChildren)
        {
            element = element.EffectiveParentGue;
        }
        return element == ancestor;
    }

    // For a change that no layout follows, because what this element measures now is the same.
    internal void NotifyContentWatches()
    {
        BeginOutermostLayoutIfNeeded();
        try
        {
            for (GraphicalUiElement? element = this; element != null; element = element.EffectiveParentGue)
            {
                if (element._contentWatch != null && CanChangeSizeOf(element))
                {
                    element._contentWatch.ContentVersion++;
                    if (IsAllLayoutSuspended)
                    {
                        // Nothing else is deferred that would lay the element out once layout resumes.
                        element._contentWatch.IsQueuedByNextLayout = true;
                        element.MakeDirty(ParentUpdateType.None, childrenUpdateDepth: 0, xOrY: null);
                    }
                    else
                    {
                        element._contentWatch.QueueCheck();
                    }
                }
            }
        }
        finally
        {
            EndLayout();
        }
    }

    /// <summary>
    /// Runs the queued checks, unless a layout is running; they run when it ends. A check can lay out and event
    /// handlers can edit, which queues more checks. The outermost call runs those too, each watch's at most
    /// <see cref="MaxChecksPerRun"/> times, and drops what is still queued then, so no check starts itself again.
    /// </summary>
    internal static void RunContentChecks()
    {
        if (s_layoutDepth > 0 || s_isReapplyingLiveLayout || s_queuedContentWatches is not { Count: > 0 } queued)
        {
            return;
        }
        ContentWatch? running = s_runningContentWatch;
        int run = System.Threading.Interlocked.Increment(ref s_lastContentCheckRun);
        ExceptionDispatchInfo? firstException = null;
        while (GetNextWatch(queued, running, run) is { } watch)
        {
            queued.Remove(watch);
            s_runningContentWatch = watch;
            try
            {
                watch.RunCheck(run);
            }
            catch (Exception exception)
            {
                // From an event handler. The other checks still run.
                firstException ??= ExceptionDispatchInfo.Capture(exception);
            }
            finally
            {
                s_runningContentWatch = running;
            }
        }
        if (running == null)
        {
            for (int i = 0; i < queued.Count; i++)
            {
                queued[i].IsQueued = false;
            }
            queued.Clear();
        }
        if (s_layoutWorkDepth > 0)
        {
            // Thrown when the layout work is done, like the exceptions of its events.
            s_layoutEventException ??= firstException;
            return;
        }
        firstException?.Throw();
    }

    // The outermost first, since its check can change the size of what an inner one looks at. While a check runs, only
    // the watches whose answer it is measuring run, once per layout. The others wait for the outermost call.
    private static ContentWatch? GetNextWatch(List<ContentWatch> queued, ContentWatch? running, int run)
    {
        ContentWatch? next = null;
        int leastDepth = int.MaxValue;
        for (int i = 0; i < queued.Count; i++)
        {
            ContentWatch watch = queued[i];
            bool canRun = running == null
                ? watch.GetCheckCount(run) < MaxChecksPerRun
                : watch != running && watch.GetCheckCount(run) == 0 && watch.Element.CanChangeSizeOf(running.Element);
            int depth = canRun ? watch.GetDepth() : int.MaxValue;
            if (depth < leastDepth)
            {
                leastDepth = depth;
                next = watch;
            }
        }
        return next;
    }

    internal sealed class ContentWatch
    {
        private readonly System.Action _check;
        private int _run;
        private int _checkCount;

        public ContentWatch(GraphicalUiElement element, System.Action check)
        {
            Element = element;
            _check = check;
        }

        public GraphicalUiElement Element { get; }

        /// <summary>Changes whenever something inside the watched element does.</summary>
        public int ContentVersion { get; internal set; }

        internal bool IsQueued { get; set; }

        /// <summary>
        /// Whether the content changed while no layout was running or all layout was suspended, so the next layout
        /// of the element checks it.
        /// </summary>
        internal bool IsQueuedByNextLayout { get; set; }

        /// <summary>
        /// Runs the check when the layout running now ends. When none is running, call <see cref="RunContentChecks"/> next.
        /// </summary>
        public void QueueCheck()
        {
            IsQueuedByNextLayout = false;
            if (!IsQueued)
            {
                IsQueued = true;
                (s_queuedContentWatches ??= new List<ContentWatch>()).Add(this);
            }
        }

        internal int GetDepth()
        {
            int depth = 0;
            for (GraphicalUiElement? element = Element.EffectiveParentGue; element != null; element = element.EffectiveParentGue)
            {
                depth++;
            }
            return depth;
        }

        internal int GetCheckCount(int run) => _run == run ? _checkCount : 0;

        internal void RunCheck(int run)
        {
            IsQueued = false;
            _checkCount = GetCheckCount(run) + 1;
            _run = run;
            _check();
        }
    }

    #endregion

    // Whether the parent's layout skips this child, so the parent's convergence does not depend on it. It is laid
    // out when shown.
    private bool IsSkippedAsHidden() =>
        !AreUpdatesAppliedWhenInvisible && mContainedObjectAsIVisible != null && !mContainedObjectAsIVisible.Visible &&
        !IsRenderTarget;

    // Whether every child this element's layout lays out is converged, so this element is if its own layout was.
    private bool AreLaidOutChildrenConverged()
    {
        var children = _childrenWrapper;
        for (int i = 0; i < children.Count; i++)
        {
            var child = children[i];
            if ((!child._subtreeLayoutClean || child.currentDirtyState != null || child.mIsLayoutSuspended) &&
                !child.IsSkippedAsHidden())
            {
                return false;
            }
        }
        return true;
    }

    // Whether the layout that just ran left this element and everything under it where another layout under the
    // same inputs would: it reached every descendant on both axes, moved and resized none of them, saw no input
    // change, and placed this element at its final size. A child placed before a later change of this element's
    // size, a dirty or suspended child, a size from the camera, or a live-layout row its layout would queue keeps it
    // from counting.
    private bool IsConvergedAfterLayout(int childrenUpdateDepth, XOrY? xOrY, bool isLeaf, int changesAtLayoutStart,
        int invalidationsAtLayoutStart, float widthAfterPreMeasure, float heightAfterPreMeasure,
        bool placedAtFinalSize, float finalWidth, float finalHeight)
    {
        var renderable = mContainedObjectAsIpso;
        return renderable != null &&
            SkipRepeatedChildLayouts &&
            xOrY == null &&
            (isLeaf || childrenUpdateDepth >= UnlimitedDepth) &&
            s_layoutChangeCount == changesAtLayoutStart &&
            s_layoutInvalidationCount == invalidationsAtLayoutStart &&
            finalWidth == widthAfterPreMeasure && finalHeight == heightAfterPreMeasure && placedAtFinalSize &&
            currentDirtyState == null && !isFontDirty && !mIsLayoutSuspended &&
            mWidthUnit != DimensionUnitType.ScreenPixel && mHeightUnit != DimensionUnitType.ScreenPixel &&
            !QueuesLiveLayoutRows() &&
            (isLeaf || AreLaidOutChildrenConverged());
    }

    // Whether this element can be placed instead of being laid out because nothing in it changed since the
    // layout that left it converged, under the global inputs that layout read.
    private bool IsConvergedAcrossSessions() =>
        _subtreeLayoutClean && _cleanEpoch == GetGlobalLayoutInputsEpoch();

    #endregion

    #region Exceptions from event handlers

    // An event handler that throws must not stop the layout that raised the event, which would leave the elements
    // not reached yet with old sizes and positions (#9814). The first exception is kept, and thrown when the
    // outermost layout work (a layout, a resume, a flush of deferred layout) is done.
    [ThreadStatic] private static int s_layoutWorkDepth;
    [ThreadStatic] private static ExceptionDispatchInfo? s_layoutEventException;

    private static void BeginLayoutWork() => s_layoutWorkDepth++;

    /// <summary>Returns the exception the caller has to throw, if this ends the outermost work.</summary>
    private static ExceptionDispatchInfo? EndLayoutWork()
    {
        s_layoutWorkDepth--;
        if (s_layoutWorkDepth > 0)
        {
            return null;
        }
        ExceptionDispatchInfo? exception = s_layoutEventException;
        s_layoutEventException = null;
        return exception;
    }

    // Call only between BeginLayoutWork and EndLayoutWork. Layout work the handler starts is an outermost one of
    // its own, so what that throws reaches the handler.
    private void RaiseLayoutEvent(EventHandler handler)
    {
        int outerDepth = s_layoutWorkDepth;
        ExceptionDispatchInfo? firstException = s_layoutEventException;
        s_layoutWorkDepth = 0;
        s_layoutEventException = null;
        try
        {
            handler(this, EventArgs.Empty);
        }
        catch (Exception exception)
        {
            firstException ??= ExceptionDispatchInfo.Capture(exception);
        }
        s_layoutWorkDepth = outerDepth;
        s_layoutEventException = firstException;
    }

    #endregion

    /// <summary>
    /// Performs an update to this, and optionally to its parent and children depending on the parameters.
    /// </summary>
    /// <param name="parentUpdateType">A filter determining whether whether to update the parent. If All is passed, then
    /// the parent will always update. If other properties are passed, then the update happens only if the parent matches
    /// the update type. For example if ParentUpdateType.IfParentStacks is passed, then an update happens if the parent stacks its children.</param>
    /// <param name="childrenUpdateDepth"></param>
    /// <param name="xOrY"></param>
    /// <param name="gateClimbOnSizeChange">#3066: false for the originating call (the element whose
    /// property changed / was added), which always climbs one level so its parent re-measures; true
    /// for the propagated climbs above that, which only continue upward if their own measured size or
    /// position actually changed. This suppresses the O(N) relayout of a parent's other children when
    /// a descendant change does not alter the intermediate element's contribution to the parent.</param>
    public void UpdateLayout(ParentUpdateType parentUpdateType, int childrenUpdateDepth, XOrY? xOrY = null, bool gateClimbOnSizeChange = false)
    {
        // A climb is not an explicit change to this subtree.
        if (!gateClimbOnSizeChange)
        {
            _pendingSubtreeInvalidationDepth = Math.Max(_pendingSubtreeInvalidationDepth, childrenUpdateDepth);
        }
        ExceptionDispatchInfo? eventException;
        BeginLayoutWork();
        try
        {
            UpdateLayoutInNewSession(parentUpdateType, childrenUpdateDepth, xOrY, gateClimbOnSizeChange,
                originatingRequest: true);
        }
        finally
        {
            eventException = EndLayoutWork();
        }
        eventException?.Throw();
    }

    // A parent with no renderable also uses a new session for its children, without changing their inputs.
    private void UpdateLayoutInNewSession(ParentUpdateType parentUpdateType, int childrenUpdateDepth, XOrY? xOrY,
        bool gateClimbOnSizeChange = false, bool originatingRequest = false)
    {
        // Anything other than a parent laying out its child starts a new session (see Repeated child layouts).
        s_session = System.Threading.Interlocked.Increment(ref s_lastSession);
        BeginOutermostLayoutIfNeeded();
        try
        {
            UpdateLayoutWithinSession(parentUpdateType, childrenUpdateDepth, xOrY, gateClimbOnSizeChange,
                mayBeLaidOutAgain: false, originatingRequest: originatingRequest);
        }
        finally
        {
            // Runs the rows reading a laid-out value once the outermost layout is done (#8890).
            EndLayout();
        }
    }

    /// <summary>
    /// <see cref="UpdateLayout(ParentUpdateType, int, XOrY?, bool)"/> for a parent laying out its child, which
    /// continues the parent's session instead of starting one.
    /// </summary>
    /// <param name="parentUpdateType">See <see cref="UpdateLayout(ParentUpdateType, int, XOrY?, bool)"/>.</param>
    /// <param name="childrenUpdateDepth">See <see cref="UpdateLayout(ParentUpdateType, int, XOrY?, bool)"/>.</param>
    /// <param name="xOrY">See <see cref="UpdateLayout(ParentUpdateType, int, XOrY?, bool)"/>.</param>
    /// <param name="gateClimbOnSizeChange">See <see cref="UpdateLayout(ParentUpdateType, int, XOrY?, bool)"/>.</param>
    /// <param name="mayBeLaidOutAgain">Whether the caller, or one of its ancestors, may lay this element out again in
    /// the same session. An element that no one lays out twice, and that visits each child once, does not record
    /// its children's visits.</param>
    /// <param name="originatingRequest">True for a public request (including one from an event handler),
    /// not a parent's visit or a climb propagated by this layout.</param>
    private void UpdateLayoutWithinSession(ParentUpdateType parentUpdateType, int childrenUpdateDepth, XOrY? xOrY,
        bool gateClimbOnSizeChange, bool mayBeLaidOutAgain, bool originatingRequest = false)
    {
        #region Early Out - Suspended or invisible

        bool invalidateLayout = originatingRequest && !gateClimbOnSizeChange;
        // The two skips that do not depend on the parent come before updateParent, whose Ratio check walks every
        // sibling (#8616). MakeDirty records the requested update type, not its result, so the order does not
        // change what runs on resume or show.
        if (mIsLayoutSuspended || IsAllLayoutSuspended ||
            (!AreUpdatesAppliedWhenInvisible &&
                // If this is a render target, we still want to do updates when it is invisible because
                // it may be used by something else:
                !this.IsRenderTarget &&
                // Rows added to this hidden element, or a resize of them, climb here and stop; the record is what
                // relays them out after this and its parent are shown (#6307).
                Visible == false && Parent != null && Parent.IsHiddenWithinRenderTarget()))
        {
            MakeDirty(parentUpdateType, childrenUpdateDepth, xOrY, invalidateLayout);
            return;
        }

        var updateParent =
            ((parentUpdateType & ParentUpdateType.All) == ParentUpdateType.All) ||
            ((parentUpdateType & ParentUpdateType.IfParentStacks) == ParentUpdateType.IfParentStacks && GetIfParentStacks()) ||
            ((parentUpdateType & ParentUpdateType.IfParentIsAutoGrid) == ParentUpdateType.IfParentIsAutoGrid && GetIfParentIsAutoGrid()) ||
            ((parentUpdateType & ParentUpdateType.IfParentWidthHeightDependOnChildren) == ParentUpdateType.IfParentWidthHeightDependOnChildren && (Parent as GraphicalUiElement)?.GetIfDimensionsDependOnChildren() == true) ||
            ((parentUpdateType & ParentUpdateType.IfParentHasRatioSizedChildren) == ParentUpdateType.IfParentHasRatioSizedChildren && GetIfParentHasRatioChildren())
            ;

        // A hidden element still lays out when its parent depends on it, so this skip needs updateParent.
        if (!updateParent && !AreUpdatesAppliedWhenInvisible &&
            mContainedObjectAsIVisible != null && this.IsHiddenWithinRenderTarget())
        {
            MakeDirty(parentUpdateType, childrenUpdateDepth, xOrY, invalidateLayout);
            return;
        }

        #endregion

        if (_contentWatch is { IsQueuedByNextLayout: true })
        {
            _contentWatch.QueueCheck();
        }

        #region Originating-call parent climb (early-out; see #3066)

        if (originatingRequest)
        {
            // A non-recursively suspended ancestor may still have children laying out independently.
            InvalidateLayoutPath(markInput: invalidateLayout, flushPending: true, isMoveOnly: childrenUpdateDepth <= 0);
        }
        else if (_pendingSubtreeInvalidationDepth > 0)
        {
            FlushPendingSubtreeInvalidation();
        }

        if (currentDirtyState != null &&
            (childrenUpdateDepth >= currentDirtyState.ChildrenUpdateDepth ||
                // A full-depth request loses a level per generation, so a full-depth record would otherwise
                // outlive the full layout that did all of it.
                (currentDirtyState.ChildrenUpdateDepth >= UnlimitedDepth && childrenUpdateDepth >= UnlimitedDepth)) &&
            (xOrY == null || xOrY == currentDirtyState.XOrY))
        {
            // Only a layout that does everything that was skipped while this was suspended or hidden clears the
            // record. A shallower or narrower one (a parent measuring this element, or the Visible setter) leaves
            // the rest recorded, such as the children of a stack that was asked to lay them out while hidden (#6307).
            currentDirtyState = null;
        }


        // May 15, 2014
        // Parent needs to be
        // set before we start
        // doing the updates because
        // we use foreaches internally
        // in the updates.
        if (mContainedObjectAsIpso != null)
        {
            // If we assign the Parent, then the Parent will have the 
            // mContainedObjectAsIpso added to its children, which will
            // result in it being rendered. But this GraphicalUiElement is
            // already a child of the Parent, so adding the mContainedObjectAsIpso
            // as well would result in a double-render. Instead, we'll set the parent
            // direct, so the parent doesn't know about this child:
            //mContainedObjectAsIpso.Parent = mParent;
            mContainedObjectAsIpso.SetParentDirect(_parent);
        }


        // Not sure why we use the ParentGue and not the Parent itself...
        // We want to do it on the actual Parent so that objects attached to components
        // should update the components
        if (updateParent && GetIfShouldCallUpdateOnParent())
        {
            // #3066: The originating call (gateClimbOnSizeChange == false) climbs unconditionally so
            // the parent re-measures and accounts for this change (add/remove/visibility/size/etc.) —
            // this preserves the original eager behavior for the element that actually changed. Each
            // propagated climb above that runs with gateClimbOnSizeChange == true and falls through to
            // measure itself; it only continues upward (at the end of this method) if its own size or
            // position changed, so a parent's other children aren't relaid out when nothing material
            // changed for them.
            if (!gateClimbOnSizeChange)
            {
                // GetIfShouldCallUpdateOnParent only returns true when there is an effective parent.
                var asGue = this.EffectiveParentGue!;
                // Just climb up one and update from there
                asGue.UpdateLayoutInNewSession(parentUpdateType, childrenUpdateDepth + 1, xOrY: null, gateClimbOnSizeChange: true);
                ChildrenUpdatingParentLayoutCalls++;
                return;
            }
        }
        // This should be *after* the return when updating the parent otherwise we double-count layouts
        UpdateLayoutCallCount++;
        int changesAtLayoutStart = s_layoutChangeCount;
        int childrenChangesLaidOut = _childrenChangeCount;
        QueueLiveLayoutOwnersOfThis();
        // Converged again only if this layout finds it so (see Subtree reuse across sessions).
        _subtreeLayoutClean = false;
        int invalidationsAtLayoutStart = s_layoutInvalidationCount;

        #endregion

        // #2999 — realize any font deferred while layout was suspended, now, before this element
        // measures itself. Font properties set under suspension only flag isFontDirty; a bare
        // UpdateLayout() (what callers and the font-performance docs use on resume) must load the
        // font so the element sizes from the real glyphs instead of the fallback font. isFontDirty
        // is cleared first so the font assignment's own (suppressed) re-entrant layout can't re-load.
        if (isFontDirty)
        {
            isFontDirty = false;
            bool wasSuppressingLayoutFromFontChange = SuppressLayoutFromFontChange;
            SuppressLayoutFromFontChange = true;
            try
            {
                UpdateToFontValues();
            }
            catch (global::RenderingLibrary.MissingGraphicsContextException)
            {
                // Still due, for the thread that can load it.
                isFontDirty = true;
                throw;
            }
            finally
            {
                SuppressLayoutFromFontChange = wasSuppressingLayoutFromFontChange;
            }
        }

        float widthBeforeLayout = 0;
        float heightBeforeLayout = 0;
        float xBeforeLayout = 0;
        float yBeforeLayout = 0;
        // Victor Chelaru
        // March 1, 2015
        // We tested not doing "deep" UpdateLayouts
        // if the object doesn't actually need it. This
        // is the case if the if-statement below evaluates to true. But in practice
        // we got very minor reduction in calls, but we incurred a lot of if-checks, so I don't
        // think this is worth it at this time.
        //if(this.mXOrigin == HorizontalAlignment.Left && mXUnits == GeneralUnitType.PixelsFromSmall &&
        //    this.mYOrigin == VerticalAlignment.Top && mYUnits == GeneralUnitType.PixelsFromSmall &&
        //    this.mWidthUnit == DimensionUnitType.Absolute && this.mWidth > 0 &&
        //    this.mHeightUnit == DimensionUnitType.Absolute && this.mHeight > 0)
        //{
        //    var parent = EffectiveParentGue;
        //    if (parent == null || parent.ChildrenLayout == Gum.Managers.ChildrenLayout.Regular)
        //    {
        //        UnnecessaryUpdateLayouts++;
        //    }
        //}

        GetParentLayoutInputs(out float parentWidth, out float parentHeight, out float absoluteParentRotation,
            out bool isParentFlippedHorizontally);

        if (_effectiveSnapLayoutToWholePixels)
        {
            // Before the size is set, which is not snapped either when this or a parent is rotated.
            _isSnapSkippedForRotation = absoluteParentRotation != 0 || mRotation != 0;
        }

        _settledSession = -1;
        // Kept for every layout, not only tracked ones: an append to a stack treats the siblings as settled from
        // their last layout, whatever session it was in (#6702).
        _lastLaidOutSession = s_session;
        _settledParentWidth = parentWidth;
        _settledParentHeight = parentHeight;
        _settledParentRotation = absoluteParentRotation;
        _settledParentFlipHorizontal = isParentFlippedHorizontally;
        if (mayBeLaidOutAgain)
        {
            _layoutRan = true;
        }
        float widthAtPlacement = 0;
        float heightAtPlacement = 0;
        // The size before the children were laid out. Children laid out before a later change of it may have
        // read the earlier one.
        float widthAfterPreMeasure = 0;
        float heightAfterPreMeasure = 0;

        // Whether a child can be visited more than once in this session, which is what makes recording visits pay.
        bool trackChildVisits = mayBeLaidOutAgain;

        if (mContainedObjectAsIpso != null)
        {
            if (mContainedObjectAsIpso is ISetClipsChildren clipsChildrenChild)
            {
                clipsChildrenChild.ClipsChildren = ClipsChildren;
            }

            widthBeforeLayout = mContainedObjectAsIpso.Width;
            heightBeforeLayout = mContainedObjectAsIpso.Height;

            xBeforeLayout = mContainedObjectAsIpso.X;
            yBeforeLayout = mContainedObjectAsIpso.Y;

            // Before the children are laid out, since they are placed by the rotation they read from here.
            mContainedObjectAsIpso.Rotation = isParentFlippedHorizontally ? -mRotation : mRotation;

            // The texture dimensions may need to be set before
            // updating width if we are using % of texture width/height.
            // However, if the texture coordinates depend on the dimensions
            // (like for a tiling background) then this also needs to be set
            // after UpdateDimensions. 
            if (mContainedObjectAsIpso is ITextureCoordinate)
            {
                UpdateTextureCoordinatesNotDimensionBased();
            }

            // August 12, 2021
            // If we can update one
            // of the dimensions first
            // (if it doesn't depend on
            // any children), we should, since
            // it can make the children update have
            // the real width/height set properly
            // May 26, 2023
            // If a dimension doesn't depend on any children, then we are already
            // in a state where we can update that dimension now before doing any children
            // updates. Let's do that.
            var widthDependencyType = this.WidthUnits.GetDependencyType();
            var heightDependencyType = this.HeightUnits.GetDependencyType();

            var widthDependsOnChildren = widthDependencyType == HierarchyDependencyType.DependsOnChildren ||
                this.WidthUnits == DimensionUnitType.RelativeToMaxParentOrChildren;
            var heightDependsOnChildren = heightDependencyType == HierarchyDependencyType.DependsOnChildren ||
                this.HeightUnits == DimensionUnitType.RelativeToMaxParentOrChildren;

            // A size that is a percent of the other axis is only as final as that axis, so when the other axis
            // is measured from the children it has to wait for them too (#5930).
            var widthFollowsContentSizedHeight = !widthDependsOnChildren && heightDependsOnChildren && IsSizedFromOtherDimension(mWidthUnit);
            var heightFollowsContentSizedWidth = !heightDependsOnChildren && widthDependsOnChildren && IsSizedFromOtherDimension(mHeightUnit);
            widthDependsOnChildren |= widthFollowsContentSizedHeight;
            heightDependsOnChildren |= heightFollowsContentSizedWidth;
            var hasChildDependency = widthDependsOnChildren || heightDependsOnChildren;

            // Size from the children means a pass for the absolute children and one for all of them, and a
            // wrapping stack wraps them in a pass of their own.
            if (!trackChildVisits &&
                (hasChildDependency ||
                    (WrapsChildren && (ChildrenLayout == ChildrenLayout.LeftToRightStack || ChildrenLayout == ChildrenLayout.TopToBottomStack))))
            {
                trackChildVisits = true;
            }

            if (!widthDependsOnChildren && !heightDependsOnChildren)
            {
                UpdateDimensions(parentWidth, parentHeight, null, true);
            }
            else if (!widthDependsOnChildren)
            {
                UpdateDimensions(parentWidth, parentHeight, XOrY.X, considerWrappedStacked: false);
            }
            else if (!heightDependsOnChildren)
            {
                UpdateDimensions(parentWidth, parentHeight, XOrY.Y, considerWrappedStacked: false);
            }
            widthAfterPreMeasure = mContainedObjectAsIpso.Width;
            heightAfterPreMeasure = mContainedObjectAsIpso.Height;

            fullyUpdatedChildren?.Clear();

            if (hasChildDependency && childrenUpdateDepth > 0)
            {
                // This causes a double-update of children. For list boxes, this can be expensive.
                // We can special-case this IF all are true:
                // 1. This depends on children
                // 2. This stacks in the same axis as the children
                // 3. This is using FixedStackSpacing
                // 4. This has more than one child
                // 5. The width is not measured from the children, since only the first child is laid out
                // for now, let's do this only on the vertical axis as a test:
                if (this.ChildrenLayout == Gum.Managers.ChildrenLayout.TopToBottomStack &&
                    this.HeightUnits.GetDependencyType() == HierarchyDependencyType.DependsOnChildren &&
                    !widthDependsOnChildren &&
                    this.UseFixedStackChildrenSize &&
                    this.Children.Count > 1)
                {

                    var firstChild = GetFirstPlacedChild();

                    if (firstChild == null)
                    {
                        // Nothing visible to measure.
                    }
                    else if (firstChild.GetChildLayoutType(this) == ChildType.Absolute)
                    {
                        firstChild.UpdateLayoutInNewSession(ParentUpdateType.None, childrenUpdateDepth - 1, xOrY: null);
                        (fullyUpdatedChildren ??= new HashSet<GraphicalUiElement>()).Add(firstChild);
                    }
                    else
                    {
                        firstChild.UpdateLayoutInNewSession(ParentUpdateType.None, childrenUpdateDepth - 1, XOrY.Y);
                    }
                }
                else
                {
                    UpdateChildren(childrenUpdateDepth, ChildType.Absolute, skipIgnoreByParentSize: true, trackChildVisits, newlyUpdated: fullyUpdatedChildren ??= new HashSet<GraphicalUiElement>());
                }
            }

            // This will update according to all absolute children
            // Now that the children have been updated, we can do any dimensions that still need updating based on the children changes:

            // The axis that follows the other one is measured last, from the other one's final size.
            if (widthDependsOnChildren && !widthFollowsContentSizedHeight)
            {
                UpdateDimensions(parentWidth, parentHeight, XOrY.X, considerWrappedStacked: false);
            }
            if (heightDependsOnChildren && !heightFollowsContentSizedWidth)
            {
                UpdateDimensions(parentWidth, parentHeight, XOrY.Y, considerWrappedStacked: false);
            }
            if (widthFollowsContentSizedHeight)
            {
                UpdateDimensions(parentWidth, parentHeight, XOrY.X, considerWrappedStacked: false);
            }
            if (heightFollowsContentSizedWidth)
            {
                UpdateDimensions(parentWidth, parentHeight, XOrY.Y, considerWrappedStacked: false);
            }

            if (this.WrapsChildren && (this.ChildrenLayout == ChildrenLayout.LeftToRightStack || this.ChildrenLayout == ChildrenLayout.TopToBottomStack))
            {
                var mainSizeUsedForWrapping = this.ChildrenLayout == ChildrenLayout.LeftToRightStack
                    ? mContainedObjectAsIpso.Width
                    : mContainedObjectAsIpso.Height;
                // Now we can update all children that are wrapped:
                UpdateChildren(childrenUpdateDepth, ChildType.StackedWrapped, skipIgnoreByParentSize: false, trackChildVisits);
                if (widthDependsOnChildren || heightDependsOnChildren)
                {
                    // Both axes: wrapping couples them, so a main-axis change moves children across lines
                    // and changes the cross-axis size even when only one axis was requested.
                    UpdateDimensions(parentWidth, parentHeight, xOrY: null, considerWrappedStacked: true);

                    var mainSize = this.ChildrenLayout == ChildrenLayout.LeftToRightStack
                        ? mContainedObjectAsIpso.Width
                        : mContainedObjectAsIpso.Height;
                    if (mainSize != mainSizeUsedForWrapping)
                    {
                        // The children wrapped against a main-axis size measured before they were (a
                        // stack sized to its children with a max), so wrap and measure again at the
                        // measured size.
                        UpdateChildren(childrenUpdateDepth, ChildType.StackedWrapped, skipIgnoreByParentSize: false, trackChildVisits);
                        UpdateDimensions(parentWidth, parentHeight, xOrY: null, considerWrappedStacked: true);
                    }
                }
            }

            if (mContainedObjectAsIpso is ITextureCoordinate)
            {
                UpdateTextureCoordinatesDimensionBased();
            }

            // If the update is "deep" then we want to refresh the text texture.
            // Otherwise it may have been something shallow like a reposition.
            // -----------------------------------------------------------------------------
            // Update December 3, 2022 - This if-check causes lots of performance issues
            // If a text object is updating itself and its parent needs to update, then if
            // children depth > 0, then the parent update will cause all other children to update
            // which is very expensive. We now do enough checks at the property level to prevent the
            // text from updating unnecessarily, so let's change this to prevent parents from updating
            // all of their children:
            //if (mContainedObjectAsIpso is Text asText && childrenUpdateDepth > 0)
            if (mContainedObjectAsIpso is IText asText)
            {
                // Only if the width or height have changed:
                if (mContainedObjectAsIpso.Width != widthBeforeLayout ||
                    mContainedObjectAsIpso.Height != heightBeforeLayout)
                {
                    asText.SetNeedsRefreshToTrue();
                    asText.UpdatePreRenderDimensions();
                }
            }

            // See the above call to UpdateTextureCoordiantes
            // on why this is called both before and after UpdateDimensions
            if (mContainedObjectAsIpso is ITextureCoordinate)
            {
                UpdateTextureCoordinatesNotDimensionBased();
            }


            widthAtPlacement = mContainedObjectAsIpso.Width;
            heightAtPlacement = mContainedObjectAsIpso.Height;

            // A size that is a percent of the other axis follows it, and an origin or position unit other than
            // the top-left reads this element's size, so the axis not asked for moves when its size did. A parent
            // laying out its child one axis at a time places it in full afterwards.
            XOrY? axisToPlace = xOrY;
            if (parentUpdateType != ParentUpdateType.None &&
                ((xOrY == XOrY.X && heightAtPlacement != heightBeforeLayout) ||
                (xOrY == XOrY.Y && widthAtPlacement != widthBeforeLayout)))
            {
                axisToPlace = null;
            }
            UpdatePosition(parentWidth, parentHeight, axisToPlace, absoluteParentRotation, isParentFlippedHorizontally);

            if (GetIfParentStacks())
            {
                RefreshParentRowColumnDimensionForThis();
            }

        }

        // A wrapping stack lays its children out in the wrap pass above whatever the depth, and that pass places the
        // ones whose position or size comes from siblings (a Ratio size, a position from the line) only as far as
        // the lines known by then allow. The pass below finishes them, so a shallow layout of a wrapping stack
        // has to run it too, or it leaves those children somewhere a full layout would not put them (#6315).
        var isWrappingStack = WrapsChildren &&
            (ChildrenLayout == ChildrenLayout.LeftToRightStack || ChildrenLayout == ChildrenLayout.TopToBottomStack);

        // Without children the pass below visits nothing and its re-measure check finds no child that could
        // change it; only a wrapping stack re-measures regardless, so it still runs the pass.
        var isLeaf = mContainedObjectAsIpso != null && Children.Count == 0 && !isWrappingStack;

        if (!isLeaf && (childrenUpdateDepth > 0 || (isWrappingStack && mContainedObjectAsIpso != null)))
        {
            UpdateChildren(childrenUpdateDepth, ChildType.All, skipIgnoreByParentSize: false, trackChildVisits, alreadyUpdated: fullyUpdatedChildren);

            // An event handler that removes or moves a child during a pass makes the pass skip another one. The limit
            // is for a handler that changes the children in every pass.
            for (int i = 0; i < MaxPassesForChangedChildren && _childrenChangeCount != childrenChangesLaidOut; i++)
            {
                childrenChangesLaidOut = _childrenChangeCount;
                UpdateChildren(childrenUpdateDepth, ChildType.All, skipIgnoreByParentSize: false, trackChildVisits);
            }

            var sizeDependsOnChildren = this.WidthUnits == DimensionUnitType.RelativeToChildren ||
                this.WidthUnits == DimensionUnitType.RelativeToMaxParentOrChildren ||
                this.HeightUnits == DimensionUnitType.RelativeToChildren ||
                this.HeightUnits == DimensionUnitType.RelativeToMaxParentOrChildren;

            var canOneDimensionChangeOtherDimension = false;

            if (this.mContainedObjectAsIpso == null)
            {
                for (int i = 0; i < this.mWhatThisContains.Count; i++)
                {
                    canOneDimensionChangeOtherDimension = GetIfOneDimensionCanChangeOtherDimension(mWhatThisContains[i]);

                    if (canOneDimensionChangeOtherDimension)
                    {
                        break;
                    }
                }
            }
            else
            {
                for (int i = 0; i < this.Children.Count; i++)
                {
                    var child = Children[i];

                    canOneDimensionChangeOtherDimension = GetIfOneDimensionCanChangeOtherDimension(child);

                    if (canOneDimensionChangeOtherDimension)
                    {
                        break;
                    }
                }
            }

            // A wrapping stack's lines form against the positions its children had when it wrapped. A child
            // that was not part of the wrap pass (a Ratio or percent size, a position from the parent)
            // is only laid out in the pass above, and it moves the children stacked after it, so the
            // lines and with them the stack's size can differ from what was measured.
            // Without a renderable (such as a Screen) there is no size of our own to re-measure.
            if (sizeDependsOnChildren && (canOneDimensionChangeOtherDimension || isWrappingStack) && mContainedObjectAsIpso != null)
            {
                float widthBeforeSecondLayout = mContainedObjectAsIpso.Width;
                float heightBeforeSecondLayout = mContainedObjectAsIpso.Height;

                UpdateDimensions(parentWidth, parentHeight, xOrY, considerWrappedStacked: true);

                if (widthBeforeSecondLayout != mContainedObjectAsIpso.Width ||
                    heightBeforeSecondLayout != mContainedObjectAsIpso.Height)
                {
                    // The size changed after this was placed, and an origin other than the top-left puts it
                    // relative to its own size. Children that read this size, including ones ignored by it,
                    // were laid out against the old one.
                    widthAtPlacement = mContainedObjectAsIpso.Width;
                    heightAtPlacement = mContainedObjectAsIpso.Height;
                    UpdatePosition(parentWidth, parentHeight, xOrY, absoluteParentRotation, isParentFlippedHorizontally);
                    UpdateChildren(childrenUpdateDepth, ChildType.BothAbsoluteAndRelative, skipIgnoreByParentSize: false, trackChildVisits);
                }

            }
        }

        // #3066: propagated climb (see the gate near the top of this method). We were reached via a
        // descendant's climb (gateClimbOnSizeChange == true) and have now laid out locally; continue
        // upward only if our own measured size or position actually changed. Otherwise our
        // contribution to the parent is unchanged and relaying out the parent's other children (e.g.
        // every sibling in a stack) would be wasted O(N) work. Without a renderable we can't measure
        // a delta, so climb to stay safe.
        float finalWidth = mContainedObjectAsIpso?.Width ?? 0;
        float finalHeight = mContainedObjectAsIpso?.Height ?? 0;
        var sizeOrPositionChanged = mContainedObjectAsIpso == null
            || widthBeforeLayout != finalWidth
            || heightBeforeLayout != finalHeight
            || xBeforeLayout != mContainedObjectAsIpso.X
            || yBeforeLayout != mContainedObjectAsIpso.Y;

        // RelativeToMaxParentOrChildren takes the max of this element's own content size and its
        // parent's size, so a content change here can be masked by the (stale) parent size — our own
        // measured size won't change even though the parent's RelativeToChildren size must. Always
        // climb in that case so the parent re-measures from content.
        var dependsOnMaxOfParentOrChildren = this.WidthUnits == DimensionUnitType.RelativeToMaxParentOrChildren
            || this.HeightUnits == DimensionUnitType.RelativeToMaxParentOrChildren;

        // Before the climb, which may place this element again instead of laying it out.
        if (IsConvergedAfterLayout(childrenUpdateDepth, xOrY, isLeaf, changesAtLayoutStart, invalidationsAtLayoutStart,
            widthAfterPreMeasure, heightAfterPreMeasure, widthAtPlacement == finalWidth && heightAtPlacement == finalHeight,
            finalWidth, finalHeight))
        {
            _subtreeLayoutClean = true;
            _cleanEpoch = GetGlobalLayoutInputsEpoch();
        }

        if (gateClimbOnSizeChange && updateParent && GetIfShouldCallUpdateOnParent()
            && (sizeOrPositionChanged || dependsOnMaxOfParentOrChildren))
        {
            this.EffectiveParentGue?.UpdateLayoutInNewSession(parentUpdateType, childrenUpdateDepth + 1, xOrY: null, gateClimbOnSizeChange: true);
            ChildrenUpdatingParentLayoutCalls++;
        }
        if (this.mContainedObjectAsIpso != null)
        {
            _placedAtFinalSize = widthAtPlacement == mContainedObjectAsIpso.Width && heightAtPlacement == mContainedObjectAsIpso.Height;

            if (widthBeforeLayout != mContainedObjectAsIpso.Width ||
                heightBeforeLayout != mContainedObjectAsIpso.Height)
            {
                s_layoutChangeCount++;
                NoteSizeChangeForRatioSiblings(widthBeforeLayout, heightBeforeLayout);
                if (!isInSizeChange && SizeChanged != null)
                {
                    isInSizeChange = true;
                    RaiseLayoutEvent(SizeChanged);
                    isInSizeChange = false;
                }
            }

            if (xBeforeLayout != mContainedObjectAsIpso.X ||
                    yBeforeLayout != mContainedObjectAsIpso.Y)
            {
                s_layoutChangeCount++;
                if (PositionChanged != null)
                {
                    RaiseLayoutEvent(PositionChanged);
                }
            }
        }
        _lastLayoutChangedNothing = s_layoutChangeCount == changesAtLayoutStart;
        // An event above may have run a layout of the stack, which placed this while its own layout was unfinished.
        _settledPlacementVersion = 0;

    }

    #endregion
}
