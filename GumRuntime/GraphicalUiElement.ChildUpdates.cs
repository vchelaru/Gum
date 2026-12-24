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

public partial class GraphicalUiElement
{

    #region Get Child Layout Type

    ChildType GetChildLayoutType(GraphicalUiElement parent)
    {
        var parentLayout = GetParentChildrenLayoutForThis(parent);
        var doesParentWrapStack = parent.WrapsChildren && (parentLayout == ChildrenLayout.LeftToRightStack || parentLayout == ChildrenLayout.TopToBottomStack);

        var parentWidthDependencyType = parent.WidthUnits.GetDependencyType();
        var parentHeightDependencyType = parent.HeightUnits.GetDependencyType();

        // RelativeToMaxParentOrChildren also depends on children, so its size isn't final until they are measured.
        // A size that is a percent of the other axis is final only once that axis is (#5930).
        var isParentWidthNoDependencyOrOnParent = (parentWidthDependencyType == HierarchyDependencyType.NoDependency || parentWidthDependencyType == HierarchyDependencyType.DependsOnParent) &&
            parent.WidthUnits != DimensionUnitType.RelativeToMaxParentOrChildren &&
            !(IsSizedFromOtherDimension(parent.WidthUnits) && IsMeasuredFromChildren(parent.HeightUnits));
        var isParentHeightNoDependencyOrOnParent = (parentHeightDependencyType == HierarchyDependencyType.NoDependency || parentHeightDependencyType == HierarchyDependencyType.DependsOnParent) &&
            parent.HeightUnits != DimensionUnitType.RelativeToMaxParentOrChildren &&
            !(IsSizedFromOtherDimension(parent.HeightUnits) && IsMeasuredFromChildren(parent.WidthUnits));

        // In a wrapping stack the line, not the parent, is the parent for cross-axis position (#5802),
        // so a position measured from it does not wait on a parent sized by its children.
        var wrappedLineAxis = GetWrappedLineAxis(parent);
        var isXPositionedFromLine = wrappedLineAxis == XOrY.X && IsPositionedFromWrappedLineSize(XOrY.X);
        var isYPositionedFromLine = wrappedLineAxis == XOrY.Y && IsPositionedFromWrappedLineSize(XOrY.Y);

        var isAbsolute = (mWidthUnit.GetDependencyType() != HierarchyDependencyType.DependsOnParent || isParentWidthNoDependencyOrOnParent) &&
                        (mHeightUnit.GetDependencyType() != HierarchyDependencyType.DependsOnParent || isParentHeightNoDependencyOrOnParent) &&
                        (mWidthUnit.GetDependencyType() != HierarchyDependencyType.DependsOnSiblings) &&
                        (mHeightUnit.GetDependencyType() != HierarchyDependencyType.DependsOnSiblings) &&

            (mXUnits == GeneralUnitType.PixelsFromSmall || isXPositionedFromLine ||
             (mXUnits == GeneralUnitType.PixelsFromMiddle && isParentWidthNoDependencyOrOnParent) ||
             (mXUnits == GeneralUnitType.PixelsFromLarge && isParentWidthNoDependencyOrOnParent) ||
#pragma warning disable CS0618 // PixelsFromMiddleInverted is obsolete but still loads from older projects
             (mXUnits == GeneralUnitType.PixelsFromMiddleInverted && isParentWidthNoDependencyOrOnParent)) &&
#pragma warning restore CS0618

            (mYUnits == GeneralUnitType.PixelsFromSmall || isYPositionedFromLine ||
             (mYUnits == GeneralUnitType.PixelsFromMiddle && isParentHeightNoDependencyOrOnParent) ||
             (mYUnits == GeneralUnitType.PixelsFromLarge && isParentHeightNoDependencyOrOnParent) ||
#pragma warning disable CS0618 // PixelsFromMiddleInverted is obsolete but still loads from older projects
             (mYUnits == GeneralUnitType.PixelsFromMiddleInverted && isParentHeightNoDependencyOrOnParent) ||
#pragma warning restore CS0618
             // A non-Text parent's baseline is its bottom edge, so this depends on parent height like PixelsFromLarge.
             (mYUnits == GeneralUnitType.PixelsFromBaseline && isParentHeightNoDependencyOrOnParent));

        if (doesParentWrapStack)
        {
            return isAbsolute ? ChildType.StackedWrapped : ChildType.Relative;
        }
        else
        {
            return isAbsolute ? ChildType.Absolute : ChildType.Relative;
        }
    }

