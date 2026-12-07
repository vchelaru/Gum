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
    /// <summary>
    /// Test hook. When false a child that comes in under its row or column's size walks the siblings before it
    /// to find the size again, which is the result carrying the size through a pass has to reproduce exactly.
    /// </summary>
    internal static bool UseRowColumnPrefixPass = true;

    /// <summary>
    /// Test hook. When false every Ratio size walks its siblings for the space they leave and their ratios, which is
    /// the result sharing those totals through a pass has to reproduce exactly.
    /// </summary>
    internal static bool CacheRatioSiblingTotals = true;

    // A child that comes in under its row's size may be the one that set it, so the size is found again from the
    // children before it. Through one ordered pass of a stack's children the stack carries that size instead: the
    // last child the pass took in, its row and size, and the size of the row's children up to it. A child the pass
    // did not see, a session started by an edit, or the last child resized after it was taken in sends the next
    // child back to walking its siblings. A session of -1 means no pass is running.
    private long _rowColumnPassSession = -1;
    private GraphicalUiElement? _rowColumnPassChild;
    private int _rowColumnPassIndex;
    private int _rowColumnPassRow;
    private float _rowColumnPassRowSize;
    private float _rowColumnPassLastDimension;

    private void BeginRowColumnPass()
    {
        _rowColumnPassSession = s_session;
        _rowColumnPassIndex = -1;
        _rowColumnPassRow = -1;
    }

    private void EndRowColumnPass()
    {
        _rowColumnPassChild = null;
        _rowColumnPassSession = -1;
    }

    private bool IsRowColumnPassRunning => UseRowColumnPrefixPass && _rowColumnPassSession == s_session;

    /// <summary>
    /// Sets the row's size for <paramref name="child"/> from what the running pass carries, giving what walking the
    /// siblings before it would, and returns true; false if the pass cannot vouch for the siblings before it.
    /// </summary>
    private bool TrySetRowSizeFromPass(GraphicalUiElement child, int row, float childDimension, List<float> rowSizes)
    {
        if (!IsRowColumnPassRunning)
        {
            return false;
        }

        int index = child._cachedSiblingIndex;
        var children = Children;
        if (index <= _rowColumnPassIndex || index >= children.Count || children[index] != child)
        {
            return false;
        }

        for (int i = index - 1; i > _rowColumnPassIndex; i--)
        {
            if (children[i].IsPlacedByParentLayout)
            {
                return false;
            }
        }

        if (_rowColumnPassIndex >= 0)
        {
            // Laying the last child out can re-measure it after it was taken in.
            var previous = children[_rowColumnPassIndex];
            if (!previous.IsPlacedByParentLayout || previous.StackedRowOrColumnIndex != _rowColumnPassRow ||
                !previous.GetStackedLineDimension(this).Equals(_rowColumnPassLastDimension))
            {
                return false;
            }
        }

        // A child's row is its previous placed sibling's or the one after, and that sibling is the last child the
        // pass took in, still in the pass's row.
        float rowSizeSoFar = row == _rowColumnPassRow
            ? System.Math.Max(_rowColumnPassRowSize, childDimension)
            : System.Math.Max(0f, childDimension);

        rowSizes[row] = childDimension >= rowSizes[row] ? childDimension : rowSizeSoFar;
        RecordRowColumnPass(index, row, rowSizeSoFar, childDimension);
        return true;
    }

    private void RecordRowColumnPass(int index, int row, float rowSize, float childDimension)
    {
        _rowColumnPassIndex = index;
        _rowColumnPassRow = row;
        _rowColumnPassRowSize = rowSize;
        _rowColumnPassLastDimension = childDimension;
    }

    private void RefreshParentRowColumnDimensionForThis()
    {
        // If it stacks, then update this row/column's dimensions given the index of this
        var indexToUpdate = this.StackedRowOrColumnIndex;

        if (indexToUpdate == -1)
        {
            return;
        }

        // Only called for a child of a stacking parent, so there is always an effective parent.
        GraphicalUiElement parentGue = EffectiveParentGue!;

        if (this.Visible)
        {

            if (parentGue.StackedRowOrColumnDimensions == null)
            {
                parentGue.StackedRowOrColumnDimensions = new List<float>();
            }

            if (parentGue.StackedRowOrColumnDimensions.Count <= indexToUpdate)
            {
                parentGue.StackedRowOrColumnDimensions.Add(0);
            }

            float myDimension = GetStackedLineDimension(parentGue);

            float currentMax = parentGue.StackedRowOrColumnDimensions[indexToUpdate];

            if (myDimension >= currentMax)
            {
                // This child is the new max (or equal), no need to scan siblings
                parentGue.StackedRowOrColumnDimensions[indexToUpdate] = myDimension;
                if (parentGue._rowColumnPassChild == this)
                {
                    parentGue.RecordRowColumnPass(_cachedSiblingIndex, indexToUpdate, myDimension, myDimension);
                }
            }
            else if (!parentGue.TrySetRowSizeFromPass(this, indexToUpdate, myDimension, parentGue.StackedRowOrColumnDimensions))
            {
                // This child's dimension is less than the stored max. It may have been
                // the previous max-holder and shrunk, so we must rescan all siblings
                // in this row/column up to and including this child to find the true max.
                // Indexed loop rather than foreach so iterating the Children
                // ObservableCollection does not box its enumerator on this hot path.
                parentGue.StackedRowOrColumnDimensions[indexToUpdate] = 0;
                var siblings = parentGue.Children;
                int highestRowBefore = -1;
                int index = -1;
                for (int i = 0; i < siblings.Count; i++)
                {
                    RowColumnSiblingScanCount++;
                    GraphicalUiElement child = siblings[i];
                    if (child.IsPlacedByParentLayout)
                    {
                        if (child.StackedRowOrColumnIndex == indexToUpdate)
                        {
                            parentGue.StackedRowOrColumnDimensions[indexToUpdate] =
                                System.Math.Max(parentGue.StackedRowOrColumnDimensions[indexToUpdate],
                                child.GetStackedLineDimension(parentGue));

                            if (this == child)
                            {
                                index = i;
                                break;
                            }
                        }
                        highestRowBefore = System.Math.Max(highestRowBefore, child.StackedRowOrColumnIndex);
                    }
                }

                // The walk found the size of the row's children up to this one, so a pass can carry on from here.
                // Otherwise the next child finds this one placed after the last the pass took in, and walks too.
                if (index >= 0 && highestRowBefore <= indexToUpdate)
                {
                    parentGue.RecordRowColumnPass(index, indexToUpdate,
                        parentGue.StackedRowOrColumnDimensions[indexToUpdate], myDimension);
                }
            }
        }

    }

    private void GetCellDimensions(int indexInSiblingList, out int xIndex, out int yIndex, out float cellWidth, out float cellHeight)
    {
        // Only called for a child of an auto-grid parent.
        var effectiveParent = EffectiveParentGue!;
        var columnCount = effectiveParent.AutoGridHorizontalCells;
        var rowCount = effectiveParent.AutoGridVerticalCells;
        if (columnCount < 1) columnCount = 1;
        if (rowCount < 1) rowCount = 1;

        var childCount = effectiveParent.GetPlacedChildCount();

        if (effectiveParent.ChildrenLayout == ChildrenLayout.AutoGridHorizontal)
        {
            xIndex = indexInSiblingList % columnCount;
            yIndex = indexInSiblingList / columnCount;

            // Columns are fixed by AutoGridHorizontalCells. Extra rows only shrink the cells when the
            // parent's height grows with its children; then the parent is already tall enough for every
            // row, so dividing by the grown row count keeps each cell one row tall. A fixed-height parent
            // keeps its cell size and extra rows overflow below its bounds. Matches GetParentDimensions.
            if (effectiveParent.HeightUnits == DimensionUnitType.RelativeToChildren)
            {
                var requiredRowCount = (int)Math.Ceiling((float)childCount / columnCount);
                rowCount = System.Math.Max(rowCount, requiredRowCount);
            }
        }
        else // vertical
        {
            yIndex = indexInSiblingList % rowCount;
            xIndex = indexInSiblingList / rowCount;

            // Symmetric to the horizontal case: extra columns only shrink the cells when the parent's
            // width grows with its children; a fixed-width parent overflows to the right.
            if (effectiveParent.WidthUnits == DimensionUnitType.RelativeToChildren)
            {
                var requiredColumnCount = (int)Math.Ceiling((float)childCount / rowCount);
                columnCount = System.Math.Max(columnCount, requiredColumnCount);
            }
        }
        var parentWidth = effectiveParent.AbsoluteWidth - (columnCount - 1) * effectiveParent.StackSpacing;
        var parentHeight = effectiveParent.AbsoluteHeight - (rowCount - 1) * effectiveParent.StackSpacing;

        cellWidth = (parentWidth / columnCount);
        cellHeight = (parentHeight / rowCount);

        // January 15, 2025
        // If a parent height
        // is relative to children,
        // then the largest child determines
        // the cell size. By this point, the parent
        // has already determined its own height, so we
        // should respect that height instead of relying on
        // the children to set it
        //if (effectiveParent.ChildrenLayout == ChildrenLayout.AutoGridHorizontal &&
        //    effectiveParent.HeightUnits == DimensionUnitType.RelativeToChildren)
        //{
        //    cellHeight = effectiveParent.GetMaxCellHeight(true, 0);
        //}
        //if (effectiveParent.ChildrenLayout == ChildrenLayout.AutoGridVertical &&
        //    effectiveParent.WidthUnits == DimensionUnitType.RelativeToChildren)
        //{
        //    cellWidth = effectiveParent.GetMaxCellWidth(true, 0);
        //}

    }

    /// <summary>
    /// Whether this element's parent stack or grid places it: it is visible and not <see cref="IgnoredByParentLayout"/>.
    /// </summary>
    private bool IsPlacedByParentLayout => Visible && !ignoredByParentLayout;

    /// <summary>
    /// The parent's <see cref="ChildrenLayout"/> as it applies to this child: Regular when this is
    /// <see cref="IgnoredByParentLayout"/>, so the child is placed by its own position and units.
    /// </summary>
    private ChildrenLayout GetParentChildrenLayoutForThis(GraphicalUiElement parent) =>
        ignoredByParentLayout ? ChildrenLayout.Regular : parent.ChildrenLayout;

    /// <summary>
    /// Whether a sibling takes none of the space this Ratio-sized element shares: the parent stacks or grids its
    /// children and skips that sibling (<see cref="IgnoredByParentLayout"/>). In a Regular parent the flag changes nothing.
    /// </summary>
    private bool IsSiblingSkippedByParentLayout(GraphicalUiElement sibling) =>
        sibling != this && sibling.ignoredByParentLayout &&
        EffectiveParentGue is GraphicalUiElement parent && parent.ChildrenLayout != ChildrenLayout.Regular;

    private GraphicalUiElement? GetFirstPlacedChild()
    {
        for (int i = 0; i < Children.Count; i++)
        {
            if (Children[i].IsPlacedByParentLayout)
            {
                return Children[i];
            }
        }
        return null;
    }

    // Counts the children a grid or stack places, from the same list GetIndexInPlacedSiblings walks.
    private int GetPlacedChildCount()
    {
        int count = 0;
        if (mContainedObjectAsIpso != null)
        {
            for (int i = 0; i < Children.Count; i++)
            {
                if (Children[i].IsPlacedByParentLayout)
                {
                    count++;
                }
            }
        }
        else
        {
            for (int i = 0; i < mWhatThisContains.Count; i++)
            {
                var child = mWhatThisContains[i];
                if (child.Parent == null && child.IsPlacedByParentLayout)
                {
                    count++;
                }
            }
        }
        return count;
    }

    private int GetIndexInPlacedSiblings()
    {
        System.Collections.IList? siblings = null;

        if (this.Parent == null)
        {
            siblings = this.ElementGueContainingThis?.mWhatThisContains;
        }
        else if (this.Parent is GraphicalUiElement)
        {
            siblings = ((GraphicalUiElement)Parent).Children as System.Collections.IList;
        }

        var thisIndex = 0;
        if(siblings != null)
        {
            for (int i = 0; i < siblings.Count; i++)
            {
                if (siblings[i] == this)
                {
                    break;
                }
                if (((GraphicalUiElement)siblings[i]!).IsPlacedByParentLayout)
                {
                    thisIndex++;
                }
            }
        }

        return thisIndex;
    }

    private bool GetIfParentStacks()
    {
        return this.EffectiveParentGue != null && !ignoredByParentLayout &&
            (this.EffectiveParentGue.ChildrenLayout == ChildrenLayout.TopToBottomStack ||
            this.EffectiveParentGue.ChildrenLayout == ChildrenLayout.LeftToRightStack);
    }

    private bool GetIfParentIsAutoGrid()
    {
        return this.EffectiveParentGue != null && !ignoredByParentLayout &&
            (this.EffectiveParentGue.ChildrenLayout == ChildrenLayout.AutoGridHorizontal ||
            this.EffectiveParentGue.ChildrenLayout == ChildrenLayout.AutoGridVertical);
    }

    /// <summary>
    /// Whether this element's <see cref="ReversesChildren"/> mirrors where its layout places children on
    /// <paramref name="axis"/>: the stacking axis of a stack, both axes of a wrapping stack or an auto-grid.
    /// </summary>
    private bool GetIfReversesChildrenOn(XOrY axis)
    {
        if (!mReversesChildren)
        {
            return false;
        }
        switch (ChildrenLayout)
        {
            case ChildrenLayout.TopToBottomStack:
                return axis == XOrY.Y || mWrapsChildren;
            case ChildrenLayout.LeftToRightStack:
                return axis == XOrY.X || mWrapsChildren;
            case ChildrenLayout.AutoGridHorizontal:
            case ChildrenLayout.AutoGridVertical:
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Whether this element's parent places it mirrored on <paramref name="axis"/> (see <see cref="ReversesChildren"/>).
    /// </summary>
    public bool IsReversedByParentOn(XOrY axis) =>
        !ignoredByParentLayout && EffectiveParentGue?.GetIfReversesChildrenOn(axis) == true;

    /// <summary>
    /// The size a reversing parent mirrors this element's position across on <paramref name="axis"/>: the parent's
    /// size, which for a grid child is the whole grid rather than its cell.
    /// </summary>
    public float GetReverseMirrorSize(XOrY axis)
    {
        if (GetIfParentIsAutoGrid())
        {
            var gridParent = EffectiveParentGue!;
            return axis == XOrY.X ? gridParent.AbsoluteWidth : gridParent.AbsoluteHeight;
        }
        GetParentDimensions(out float parentWidth, out float parentHeight);
        return axis == XOrY.X ? parentWidth : parentHeight;
    }

    // This element's X as its parent's layout computed it, before any reversing mirror.
    private static float GetUnreversedX(GraphicalUiElement element)
    {
        var ipso = (IPositionedSizedObject)element;
        return element.IsReversedByParentOn(XOrY.X)
            ? element.GetReverseMirrorSize(XOrY.X) - ipso.X - ipso.Width
            : ipso.X;
    }

    /// <summary>
    /// Mirrors a position the parent layout computed for this element across the parent on each axis the parent
    /// reverses. The same call turns a mirrored position back into the one the layout computed.
    /// </summary>
    private void MirrorIfReversedByParent(ref float x, ref float y)
    {
        if (IsReversedByParentOn(XOrY.X))
        {
            x = GetReverseMirrorSize(XOrY.X) - x - RequiredContainedObject.Width;
        }
        if (IsReversedByParentOn(XOrY.Y))
        {
            y = GetReverseMirrorSize(XOrY.Y) - y - RequiredContainedObject.Height;
        }
    }

    private bool GetIfParentWidthHeightDependOnChildren()
    {
        return (this.EffectiveParentGue as GraphicalUiElement)?.GetIfDimensionsDependOnChildren() == true;
    }

    // Bumped whenever any element's WidthUnits or HeightUnits changes to or from Ratio, which drops every
    // Children collection's cached answer to "does an item use Ratio" (#8616). A global count keeps the cache
    // right without knowing which collections hold the element.
    static int s_ratioUnitsVersion;

    static void NoteUnitsChange(DimensionUnitType oldUnits, DimensionUnitType newUnits)
    {
        if (oldUnits == DimensionUnitType.Ratio || newUnits == DimensionUnitType.Ratio)
        {
            System.Threading.Interlocked.Increment(ref s_ratioUnitsVersion);
        }
    }

    private bool GetIfParentHasRatioChildren()
    {
        if (_parent != null)
        {
            return _parent.GetIfAnyChildIsRatioSized();
        }

        // A renderable-less element's Children is an empty collection, so read the layout siblings. Which of
        // them count depends on each one's Parent, so this is not cached.
        var siblings = GetLayoutSiblings(out bool onlyParentless);
        return siblings != null && HasRatioSizedLayoutSibling(siblings, onlyParentless);
    }

    // Cached on the Children collection, because a parent with many children otherwise walks all of them for
    // each size set on one child (#8616).
    private bool GetIfAnyChildIsRatioSized()
    {
        var children = _childrenWrapper;
        int version = s_ratioUnitsVersion;
        if (!children.TryGetHasRatioItem(version, out bool hasRatioItem))
        {
            hasRatioItem = HasRatioSizedLayoutSibling(children, onlyParentless: false);
            children.SetHasRatioItem(version, hasRatioItem);
        }
        return hasRatioItem;
    }

    static bool HasRatioSizedLayoutSibling(IList<GraphicalUiElement> siblings, bool onlyParentless)
    {
        ParentRatioSiblingScanCount++;
        for (int i = 0; i < siblings.Count; i++)
        {
            var sibling = siblings[i];
            if (IsLayoutSibling(sibling, onlyParentless) &&
                (sibling.WidthUnits == DimensionUnitType.Ratio || sibling.HeightUnits == DimensionUnitType.Ratio))
            {
                return true;
            }
        }

        return false;
    }


    /// <summary>
    /// Returns whether a layout change on this element must notify its parent — i.e. whether the
    /// parent's own layout structurally depends on this child: the parent content-sizes
    /// (GetIfDimensionsDependOnChildren), stacks its children, or has any Ratio-sized sibling.
    /// </summary>
    /// <remarks>
    /// This is a purely STRUCTURAL check — it does not consider whether anything actually changed.
    /// It is called from both parent-climb sites in UpdateLayout: the unconditional originating
    /// climb and the size-gated propagated climb (#3066). The "did anything change?" gating lives
    /// at those call sites, not here, which is why the same predicate appears in two places with
    /// different surrounding conditions.
    /// </remarks>
    bool GetIfShouldCallUpdateOnParent()
    {
        // EffectiveParentGue: a child with no Parent is laid out by the element containing it, but
        // only when that element has no renderable (it then walks its contained instances); an element
        // with a renderable lays out only its Children.
        var parentGue = this.EffectiveParentGue;

        if (parentGue == null || (Parent == null && parentGue.mContainedObjectAsIpso != null))
        {
            return false;
        }

        if (// parent needs to be resized based on this position or size
            parentGue.GetIfDimensionsDependOnChildren() ||
            // parent stacks its children, so siblings need to adjust their position based on this
            parentGue.ChildrenLayout != Gum.Managers.ChildrenLayout.Regular)
        {
            return true;
        }

        // if any siblings are ratio-based, then they need to re-split the space
        return GetIfParentHasRatioChildren();
    }

    // The elements this one is laid out among: its Parent's Children or, for a child with no Parent,
    // the instances of the element containing it that also have no Parent (see IsLayoutSibling).
    IList<GraphicalUiElement>? GetLayoutSiblings(out bool onlyParentless)
    {
        if (_parent != null)
        {
            onlyParentless = false;
            return _parent.Children;
        }
        onlyParentless = true;
        return ElementGueContainingThis?.mWhatThisContains;
    }

    static bool IsLayoutSibling(GraphicalUiElement candidate, bool onlyParentless) =>
        !onlyParentless || candidate.Parent == null;

    private static bool GetIfOneDimensionCanChangeOtherDimension(GraphicalUiElement gue)
    {
        var canOneDimensionChangeTheOtherOnChild = gue.RenderableComponent is IText ||
                gue.WidthUnits == DimensionUnitType.PercentageOfOtherDimension ||
                gue.HeightUnits == DimensionUnitType.PercentageOfOtherDimension ||
                gue.WidthUnits == DimensionUnitType.MaintainFileAspectRatio ||
                gue.HeightUnits == DimensionUnitType.MaintainFileAspectRatio ||


                ((gue.ChildrenLayout == ChildrenLayout.LeftToRightStack || gue.ChildrenLayout == ChildrenLayout.TopToBottomStack) && gue.WrapsChildren);

        // If the child cannot be directly changed by a dimension, it may be indirectly changed by a dimension recursively. This can happen
        // if the child either depends on its own children's widths and heights, and one of its children can have its dimension changed.

        if (!canOneDimensionChangeTheOtherOnChild && gue.GetIfDimensionsDependOnChildren())
        {
            for (int i = 0; i < gue.Children.Count; i++)
            {
                var child = gue.Children[i];

                if (GetIfOneDimensionCanChangeOtherDimension(child))
                {
                    canOneDimensionChangeTheOtherOnChild = true;
                    break;
                }

            }
        }

        return canOneDimensionChangeTheOtherOnChild;

    }

    /// <summary>
    /// The sibling before this one that its stack places, which this element stacks after, or null when this is
    /// the first one placed.
    /// </summary>
    private GraphicalUiElement? GetPreviousPlacedSibling(GraphicalUiElement parentGue)
    {
        // We used to have a static list we were populating, but that allocates memory so we
        // now use the actual list.
        System.Collections.IList siblings;

        if (this.Parent == null)
        {
            // With no Parent, parentGue (the effective parent) is the element containing this.
            siblings = parentGue.mWhatThisContains;
        }
        else
        {
            siblings = this.Parent.Children;
        }

        int thisIndex;
        if (_cachedSiblingIndex >= 0 && _cachedSiblingIndex < siblings.Count && siblings[_cachedSiblingIndex] == this)
        {
            thisIndex = _cachedSiblingIndex;
        }
        else
        {
            thisIndex = siblings.IndexOf(this);
        }

        for (int index = thisIndex - 1; index > -1; index--)
        {
            var sibling = (GraphicalUiElement)siblings[index]!;
            if (sibling.IsPlacedByParentLayout)
            {
                return sibling;
            }
        }
        return null;
    }

    private GraphicalUiElement? GetWhatToStackAfter(bool canWrap, bool shouldWrap, out float whatToStackAfterX, out float whatToStackAfterY)
    {
        whatToStackAfterX = 0;
        whatToStackAfterY = 0;

        // Only called for a child of a stacking parent, so there is always an effective parent.
        GraphicalUiElement parentGue = this.EffectiveParentGue!;

        if (parentGue.StackedRowOrColumnDimensions == null)
        {
            parentGue.StackedRowOrColumnDimensions = new List<float>();
        }

        int thisRowOrColumnIndex = 0;

        IPositionedSizedObject? whatToStackAfter = GetPreviousPlacedSibling(parentGue);

        if (whatToStackAfter != null)
        {
            if (shouldWrap)
            {
                // This is going to be on a new row/column. That means the following are true:
                // * It will have a previous sibling.
                // * It will be positioned at the start/end of its row/column
                this.StackedRowOrColumnIndex = ((GraphicalUiElement)whatToStackAfter).StackedRowOrColumnIndex + 1;


                thisRowOrColumnIndex = ((GraphicalUiElement)whatToStackAfter).StackedRowOrColumnIndex + 1;
                var previousRowOrColumnIndex = thisRowOrColumnIndex - 1;
                if (parentGue.ChildrenLayout == Gum.Managers.ChildrenLayout.LeftToRightStack)
                {
                    whatToStackAfterX = 0;

                    whatToStackAfterY = 0;
                    for (int i = 0; i < thisRowOrColumnIndex; i++)
                    {
                        whatToStackAfterY += parentGue.StackedRowOrColumnDimensions[i] + parentGue.StackSpacing;
                    }
                }
                else // top to bottom stack
                {
                    whatToStackAfterY = 0;
                    whatToStackAfterX = 0;
                    for (int i = 0; i < thisRowOrColumnIndex; i++)
                    {
                        whatToStackAfterX += parentGue.StackedRowOrColumnDimensions[i] + parentGue.StackSpacing;
                    }
                }

            }
            else
            {

                if (whatToStackAfter != null)
                {
                    thisRowOrColumnIndex = ((GraphicalUiElement)whatToStackAfter).StackedRowOrColumnIndex;

                    this.StackedRowOrColumnIndex = ((GraphicalUiElement)whatToStackAfter).StackedRowOrColumnIndex;
                    if (parentGue.ChildrenLayout == Gum.Managers.ChildrenLayout.LeftToRightStack)
                    {
                        // Offsets are in unflipped space. Under a flipped parent the previous sibling's X is its
                        // mirrored left edge, so its unflipped right edge is the parent width minus that X.
                        var previousRight = parentGue.GetAbsoluteFlipHorizontal()
                            ? parentGue.AbsoluteWidth - GetUnreversedX((GraphicalUiElement)whatToStackAfter)
                            : GetStackedEnd((GraphicalUiElement)whatToStackAfter, XOrY.X);
                        whatToStackAfterX = previousRight + parentGue.StackSpacing;

                        whatToStackAfterY = 0;
                        for (int i = 0; i < thisRowOrColumnIndex; i++)
                        {
                            whatToStackAfterY += parentGue.StackedRowOrColumnDimensions[i] + parentGue.StackSpacing;
                        }
                    }
                    else
                    {
                        whatToStackAfterY = GetStackedEnd((GraphicalUiElement)whatToStackAfter, XOrY.Y) + parentGue.StackSpacing;
                        whatToStackAfterX = 0;
                        for (int i = 0; i < thisRowOrColumnIndex; i++)
                        {
                            whatToStackAfterX += parentGue.StackedRowOrColumnDimensions[i] + parentGue.StackSpacing;
                        }
                    }

                    // This is on the same row/column as its previous sibling
                }
            }
        }
        else
        {
            StackedRowOrColumnIndex = 0;
        }

        return whatToStackAfter as GraphicalUiElement;
    }
}
