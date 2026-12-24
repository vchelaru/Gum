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

    // Records the type of update needed when layout resumes
    private void MakeDirty(ParentUpdateType parentUpdateType, int childrenUpdateDepth, XOrY? xOrY, bool invalidateLayout = false)
    {
        RecordGlobalDeferral();
        if (currentDirtyState == null)
        {
            // A resolved record is dropped by nulling currentDirtyState, so the instance is kept and
            // reset here instead of allocating one per hide or suspend (#8218).
            currentDirtyState = _spareDirtyState ??= new DirtyState();
            currentDirtyState.ParentUpdateType = ParentUpdateType.None;
            currentDirtyState.ChildrenUpdateDepth = 0;
            currentDirtyState.XOrY = xOrY;
            currentDirtyState.LastDeferredInvalidationSession = 0;
        }

        if (invalidateLayout)
        {
            // Consecutive top-level deferrals on this element leave the same ancestors dirty. Any
            // intervening layout gets another session; reparenting also discards the previous proof.
            bool nested = s_layoutDepth > 1;
            if (nested || currentDirtyState.LastDeferredInvalidationSession == 0 ||
                currentDirtyState.LastDeferredInvalidationSession != s_session - 1)
            {
                // An interrupted layout can still visit these descendants before returning to its caller.
                InvalidateLayoutPath(markInput: true, flushPending: nested, isMoveOnly: childrenUpdateDepth <= 0);
            }
            currentDirtyState.LastDeferredInvalidationSession = nested ? 0 : s_session;
        }

        currentDirtyState.ParentUpdateType = currentDirtyState.ParentUpdateType | parentUpdateType;
        currentDirtyState.ChildrenUpdateDepth = Math.Max(

            currentDirtyState.ChildrenUpdateDepth, childrenUpdateDepth);

        // If the update is supposed to update all associations, make it null...
        if (xOrY == null)
        {
            currentDirtyState.XOrY = null;
        }
        // If neither are null and they differ, then that means update both, so set it to null
        else if (currentDirtyState.XOrY != null && currentDirtyState.XOrY != xOrY)
        {
            currentDirtyState.XOrY = null;
        }
        // It's not possible to set either X or Y here. That can only happen on initialization
        // of the currentDirtyState
    }

    public void SuspendLayout(bool recursive = false)
    {
        mIsLayoutSuspended = true;

        if (recursive)
        {
            if (this.Children?.Count > 0)
            {
                var count = Children.Count;
                for (int i = 0; i < count; i++)
                {
                    var asGraphicalUiElement = Children[i];
                    asGraphicalUiElement?.SuspendLayout(true);
                }
            }
            else
            {
                for (int i = mWhatThisContains.Count - 1; i > -1; i--)
                {
                    mWhatThisContains[i].SuspendLayout(true);
                }

            }
        }
    }

    /// <summary>
    /// Clears the layout and font dirty state, resulting in no layout logic being
    /// performed on the next resume layout. This method should only be used 
    /// if you intend to manually perform layouts after a layout resume. Otherwise, calling
    /// this can cause layouts to behave incorrectly
    /// </summary>
    public void ClearDirtyLayoutState()
    {
        currentDirtyState = null;
        isFontDirty = false;
        resumeDescendantsOnResume = false;
        // The layout it records is dropped, not done, so this element is not as its last layout left it.
        MarkLayoutInputChanged();
    }

    public void ResumeLayout(bool recursive = false)
    {
        mIsLayoutSuspended = false;

        if (recursive)
        {
            if (!IsAllLayoutSuspended)
            {
                // Descendants resumed one at a time would still be suspended while an ancestor lays them out, and
                // each would then lay its parent out again as it resumed: rows squared for a list (#7239).
                // Ending every suspension first lets the first layout cover the subtree and clear its dirty state.
                ClearLayoutSuspensionRecursive();
                ResumeLayoutUpdateIfDirtyRecursive();
            }
            else
            {
                // The global suspension defers the layout and font flush to whoever lifts it, but this
                // call is still the explicit end of a SuspendLayout(true), which suspended every
                // descendant. Without clearing them here they stay suspended forever, every later
                // UpdateLayout early-outs for them, and they keep a size of 0 (#5707). Dirty state is
                // left in place so the eventual flush lays them out.
                ClearLayoutSuspensionRecursive();
            }
        }
        else
        {
            ExceptionDispatchInfo? eventException;
            BeginLayoutWork();
            try
            {
                ResumeLayoutNonRecursive();
            }
            finally
            {
                eventException = EndLayoutWork();
            }
            eventException?.Throw();
        }
    }

    private void ResumeLayoutNonRecursive()
    {
        if (isFontDirty)
        {
            if (!IsAllLayoutSuspended)
            {
                // Cleared first so the layout the load may run doesn't load the font again.
                isFontDirty = false;
                try
                {
                    this.UpdateToFontValues();
                }
                catch (global::RenderingLibrary.MissingGraphicsContextException)
                {
                    // Still due, for the thread that can load it.
                    isFontDirty = true;
                    throw;
                }
            }
        }
        bool resumeDescendants = resumeDescendantsOnResume && !IsAllLayoutSuspended;
        if (resumeDescendants)
        {
            resumeDescendantsOnResume = false;
        }
        if (currentDirtyState != null)
        {
            UpdateLayout(EffectiveDirtyStateParentUpdateType,
                currentDirtyState.ChildrenUpdateDepth,
                currentDirtyState.XOrY);
        }
        if (resumeDescendants)
        {
            // What the user suspended on a descendant stays suspended.
            ResumeChildrenIfDirty(skipSuspendedChildren: true, StartResumeWalk());
        }

        if (!IsAllLayoutSuspended)
        {
            RaiseLayoutResumed();
        }
    }

    // Call only between BeginLayoutWork and EndLayoutWork.
    private void RaiseLayoutResumed()
    {
        LayoutResumedRaiseCount++;
        if (LayoutResumed != null)
        {
            RaiseLayoutEvent(LayoutResumed);
        }
    }

    // Between SuspendAllLayout and ResumeAllLayout, every element given deferred layout or font work
    // under IsAllLayoutSuspended is listed here, so that work runs afterwards even when it lies outside
    // the subtree the caller flushes, such as a ComboBox's text set by a selection change (#6736).
    // Thread static like the flag it records for.
    [ThreadStatic]
    private static List<GraphicalUiElement>? s_globallyDeferred;
    private bool isListedAsGloballyDeferred;

    private void RecordGlobalDeferral()
    {
        if (s_globallyDeferred != null && IsAllLayoutSuspended && !isListedAsGloballyDeferred)
        {
            isListedAsGloballyDeferred = true;
            DeferredLayoutRecordedCount++;
            s_globallyDeferred.Add(this);
        }
    }

    // One entry per SuspendAllLayout not yet resumed: what it found, for its ResumeAllLayout to restore.
    // A nesting count would stay too high after a missed resume, even once the caller clears
    // IsAllLayoutSuspended directly, and no later pair would end its suspension (#9437).
    [ThreadStatic]
    private static Stack<(bool WasSuspended, bool WasRecording)>? s_allLayoutSuspensions;

    /// <summary>
    /// Sets <see cref="IsAllLayoutSuspended"/> and starts recording the elements whose layout or font work
    /// is deferred, for <see cref="ResumeAllLayout()"/>. When layout is already suspended, the work is left
    /// to whoever suspended it. Called by <c>GumService.SuspendLayout</c>.
    /// </summary>
    internal static void SuspendAllLayout()
    {
        bool wasSuspended = IsAllLayoutSuspended;
        bool wasRecording = !wasSuspended && StartRecordingDeferredLayout();
        (s_allLayoutSuspensions ??= new Stack<(bool, bool)>()).Push((wasSuspended, wasRecording));
    }

    /// <summary>
    /// Ends the last <see cref="SuspendAllLayout"/>. If layout was not suspended before it, clears
    /// <see cref="IsAllLayoutSuspended"/> and runs the work deferred on every recorded element, ancestors
    /// first. Called by <c>GumService.ResumeLayout</c>.
    /// </summary>
    internal static void ResumeAllLayout()
    {
        (bool WasSuspended, bool WasRecording) suspension = default;
        if (s_allLayoutSuspensions?.Count > 0)
        {
            suspension = s_allLayoutSuspensions.Pop();
        }

        if (!suspension.WasSuspended)
        {
            RunDeferredLayout(flushRoot: null, suspension.WasRecording);
        }
    }

    /// <summary>
    /// Ends a <see cref="SuspendAllLayout"/> that was never resumed because the caller cleared
    /// <see cref="IsAllLayoutSuspended"/> directly: runs the work it recorded and stops recording. Otherwise
    /// the record would keep every element deferred later alive. Called by each service's Update, and does
    /// nothing while layout is suspended.
    /// </summary>
    internal static void EndAbandonedLayoutSuspension()
    {
        if (IsAllLayoutSuspended)
        {
            return;
        }
        s_allLayoutSuspensions?.Clear();
        if (s_globallyDeferred != null)
        {
            RunDeferredLayout(flushRoot: null, keepRecording: false);
        }
    }

    // Returns whether an outer suspension was already recording. That happens when its flag was cleared for a
    // while, as GumSKElement.ForceGumLayout does.
    private static bool StartRecordingDeferredLayout()
    {
        bool wasRecording = s_globallyDeferred != null;
        IsAllLayoutSuspended = true;
        s_globallyDeferred ??= new List<GraphicalUiElement>();
        return wasRecording;
    }

    private static void RunDeferredLayout(GraphicalUiElement? flushRoot, bool keepRecording)
    {
        List<GraphicalUiElement>? deferred = s_globallyDeferred;
        s_globallyDeferred = keepRecording ? new List<GraphicalUiElement>() : null;
        IsAllLayoutSuspended = false;

        DeferredLayoutFlushCount++;
        ExceptionDispatchInfo? eventException;
        BeginLayoutWork();
        try
        {
            flushRoot?.ResumeDeferredLayoutKeepingSuspensions();
            if (deferred != null)
            {
                RunRecordedDeferredLayout(deferred);
            }
        }
        finally
        {
            eventException = EndLayoutWork();
        }
        eventException?.Throw();
    }

    /// <summary>
    /// Runs <paramref name="change"/> with every layout deferred. Unless an outer caller is already
    /// deferring, it then runs the deferred work under <paramref name="flushRoot"/> and on every other
    /// element the change gave deferred work, ancestors first. A SuspendLayout a caller set stays in
    /// place with its work left for its ResumeLayout.
    /// </summary>
    internal static void RunWithAllLayoutSuspended(Action change, GraphicalUiElement? flushRoot)
    {
        if (IsAllLayoutSuspended)
        {
            change();
            return;
        }

        bool wasRecording = StartRecordingDeferredLayout();
        bool completed = false;
        try
        {
            change();
            completed = true;
        }
        finally
        {
            if (!completed)
            {
                // No flush runs here. An outer recording keeps the elements for its own flush; without one
                // they must be recordable by the next change.
                if (!wasRecording)
                {
                    foreach (GraphicalUiElement element in s_globallyDeferred!)
                    {
                        element.isListedAsGloballyDeferred = false;
                    }
                    s_globallyDeferred = null;
                }
                IsAllLayoutSuspended = false;
            }
        }

        RunDeferredLayout(flushRoot, wasRecording);
    }

    private static void RunRecordedDeferredLayout(List<GraphicalUiElement> deferred)
    {
        List<(int depth, GraphicalUiElement element)>? pending = null;
        foreach (GraphicalUiElement element in deferred)
        {
            element.isListedAsGloballyDeferred = false;
            // Layout left on a hidden element is resolved when it is shown, so only its font work runs here.
            bool hasWork = element.isFontDirty ||
                (element.currentDirtyState != null && !element.IsHiddenWithinRenderTarget());
            if (hasWork)
            {
                int depth = 0;
                for (GraphicalUiElement? parent = element.Parent; parent != null; parent = parent.Parent)
                {
                    depth++;
                }
                (pending ??= new List<(int, GraphicalUiElement)>()).Add((depth, element));
            }
        }
        if (pending == null)
        {
            return;
        }

        // Ancestors first, so a descendant whose work an ancestor's flush already ran is skipped.
        pending.Sort((a, b) => a.depth.CompareTo(b.depth));
        foreach ((int _, GraphicalUiElement element) in pending)
        {
            if (element.currentDirtyState == null && !element.isFontDirty)
            {
                continue;
            }
            // A suspended element keeps its work, and a suspended ancestor stops the climb, so a
            // SuspendLayout the caller set still holds its work for its ResumeLayout.
            element.ResumeDeferredLayoutKeepingSuspensions();
        }
    }

    /// <summary>
    /// Runs the layout and font work deferred on this element and its descendants while
    /// <see cref="IsAllLayoutSuspended"/> was set, without ending any <see cref="SuspendLayout"/>
    /// a caller set on them. A suspended element keeps its pending work, and its descendants' work,
    /// for its own <see cref="ResumeLayout"/>.
    /// </summary>
    internal void ResumeDeferredLayoutKeepingSuspensions()
    {
        if (IsAllLayoutSuspended)
        {
            return;
        }
        if (mIsLayoutSuspended)
        {
            resumeDescendantsOnResume = true;
            return;
        }
        ResumeLayoutUpdateIfDirtyRecursive(skipSuspendedChildren: true);
    }

    private void ClearLayoutSuspensionRecursive()
    {
        if (mIsLayoutSuspended)
        {
            mIsLayoutSuspended = false;
            // A layout or font load skipped while suspended may be left to a flush that never reaches this element.
            // One that skipped nothing is still as its last layout left it.
            if (currentDirtyState != null || isFontDirty || resumeDescendantsOnResume)
            {
                MarkLayoutInputChanged();
            }
        }

        if (this.Children?.Count > 0)
        {
            var count = Children.Count;
            for (int i = 0; i < count; i++)
            {
                Children[i].ClearLayoutSuspensionRecursive();
            }
        }
        else
        {
            for (int i = mWhatThisContains.Count - 1; i > -1; i--)
            {
                mWhatThisContains[i].ClearLayoutSuspensionRecursive();
            }
        }
    }

    // The entry point of a resume walk. Fonts of every element not suspended are loaded here, once, before any
    // layout runs; the walk itself (ResumeLayoutUpdateIfDirtyRecursiveCore) loads only the element it is on, for
    // the ones that were still suspended here. Loading the whole subtree at every element made the walk cost
    // the sum of every element's depth (#7732).
    private bool ResumeLayoutUpdateIfDirtyRecursive(bool skipSuspendedChildren = false)
    {
        // mIsLayoutSuspended must be cleared BEFORE calling UpdateFontRecursive so that this
        // element's isFontDirty check inside UpdateFontRecursive passes.
        mIsLayoutSuspended = false;
        bool didCallUpdateLayout;
        ExceptionDispatchInfo? eventException;
        BeginLayoutWork();
        try
        {
            UpdateFontRecursive();
            didCallUpdateLayout = ResumeLayoutUpdateIfDirtyRecursiveCore(skipSuspendedChildren, StartResumeWalk());
        }
        finally
        {
            eventException = EndLayoutWork();
        }
        eventException?.Throw();
        return didCallUpdateLayout;
    }

    private bool ResumeLayoutUpdateIfDirtyRecursiveCore(bool skipSuspendedChildren, long walk)
    {
        // Cleared before the font check so it passes for this element. Children are still
        // suspended at this point if they were suspended when the walk began; their suspension is
        // cleared when we recurse below, and they load their own font then.
        mIsLayoutSuspended = false;
        resumeDescendantsOnResume = false;
        LoadFontIfDirty();

        var didCallUpdateLayout = false;

        if (currentDirtyState != null)
        {
            bool isHidden = IsHiddenForResume();
            // A hidden element's own layout is resolved when it is shown. What its parent has to hear about (a
            // change made to it while suspended) is passed on once; a record left by its parent visiting it while
            // hidden asks nothing of the parent, so it is not passed on again on every resume (#6702).
            if (!isHidden || currentDirtyState.ParentUpdateType != ParentUpdateType.None)
            {
                didCallUpdateLayout = true;
                UpdateLayout(EffectiveDirtyStateParentUpdateType,
                    currentDirtyState.ChildrenUpdateDepth,
                    currentDirtyState.XOrY);
                if (isHidden && currentDirtyState != null)
                {
                    // The parent has been told; what is left is this element's own layout for when it is shown.
                    currentDirtyState.ParentUpdateType = ParentUpdateType.None;
                }
            }
        }

        ResumeChildrenIfDirty(skipSuspendedChildren, walk);

        RaiseLayoutResumed();

        return didCallUpdateLayout;
    }

    private bool IsHiddenForResume() =>
        !AreUpdatesAppliedWhenInvisible && mContainedObjectAsIVisible != null &&
        this.IsHiddenWithinRenderTarget();

    // Goes up with every child added, removed or moved, so a walk over the children can tell that an event handler
    // changed them.
    private int _childrenChangeCount;

    // The last resume walk that reached this element. Numbers come from one counter, so a later walk has a higher one.
    private long _lastResumeWalk;
    private static long s_lastResumeWalk;

    private static long StartResumeWalk() => System.Threading.Interlocked.Increment(ref s_lastResumeWalk);

    private void ResumeChildrenIfDirty(bool skipSuspendedChildren, long walk)
    {
        int changeCount = _childrenChangeCount;
        if (this.Children?.Count > 0)
        {
            for (int i = 0; i < Children.Count; i++)
            {
                GraphicalUiElement child = Children[i];
                if (_appendWalk != AppendWalk.None && child._settledAppendWalk == _appendWalk)
                {
                    continue;
                }
                int invalidationsBefore = s_layoutInvalidationCount;
                bool wasResumed = child.ResumeAsChild(skipSuspendedChildren, walk);
                if (wasResumed && _appendWalk != AppendWalk.None && s_layoutInvalidationCount == invalidationsBefore)
                {
                    child._settledAppendWalk = _appendWalk;
                }
                if (_childrenChangeCount != changeCount)
                {
                    // An event handler changed the children, so one not resumed yet can be anywhere in the list now.
                    changeCount = _childrenChangeCount;
                    i = -1;
                }
            }
        }
        else
        {
            for (int i = 0; i < mWhatThisContains.Count; i++)
            {
                mWhatThisContains[i].ResumeAsChild(skipSuspendedChildren, walk);
                if (_childrenChangeCount != changeCount)
                {
                    changeCount = _childrenChangeCount;
                    i = -1;
                }
            }
        }
    }

    // Returns false if this was left as it is.
    private bool ResumeAsChild(bool skipSuspendedChildren, long walk)
    {
        if (_lastResumeWalk >= walk)
        {
            return false;
        }
        if (skipSuspendedChildren && mIsLayoutSuspended)
        {
            // Left pending as the user suspended it, but its descendants are not the user's: whoever
            // resumes it gives them what they skipped.
            resumeDescendantsOnResume = true;
            return false;
        }
        _lastResumeWalk = walk;
        ResumeLayoutUpdateIfDirtyRecursiveCore(skipSuspendedChildren, walk);
        return true;
    }
}