    ChildType GetChildLayoutType(XOrY xOrY, GraphicalUiElement parent)
    {
        bool isAbsolute;
        var parentLayout = GetParentChildrenLayoutForThis(parent);
        var doesParentWrapStack = parent.WrapsChildren && (parentLayout == ChildrenLayout.LeftToRightStack || parentLayout == ChildrenLayout.TopToBottomStack);

        if (xOrY == XOrY.X)
        {
            var widthUnitDependencyType = mWidthUnit.GetDependencyType();
            // RelativeToMaxParentOrChildren can compute a meaningful children-based size
            // without the parent, so treat it as Absolute for parent sizing purposes.
            // A Ratio width is sized from the parent's remaining space, so it can't size the parent either.
            var isNotParentDependent = (widthUnitDependencyType != HierarchyDependencyType.DependsOnParent &&
                    widthUnitDependencyType != HierarchyDependencyType.DependsOnSiblings) ||
                this.WidthUnits.GetDependencyType() == HierarchyDependencyType.NoDependency ||
                mWidthUnit == DimensionUnitType.RelativeToMaxParentOrChildren;
            var isPositionedFromLine = GetWrappedLineAxis(parent) == XOrY.X && IsPositionedFromWrappedLineSize(XOrY.X);
            if (isNotParentDependent && mWidthUnit == DimensionUnitType.PercentageOfOtherDimension &&
                IsSizeFollowingParentContentSize(XOrY.X, parent))
            {
                isNotParentDependent = false;
            }
            isAbsolute = isNotParentDependent &&
                (isPositionedFromLine || mXUnits == GeneralUnitType.PixelsFromLarge || mXUnits == GeneralUnitType.PixelsFromMiddle ||
#pragma warning disable CS0618 // PixelsFromMiddleInverted is obsolete but still loads from older projects
                    mXUnits == GeneralUnitType.PixelsFromSmall || mXUnits == GeneralUnitType.PixelsFromMiddleInverted);
#pragma warning restore CS0618

        }
        else // Y
        {
            var heightUnitDependencyType = mHeightUnit.GetDependencyType();
            var isNotParentDependent = (heightUnitDependencyType != HierarchyDependencyType.DependsOnParent &&
                    heightUnitDependencyType != HierarchyDependencyType.DependsOnSiblings) ||
                this.HeightUnits.GetDependencyType() == HierarchyDependencyType.NoDependency ||
                mHeightUnit == DimensionUnitType.RelativeToMaxParentOrChildren;
            // A wrapping stack measures its RelativeToChildren height from each child's laid-out Y.
            // A Y measured from the parent's height (PixelsFromLarge, etc.) isn't refreshed before that
            // measure, so counting it lets a stale parent height sustain or ratchet itself.
            // In a wrapping LeftToRightStack the Y is measured from the child's row instead (#5802).
            var parentHeightDependencyType = parent.HeightUnits.GetDependencyType();
            var canPositionFromParentHeightCount = !doesParentWrapStack ||
                parentHeightDependencyType == HierarchyDependencyType.NoDependency ||
                parentHeightDependencyType == HierarchyDependencyType.DependsOnParent;
            var isPositionedFromLine = GetWrappedLineAxis(parent) == XOrY.Y && IsPositionedFromWrappedLineSize(XOrY.Y);
            if (isNotParentDependent && mHeightUnit == DimensionUnitType.PercentageOfOtherDimension &&
                IsSizeFollowingParentContentSize(XOrY.Y, parent))
            {
                isNotParentDependent = false;
            }
            isAbsolute = isNotParentDependent &&
                (mYUnits == GeneralUnitType.PixelsFromSmall || isPositionedFromLine ||
                    ((mYUnits == GeneralUnitType.PixelsFromLarge || mYUnits == GeneralUnitType.PixelsFromMiddle ||
#pragma warning disable CS0618 // PixelsFromMiddleInverted is obsolete but still loads from older projects
                    mYUnits == GeneralUnitType.PixelsFromMiddleInverted ||
#pragma warning restore CS0618
                    mYUnits == GeneralUnitType.PixelsFromBaseline) &&
                    canPositionFromParentHeightCount));

        }

        if (doesParentWrapStack)
        {
            return isAbsolute ? ChildType.StackedWrapped : ChildType.Relative;
        }
        else
        {
            return isAbsolute ? ChildType.Absolute : ChildType.Relative;
        }
    }

    /// <summary>
    /// Whether this child's size on <paramref name="axis"/> (a PercentageOfOtherDimension) is a multiple of the
    /// parent's own content size, so the parent would need a size that is a multiple of itself. That is the
    /// case when the child's other axis is sized from the parent (a percent of it, relative to it, or the larger
    /// of it and the child's content), and the parent follows that same axis as
    /// a percent of its other axis, which is sized from the parent's children. The parent ignores such a
    /// child, like any child sized from its parent.
    /// </summary>
    private bool IsSizeFollowingParentContentSize(XOrY axis, GraphicalUiElement parent)
    {
        var otherAxisUnits = axis == XOrY.X ? mHeightUnit : mWidthUnit;
        if (otherAxisUnits != DimensionUnitType.PercentageOfParent && otherAxisUnits != DimensionUnitType.RelativeToParent &&
            otherAxisUnits != DimensionUnitType.RelativeToMaxParentOrChildren && otherAxisUnits != DimensionUnitType.Ratio)
        {
            return false;
        }

        // The parent axis the child's other axis follows, and the parent's axis that one is a percent of.
        var parentFollowedUnits = axis == XOrY.X ? parent.mHeightUnit : parent.mWidthUnit;
        if (parentFollowedUnits != DimensionUnitType.PercentageOfOtherDimension)
        {
            return false;
        }

        var parentOtherUnits = axis == XOrY.X ? parent.mWidthUnit : parent.mHeightUnit;
        return parentOtherUnits == DimensionUnitType.RelativeToChildren ||
            parentOtherUnits == DimensionUnitType.RelativeToMaxParentOrChildren;
    }

    #endregion

    bool DoesDimensionNeedUpdateFirstForRatio(DimensionUnitType unitType) =>
        unitType == DimensionUnitType.RelativeToChildren ||
        unitType == DimensionUnitType.PercentageOfOtherDimension ||
        unitType == DimensionUnitType.PercentageOfSourceFile ||
        unitType == DimensionUnitType.MaintainFileAspectRatio ||
        unitType == DimensionUnitType.ScreenPixel ||
        unitType == DimensionUnitType.RelativeToMaxParentOrChildren;

    /// <param name="childrenUpdateDepth">How many levels below this element are laid out.</param>
    /// <param name="childrenUpdateType">Which children are laid out in full; the others are laid out on the axes they can be.</param>
    /// <param name="skipIgnoreByParentSize">Whether children ignored by this element's size are left out.</param>
    /// <param name="trackChildVisits">Whether a child may be laid out more than once in this session, so its visits
    /// are recorded and a repeat can be cut down to placing it (see Repeated child layouts). False when this
    /// element is laid out once and visits each child once, where recording only costs.</param>
    /// <param name="alreadyUpdated">Children already laid out in full, which this pass leaves alone.</param>
    /// <param name="newlyUpdated">Collects the children this pass lays out in full.</param>
    private void UpdateChildren(int childrenUpdateDepth, ChildType childrenUpdateType, bool skipIgnoreByParentSize, bool trackChildVisits, HashSet<GraphicalUiElement>? alreadyUpdated = null, HashSet<GraphicalUiElement>? newlyUpdated = null)
    {
        if (mContainedObjectAsIpso != null && _childrenWrapper.Count == 0)
        {
            return;
        }
        bool isEveryChildTypePass = childrenUpdateType == ChildType.All || childrenUpdateType == ChildType.BothAbsoluteAndRelative;

        bool CanDoFullUpdate(ChildType thisChildUpdateType, GraphicalUiElement childGue)
        {
            if (skipIgnoreByParentSize && childGue.IgnoredByParentSize)
            {
                return false;
            }

            return
                isEveryChildTypePass ||
                (childrenUpdateType == ChildType.Absolute && thisChildUpdateType == ChildType.Absolute) ||
                (childrenUpdateType == ChildType.Relative && (thisChildUpdateType == ChildType.Relative || thisChildUpdateType == ChildType.BothAbsoluteAndRelative)) ||
                (childrenUpdateType == ChildType.StackedWrapped && thisChildUpdateType == ChildType.StackedWrapped);
        }
        if (this.mContainedObjectAsIpso == null)
        {
            // Same ratio-first pass as the renderable branch below: Ratio children read their
            // siblings' sizes, so size the siblings that must be measured first.
            bool doesAnyChildUseRatio = false;
            bool doesAnyChildNeedUpdateFirst = false;
            for (int i = 0; i < mWhatThisContains.Count; i++)
            {
                var child = mWhatThisContains[i];
                if (child.Parent == null || child.Parent == this)
                {
                    doesAnyChildUseRatio |= child.WidthUnits == DimensionUnitType.Ratio || child.HeightUnits == DimensionUnitType.Ratio;
                    doesAnyChildNeedUpdateFirst |= DoesDimensionNeedUpdateFirstForRatio(child.WidthUnits) || DoesDimensionNeedUpdateFirstForRatio(child.HeightUnits);
                }
            }
            long previousRatioPass = doesAnyChildUseRatio ? BeginRatioSiblingPass() : 0;
            try
            {
                if (doesAnyChildUseRatio && doesAnyChildNeedUpdateFirst)
                {
                    for (int i = 0; i < mWhatThisContains.Count; i++)
                    {
                        var child = mWhatThisContains[i];
                        child._cachedSiblingIndex = i;
                        if ((child.Parent == null || child.Parent == this) &&
                            (DoesDimensionNeedUpdateFirstForRatio(child.WidthUnits) || DoesDimensionNeedUpdateFirstForRatio(child.HeightUnits)))
                        {
                            LayOutScreenChild(child);
                        }
                    }
                }

                for (int i = 0; i < mWhatThisContains.Count; i++)
                {
                    var child = mWhatThisContains[i];
                    child._cachedSiblingIndex = i;
                    // Victor Chelaru
                    // January 10, 2017
                    // I think we may not want to update any children which
                    // have parents, because they'll get updated through their
                    // parents...
                    if (child.Parent == null || child.Parent == this)
                    {
                        // Without a renderable, children are only updated with ChildType.All, which always allows a full update.
                        LayOutScreenChild(child);
                        newlyUpdated?.Add(child);
                    }
                }
            }
            finally
            {
                if (doesAnyChildUseRatio)
                {
                    EndRatioSiblingPass(previousRatioPass);
                }
            }

            RepositionChildrenAlignedInWrappedLines(mWhatThisContains, parentlessOnly: true);

            void LayOutScreenChild(GraphicalUiElement child)
            {
                float widthBefore = child.mContainedObjectAsIpso?.Width ?? 0;
                float heightBefore = child.mContainedObjectAsIpso?.Height ?? 0;
                child.UpdateLayoutInNewSession(ParentUpdateType.None, childrenUpdateDepth - 1, xOrY: null);

                // UpdateLayout starts a session of its own, so the visits it recorded are already void for this one.
                if (child.NeedsFullDepthLayoutAfterSiblingsResizedIt(childrenUpdateDepth - 1, widthBefore, heightBefore))
                {
                    child.UpdateLayoutInNewSession(ParentUpdateType.None, FullUpdateDepth, xOrY: null);
                }
            }
        }
        else
        {
            // 7/17/2023 - Long explanation about this code:
            // Normally children updating can be done in index order. However, if a child uses Ratio width or height, then the 
            // height of this child depends on its siblings. Since it depends on its siblings, any sibling needs to update first 
            // if it is using a complex WidthUnit or HeightUnit. All other update types (such as absolute) can be determined on the
            // spot when calculating the width of the ratio child.
            // Therefore, we will need to do all RelativeToChildren first if:
            //
            // * Some children use WidthUnits with Ratio, and some children use WidthUnits with RelativeToChildren
            //   --or--
            // * Any children use HeightUnits with Ratios, and some children use HeightUnits with RelativeToChildren
            //
            // If either is the case, then we will first update all children that have the relative properties. Then we'll loop through all of them
            // Note about optimization - if children using relative all come first, then a normal order will satisfy the dependencies.
            // But that makes the code slightly more complex, so I'll bother with that performance optimization later.
            // Update July 6, 2025
            // The above explanation is still true, but we also need to consider that a sibling may be using WidthUnits or HeightUnits that require an update
            // first. Vic has expanded the unit types that also need to be updated first to be:
            // * RelativeToChildren
            // * PercentageOfOtherDimension
            // * PercentageOfSourceFile
            // * MaintainFileAspectRatio
            // * ScreenPixel
            // So we are going to do updates on all siblings that have these types first

            bool doesAnyChildUseRatioWidth = false;
            bool doesAnyChildUseRatioHeight = false;
            bool doesAnyChildNeedWidthUpdatedFirst = false;
            bool doesAnyChildNeedHeightUpdatedFirst = false;

            for (int i = 0; i < this.Children.Count; i++)
            {
                var child = this.Children[i];

                doesAnyChildUseRatioWidth |= child.WidthUnits == DimensionUnitType.Ratio;
                doesAnyChildUseRatioHeight |= child.HeightUnits == DimensionUnitType.Ratio;

                doesAnyChildNeedWidthUpdatedFirst |= DoesDimensionNeedUpdateFirstForRatio(child.WidthUnits);
                doesAnyChildNeedHeightUpdatedFirst |= DoesDimensionNeedUpdateFirstForRatio(child.HeightUnits);
            }

            var shouldUpdateRelativeFirst = (doesAnyChildUseRatioWidth && doesAnyChildNeedWidthUpdatedFirst) || (doesAnyChildUseRatioHeight && doesAnyChildNeedHeightUpdatedFirst);

            // The relative-first pass visits those children once more in the normal pass.
            bool trackVisits = trackChildVisits || shouldUpdateRelativeFirst;

            // Update - if this item stacks, then it cannot mark the children as updated - it needs to do another
            // pass later to update the position of the children in order from top-to-bottom. If we flag as updated,
            // then the pass later that does the actual stacking will skip anything that is flagged as updated.
            // This bug was reproduced as reported in this issue:
            // https://github.com/vchelaru/Gum/issues/141
            var shouldFlagAsUpdated = this.ChildrenLayout == ChildrenLayout.Regular;

            // Set by LayOutChild for a child from an earlier session that it only placed.
            bool wasPlacedOnBothAxes = false;
            bool doesAnyChildUseRatio = doesAnyChildUseRatioWidth || doesAnyChildUseRatioHeight;
            long previousRatioPass = doesAnyChildUseRatio ? BeginRatioSiblingPass() : 0;
            try
            {
                if (shouldUpdateRelativeFirst)
                {
                    for (int i = 0; i < this.Children.Count; i++)
                    {
                        var child = this.Children[i];
                        child._cachedSiblingIndex = i;

                        if ((alreadyUpdated == null || alreadyUpdated.Contains(child) == false))
                        {
                            if (DoesDimensionNeedUpdateFirstForRatio(child.WidthUnits) || DoesDimensionNeedUpdateFirstForRatio(child.HeightUnits))
                            {
                                UpdateChild(child, flagAsUpdated: false);
                            }
                        }
                    }
                }


                if (UseRowColumnPrefixPass && _childrenWrapper.Count > 1 &&
                    ChildrenLayout is ChildrenLayout.TopToBottomStack or ChildrenLayout.LeftToRightStack)
                {
                    BeginRowColumnPass();
                    try
                    {
                        VisitChildren(carryRowSize: true);
                    }
                    finally
                    {
                        EndRowColumnPass();
                    }
                }
                else
                {
                    VisitChildren(carryRowSize: false);
                }
            }
            finally
            {
                if (doesAnyChildUseRatio)
                {
                    EndRatioSiblingPass(previousRatioPass);
                }
            }

            RepositionChildrenAlignedInWrappedLines(this.Children, parentlessOnly: false);

            void VisitChildren(bool carryRowSize)
            {
                // Children from before an append that are where placing them again would put them are skipped (#9639).
                int placementVersion = doesAnyChildUseRatio ? 0 : GetPlacementInputsVersion();
                // Whether every child so far is where a placement under this version puts it, and whether none of
                // them changed since the children after it were placed.
                bool isSettledSoFar = placementVersion != 0;
                bool isUnchangedSoFar = isSettledSoFar;
                XOrY stackingAxis = ChildrenLayout == ChildrenLayout.TopToBottomStack ? XOrY.Y : XOrY.X;
                GraphicalUiElement? lastSkipped = null;

                for (int i = 0; i < _childrenWrapper.Count; i++)
                {
                    var child = _childrenWrapper[i];
                    child._cachedSiblingIndex = i;
                    // A suspended child is still visited, so that resuming it does the layout it missed.
                    if (isUnchangedSoFar && i < _firstAppendedIndex &&
                        child._settledPlacementVersion == placementVersion && !child.mIsLayoutSuspended)
                    {
                        lastSkipped = child;
                        continue;
                    }

                    child._settledPlacementVersion = 0;
                    if (lastSkipped != null)
                    {
                        if (carryRowSize)
                        {
                            RecordRowColumnPass(lastSkipped._cachedSiblingIndex, lastSkipped.StackedRowOrColumnIndex,
                                lastSkipped._settledRowSize, lastSkipped.GetStackedLineDimension(this));
                        }
                        lastSkipped = null;
                    }

                    bool isAlreadyUpdated = alreadyUpdated?.Contains(child) == true;
                    if (isSettledSoFar && i < _firstAppendedIndex && carryRowSize && !isAlreadyUpdated)
                    {
                        wasPlacedOnBothAxes = false;
                        _rowColumnPassChild = child;
                        UpdateChild(child, flagAsUpdated: shouldFlagAsUpdated);

                        isSettledSoFar = wasPlacedOnBothAxes && child.IsPlacedFromCrossAxisOnly(ChildrenLayout) &&
                            _rowColumnPassIndex == i;
                        if (isSettledSoFar)
                        {
                            float stackedEnd = GetStackedEnd(child, stackingAxis);
                            isUnchangedSoFar &= child._settledStackedEnd == stackedEnd &&
                                child._settledRowSize == _rowColumnPassRowSize;
                            child._settledPlacementVersion = placementVersion;
                            child._settledStackedEnd = stackedEnd;
                            child._settledRowSize = _rowColumnPassRowSize;
                        }
                        else
                        {
                            isUnchangedSoFar = false;
                        }
                        continue;
                    }

                    isSettledSoFar = false;
                    isUnchangedSoFar = false;
                    if (!isAlreadyUpdated)
                    {
                        if (carryRowSize)
                        {
                            _rowColumnPassChild = child;
                        }
                        UpdateChild(child, flagAsUpdated: shouldFlagAsUpdated);
                    }
                }
            }

            // Every layout of a child from here goes through this, so a repeat visit can be cut down to placing it.
            void LayOutChild(GraphicalUiElement child, int depth, XOrY? xOrY)
            {
                if ((child._subtreeLayoutClean || IsBeforeAppendedChildren(child)) &&
                    child.WasLaidOutInAnEarlierSessionWithNothingPending())
                {
                    // Its last layout is as good as one in this session if nothing in it changed since: it was
                    // found converged then, or only children appended after it changed.
                    bool isConverged = child.IsConvergedAcrossSessions();
                    if (isConverged ||
                        (IsBeforeAppendedChildren(child) && child._lastLayoutChangedNothing && child._placedAtFinalSize))
                    {
                        child._settledSession = s_session;
                        child._settledAxis = GetAxisCode(null);
                        if (child.TryPlaceInsteadOfLayingOutAgain(xOrY))
                        {
                            if (isConverged)
                            {
                                SubtreeReuseCount++;
                            }
                            wasPlacedOnBothAxes = xOrY == null;
                            return;
                        }
                        child._settledSession = -1;
                    }
                }

                // A depth-limited visit may need the full-depth relayout below, which reads what the visit recorded.
                if (!trackVisits && depth >= FullUpdateDepth / 2)
                {
                    child.UpdateLayoutWithinSession(ParentUpdateType.None, depth, xOrY, gateClimbOnSizeChange: false, mayBeLaidOutAgain: false);
                    return;
                }

                if (child.TryPlaceInsteadOfLayingOutAgain(xOrY))
                {
                    return;
                }

                int changesBefore = s_layoutChangeCount;
                float widthBefore = child.mContainedObjectAsIpso?.Width ?? 0;
                float heightBefore = child.mContainedObjectAsIpso?.Height ?? 0;
                child._layoutRan = false;
                child.UpdateLayoutWithinSession(ParentUpdateType.None, depth, xOrY, gateClimbOnSizeChange: false, mayBeLaidOutAgain: true);

                // A Ratio child is sized by its siblings, so a change somewhere else can resize it even though
                // the depth this pass was given stops short of its descendants, which read its size.
                if (child._layoutRan && child.NeedsFullDepthLayoutAfterSiblingsResizedIt(depth, widthBefore, heightBefore))
                {
                    // The descendants are laid out against a new size, so visits recorded for them earlier in this
                    // session are void.
                    long session = s_session;
                    s_session = System.Threading.Interlocked.Increment(ref s_lastSession);
                    child.UpdateLayoutWithinSession(ParentUpdateType.None, FullUpdateDepth, xOrY, gateClimbOnSizeChange: false, mayBeLaidOutAgain: true);
                    s_session = session;
                }

                if (child._layoutRan)
                {
                    child.RecordVisit(xOrY, changesDuringVisit: s_layoutChangeCount - changesBefore);
                }
            }

            void UpdateChild(GraphicalUiElement child, bool flagAsUpdated)
            {
                // A pass over every child type takes any child, so the child's type is worked out only for a filtered pass.
                var canDoFullUpdate = isEveryChildTypePass
                    ? !(skipIgnoreByParentSize && child.IgnoredByParentSize)
                    : CanDoFullUpdate(child.GetChildLayoutType(this), child);


                if (canDoFullUpdate)
                {
                    // Pass ParentUpdateType.None here so that children do not attempt to update their parent. `this` is
                    // the parent and it's already in an update
                    LayOutChild(child, childrenUpdateDepth - 1, null);
                    if (flagAsUpdated)
                    {
                        newlyUpdated?.Add(child);
                    }
                }
                else
                {
                    // only update absolute layout, and the child has some relative values, but let's see if 
                    // we can do only one axis:
                    if (CanDoFullUpdate(child.GetChildLayoutType(XOrY.X, this), child))
                    {
                        // todo - maybe look at the code below to see if we need to do the same thing here for
                        // width/height updates:
                        LayOutChild(child, childrenUpdateDepth - 1, XOrY.X);
                    }
                    else if (CanDoFullUpdate(child.GetChildLayoutType(XOrY.Y, this), child))
                    {
                        // in this case, the child's Y is going to be updated, but the child's X may depend on 
                        // the parent's width. If so, the parent's width should already be updated, so long as
                        // the width doesn't depend on the children. So...let's see if that's the case:
                        var widthDependencyType = this.WidthUnits.GetDependencyType();
                        if (widthDependencyType != HierarchyDependencyType.DependsOnChildren &&
                            (child.HeightUnits == DimensionUnitType.PercentageOfOtherDimension) || (child.HeightUnits == DimensionUnitType.MaintainFileAspectRatio))
                        {
                            LayOutChild(child, childrenUpdateDepth - 1, null);
                        }
                        else
                        {
                            LayOutChild(child, childrenUpdateDepth - 1, XOrY.Y);

                        }
                    }
                }

            }

        }
    }

    /// <summary>
    /// Whether this Ratio element, laid out by its parent with a depth that stops short of its descendants, came out
    /// a different size, so its descendants (which read its size) have to be laid out against it to full depth.
    /// </summary>
    private bool NeedsFullDepthLayoutAfterSiblingsResizedIt(int depth, float widthBefore, float heightBefore) =>
        depth < FullUpdateDepth / 2 && mContainedObjectAsIpso != null &&
        (mContainedObjectAsIpso.Width != widthBefore || mContainedObjectAsIpso.Height != heightBefore) &&
        (mWidthUnit.GetDependencyType() == HierarchyDependencyType.DependsOnSiblings ||
         mHeightUnit.GetDependencyType() == HierarchyDependencyType.DependsOnSiblings);

    /// <summary>
    /// Repositions the children of this wrapping stack whose cross-axis position is measured from their
    /// line and whose line is now a different size than when they were positioned. A line's size is final
    /// only after its last child is measured, so a child earlier in the line can be placed against a
    /// partial or stale size (#5802). Children aligned to the line's start never need this.
    /// </summary>
    private void RepositionChildrenAlignedInWrappedLines(IList<GraphicalUiElement> children, bool parentlessOnly)
    {
        if (!WrapsChildren || (ChildrenLayout != ChildrenLayout.LeftToRightStack && ChildrenLayout != ChildrenLayout.TopToBottomStack))
        {
            return;
        }

        for (int i = 0; i < children.Count; i++)
        {
            var child = children[i];
            // A suspended child was not laid out in this pass, so no line has recorded it. Its own layout
            // positions it when it resumes.
            if (float.IsNaN(child._wrappedLineSizeUsedForPosition) || child.mContainedObjectAsIpso == null || !child.Visible ||
                child.mIsLayoutSuspended || IsAllLayoutSuspended ||
                (parentlessOnly && child.Parent != null && child.Parent != this))
            {
                continue;
            }

            if (child.GetWrappedLineSize(this) != child._wrappedLineSizeUsedForPosition)
            {
                child._cachedSiblingIndex = i;
                child.UpdatePositionOnly();
            }
        }
    }

    /// <summary>
    /// Whether this element was laid out in an earlier session and nothing has left work recorded on it since
    /// (dirty, suspended, hidden, or a font to load), and whether a layout from its parent now would run rather
    /// than leave it for when it is shown. That alone does not make that layout still hold: a change
    /// below this element can lay out only the part that changed, so the caller also needs this element found
    /// converged (<see cref="IsConvergedAcrossSessions"/>), or to know that only children after it changed.
    /// </summary>
    private bool WasLaidOutInAnEarlierSessionWithNothingPending() =>
        _lastLaidOutSession != 0 && _lastLaidOutSession != s_session &&
        currentDirtyState == null && !mIsLayoutSuspended && !isFontDirty && Visible && mContainedObjectAsIpso != null &&
        // The same skip as a layout from the parent, which records the layout for when an ancestor is shown.
        (AreUpdatesAppliedWhenInvisible || mContainedObjectAsIVisible == null || !this.IsHiddenWithinRenderTarget());

    private static int GetAxisCode(XOrY? xOrY) => xOrY.HasValue ? (int)xOrY.Value : -1;

    /// <summary>
    /// Called by the parent after it laid this element out. If the visit moved or resized nothing, this element
    /// included, remembers it so the parent can place this element instead of laying it out again with the same
    /// inputs later in the session.
    /// </summary>
    private void RecordVisit(XOrY? xOrY, int changesDuringVisit)
    {
        if (changesDuringVisit != 0 || !_placedAtFinalSize)
        {
            return;
        }

        _settledSession = s_session;
        _settledAxis = GetAxisCode(xOrY);
    }

    /// <summary>
    /// If this element was laid out earlier in the same session in a way that changed nothing, and would read
    /// the same from its parent now, places it again (where it goes depends on the siblings before it, which
    /// may have moved) instead of laying it out again, and returns true.
    /// </summary>
    private bool TryPlaceInsteadOfLayingOutAgain(XOrY? xOrY)
    {
        // A layout of both axes also settles a request for one of them. A parent measures a Ratio child on the
        // axis it can before laying it out in full, and every later visit has to find the full one.
        if (_settledSession != s_session || (_settledAxis != GetAxisCode(xOrY) && _settledAxis != GetAxisCode(null)) ||
            mContainedObjectAsIpso == null || !SkipRepeatedChildLayouts)
        {
            return false;
        }

        // A size that comes from the parent is the same as last time only if the parent's size is.
        var widthDependency = mWidthUnit.GetDependencyType();
        var heightDependency = mHeightUnit.GetDependencyType();

        GetParentLayoutInputs(out float parentWidth, out float parentHeight, out float parentAbsoluteRotation,
            out bool isParentFlippedHorizontally);
        if ((widthDependency == HierarchyDependencyType.DependsOnParent && parentWidth != _settledParentWidth) ||
            (heightDependency == HierarchyDependencyType.DependsOnParent && parentHeight != _settledParentHeight))
        {
            return false;
        }

        // A Ratio size comes from the siblings, which are not tracked here, so it is worked out again from them
        // as they are now. It is the same as last time if it comes to the size this was laid out at. With whole-pixel
        // layout that is the size before rounding: a stack continues from it, so a change that rounds the same still
        // moves the siblings after this one.
        if ((widthDependency == HierarchyDependencyType.DependsOnSiblings &&
                ClampToMinMax(GetRatioSize(parentWidth, isWidth: true), _minWidth, _maxWidth) !=
                    (_effectiveSnapLayoutToWholePixels ? _unsnappedWidth : mContainedObjectAsIpso.Width)) ||
            (heightDependency == HierarchyDependencyType.DependsOnSiblings &&
                ClampToMinMax(GetRatioSize(parentHeight, isWidth: false), _minHeight, _maxHeight) !=
                    (_effectiveSnapLayoutToWholePixels ? _unsnappedHeight : mContainedObjectAsIpso.Height)))
        {
            return false;
        }

        // A child's position turns and mirrors with its parent's.
        if (parentAbsoluteRotation != _settledParentRotation || isParentFlippedHorizontally != _settledParentFlipHorizontal)
        {
            return false;
        }

        // In a stack, a whole-pixel size runs between rounded edges, so it moves with the siblings before it.
        if (_effectiveSnapLayoutToWholePixels &&
            (GetSnappedSize(_unsnappedWidth, XOrY.X) != mContainedObjectAsIpso.Width ||
            GetSnappedSize(_unsnappedHeight, XOrY.Y) != mContainedObjectAsIpso.Height))
        {
            return false;
        }

        float xBefore = mContainedObjectAsIpso.X;
        float yBefore = mContainedObjectAsIpso.Y;

        // The same steps a layout takes to place the element, in the same order.
        UpdatePosition(parentWidth, parentHeight, xOrY, parentAbsoluteRotation, isParentFlippedHorizontally);

        if (GetIfParentStacks())
        {
            RefreshParentRowColumnDimensionForThis();
        }

        if (xBefore != mContainedObjectAsIpso.X || yBefore != mContainedObjectAsIpso.Y)
        {
            s_layoutChangeCount++;
            if (PositionChanged != null)
            {
                RaiseLayoutEvent(PositionChanged);
            }
        }

        PlaceOnlyVisitCount++;
        return true;
    }

    private void UpdatePositionOnly()
    {
        GetParentLayoutInputs(out float parentWidth, out float parentHeight, out float parentAbsoluteRotation,
            out bool isParentFlippedHorizontally);

        float xBefore = mContainedObjectAsIpso!.X;
        float yBefore = mContainedObjectAsIpso.Y;

        UpdatePosition(parentWidth, parentHeight, xOrY: null, parentAbsoluteRotation, isParentFlippedHorizontally);

        if (xBefore != mContainedObjectAsIpso.X || yBefore != mContainedObjectAsIpso.Y)
        {
            s_layoutChangeCount++;
            if (PositionChanged != null)
            {
                RaiseLayoutEvent(PositionChanged);
            }
        }
    }

    /// <summary>
    /// The axis on which this child's wrapped line, not the whole parent, is its parent for position:
    /// Y in a wrapping LeftToRightStack, X in a wrapping TopToBottomStack, otherwise null (#5802). A child
    /// the stack skips (<see cref="IgnoredByParentLayout"/>) is in no line.
    /// </summary>
    private XOrY? GetWrappedLineAxis(GraphicalUiElement? parent)
    {
        if (parent == null || !parent.WrapsChildren || ignoredByParentLayout)
        {
            return null;
        }
        return parent.ChildrenLayout switch
        {
            ChildrenLayout.LeftToRightStack => XOrY.Y,
            ChildrenLayout.TopToBottomStack => XOrY.X,
            _ => null,
        };
    }

    /// <summary>
    /// Whether this child's cross-axis position reads its line's size: units measured from the line's
    /// middle, far edge, baseline or as a percentage of it. An origin alone does not.
    /// </summary>
    private bool IsPositionedFromWrappedLineSize(XOrY lineAxis)
    {
        var units = lineAxis == XOrY.X ? mXUnits : mYUnits;
        return units != GeneralUnitType.PixelsFromSmall && units != GeneralUnitType.PercentageOfFile;
    }

    /// <summary>
    /// This child's contribution to its line's cross-axis size, as recorded in the parent's
    /// <see cref="StackedRowOrColumnDimensions"/>. The line counts its children the way a parent sized
    /// to its children does (Width Units docs, "Ignored Width Values"): the offset counts from the edge
    /// it is measured from, ignoring any portion outside the line, and a Percentage-positioned child
    /// counts as 0. A size that depends on the parent counts only when the parent's cross axis is not
    /// sized to its children, since otherwise the two depend on each other (#5802).
    /// </summary>
    private float GetStackedLineDimension(GraphicalUiElement parent)
    {
        if (parent.ChildrenLayout == ChildrenLayout.LeftToRightStack)
        {
            if (IsSizeDependentOnParent(mHeightUnit) && DependsOnChildren(parent.HeightUnits))
            {
                return 0;
            }
            if (mHeightUnit == DimensionUnitType.RelativeToMaxParentOrChildren && DependsOnChildren(parent.HeightUnits) &&
                mContainedObjectAsIpso != null)
            {
                // Its own height reads the parent's, which is measured from this line: only its content counts.
                return ClampToMinMax(GetMaxCellHeight(false, 0) + mHeight, MinHeight, MaxHeight);
            }
            return GetRequiredParentHeightFromEdges();
        }

        if (IsSizeDependentOnParent(mWidthUnit) && DependsOnChildren(parent.WidthUnits))
        {
            return 0;
        }
        if (mWidthUnit == DimensionUnitType.RelativeToMaxParentOrChildren && DependsOnChildren(parent.WidthUnits) &&
            mContainedObjectAsIpso != null)
        {
            // Its own width reads the parent's, which is measured from this line: only its content counts.
            return ClampToMinMax(GetMaxCellWidth(false, 0) + mWidth, MinWidth, MaxWidth);
        }
        return GetRequiredParentWidthFromEdges();
    }

    /// <summary>Whether what is inside this element can change its width or height.</summary>
    private bool IsSizedFromChildren => DependsOnChildren(mWidthUnit) || DependsOnChildren(mHeightUnit);

    private static bool DependsOnChildren(DimensionUnitType units) =>
        units.GetDependencyType() == HierarchyDependencyType.DependsOnChildren ||
        units == DimensionUnitType.RelativeToMaxParentOrChildren;

    // Matches GetChildLayoutType(XOrY, parent): a parent sized to its children ignores such a child.
    private static bool IsSizeDependentOnParent(DimensionUnitType units)
    {
        var dependency = units.GetDependencyType();
        return (dependency == HierarchyDependencyType.DependsOnParent || dependency == HierarchyDependencyType.DependsOnSiblings) &&
            units != DimensionUnitType.RelativeToMaxParentOrChildren;
    }

    /// <summary>
    /// The cross-axis size of the line this child is in so far: the largest child recorded for the line,
    /// including this one.
    /// </summary>
    private float GetWrappedLineSize(GraphicalUiElement parent)
    {
        var ownDimension = GetStackedLineDimension(parent);
        var dimensions = parent.StackedRowOrColumnDimensions;
        var index = StackedRowOrColumnIndex;
        if (dimensions != null && index >= 0 && index < dimensions.Count)
        {
            return System.Math.Max(dimensions[index], ownDimension);
        }
        return ownDimension;
    }
}
