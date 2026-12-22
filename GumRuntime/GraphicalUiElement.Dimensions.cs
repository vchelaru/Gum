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

    private void UpdateDimensions(float parentWidth, float parentHeight, XOrY? xOrY, bool considerWrappedStacked)
    {
        if (mContainedObjectAsIpso is IWrappedText wrappedText)
        {
            wrappedText.WrapWidthOverride = GetTextWrapWidthOverride();
        }


        // special case - if the user has set both values to depend on the other value, we don't want to have an infinite recursion so we'll just apply the width and height values as pixel values.
        // This really doesn't make much sense but...the alternative would be an object that may grow or shrink infinitely, which may cause lots of other problems:
        if (IsSizedFromOtherDimension(mWidthUnit) && IsSizedFromOtherDimension(mHeightUnit))
        {
            RequiredContainedObject.Width = _effectiveSnapLayoutToWholePixels ? SnapSize(mWidth, XOrY.X) : mWidth;
            RequiredContainedObject.Height = _effectiveSnapLayoutToWholePixels ? SnapSize(mHeight, XOrY.Y) : mHeight;
        }
        else
        {
            var doHeightFirst = mWidthUnit == DimensionUnitType.PercentageOfOtherDimension ||
                mWidthUnit == DimensionUnitType.MaintainFileAspectRatio;

            // Explanation on why we use this:
            // Whenever an UpdateLayout happens,
            // the parent may tell its children to
            // update on only one axis. This allows
            // the child to update its absolute dimension
            // along that axis which the parent can then use
            // to update its own dimensions. However, if the axis
            // that the parent requested depends on the other axis on
            // the child, then the child will not be able to properly update
            // the requested axis until it updates the other axis. Therefore,
            // we should attempt to update both, but ONLY if the other axis is
            var widthUnitDependencyType = mWidthUnit.GetDependencyType();
            var heightUnitDependencyType = mHeightUnit.GetDependencyType();

            if (doHeightFirst)
            {
                // if width depends on height, do height first:
                if (xOrY == null || xOrY == XOrY.Y || heightUnitDependencyType == HierarchyDependencyType.NoDependency)
                {
                    UpdateHeight(parentHeight, considerWrappedStacked);
                }
                if (xOrY == null || xOrY == XOrY.X || widthUnitDependencyType == HierarchyDependencyType.NoDependency)
                {
                    UpdateWidth(parentWidth, considerWrappedStacked);
                }
            }
            else // either width needs to be first, or it doesn't matter so we just do width first arbitrarily
            {
                // If height depends on width, do width first
                if (xOrY == null || xOrY == XOrY.X || widthUnitDependencyType == HierarchyDependencyType.NoDependency)
                {
                    UpdateWidth(parentWidth, considerWrappedStacked);
                }
                if (xOrY == null || xOrY == XOrY.Y || heightUnitDependencyType == HierarchyDependencyType.NoDependency)
                {
                    UpdateHeight(parentHeight, considerWrappedStacked);
                }
            }
        }
    }

    #region Whole-pixel layout

    bool? _snapLayoutToWholePixels;
    bool _snapLayoutToWholePixelsFromProject;
    // Resolved from this element's own setting or its effective parent, kept current by the setter and every
    // parent change so layout reads one field instead of walking up the tree.
    bool _effectiveSnapLayoutToWholePixels;
    // Set before each layout: a rotated element, or one under a rotated parent, is not snapped.
    bool _isSnapSkippedForRotation;
    // Position and size before rounding, in the parent's space. A stack continues from where the previous
    // sibling ends before rounding, so the rounding of one sibling does not carry into the next.
    float _unsnappedX;
    float _unsnappedY;
    float _unsnappedWidth;
    float _unsnappedHeight;

    /// <summary>
    /// Whether layout rounds this element's position and size to whole pixels, so percentage, ratio and centered
    /// layouts land on whole pixels. Null (the default) uses the value of the parent. At the root it uses the loaded
    /// project's <see cref="Gum.DataTypes.GumProjectSave.SnapLayoutToWholePixels"/>, or false without a project.
    /// </summary>
    /// <remarks>
    /// Position and size round on their own, so moving an element never changes its size. A half pixel rounds
    /// right and down. Children of a stack or grid round their edges instead, so siblings that fill it still fill
    /// it: three Ratio children of 100 pixels are 33, 34 and 33 wide. A root on a fractional canvas rounds up, so it
    /// still covers the window. Positions are relative to the parent, so set it on a root that sits on a whole
    /// pixel. A rotated element and everything under a rotated element is not snapped.
    /// </remarks>
    public bool? SnapLayoutToWholePixels
    {
        get => _snapLayoutToWholePixels;
        set
        {
            if (_snapLayoutToWholePixels != value)
            {
                _snapLayoutToWholePixels = value;
                if (RefreshEffectiveSnap())
                {
                    UpdateLayout();
                }
                ReportTypedPropertyChanged(nameof(SnapLayoutToWholePixels));
            }
        }
    }

    /// <summary>
    /// Whether layout rounds this element to whole pixels: <see cref="SnapLayoutToWholePixels"/>, or the value
    /// inherited from the parent or the loaded project when it is null.
    /// </summary>
    public bool EffectiveSnapLayoutToWholePixels => _effectiveSnapLayoutToWholePixels;

    /// <summary>
    /// The loaded project's setting, on an element with no parent. Kept apart from
    /// <see cref="SnapLayoutToWholePixels"/> so a value set in code always wins, and turning the project setting
    /// off never cancels one.
    /// </summary>
    internal bool SnapLayoutToWholePixelsFromProject
    {
        get => _snapLayoutToWholePixelsFromProject;
        set
        {
            _snapLayoutToWholePixelsFromProject = value;
            if (RefreshEffectiveSnap())
            {
                UpdateLayout();
            }
        }
    }

    // How far rounding moved this element from where layout put it, and how much size it took away.
    private bool IsRounded => _effectiveSnapLayoutToWholePixels && !_isSnapSkippedForRotation;
    private float RoundedOffX => IsRounded ? _unsnappedX - ((IPositionedSizedObject)this).X : 0;
    private float RoundedOffY => IsRounded ? _unsnappedY - ((IPositionedSizedObject)this).Y : 0;
    private float RoundedOffWidth => IsRounded ? _unsnappedWidth - AbsoluteWidth : 0;
    private float RoundedOffHeight => IsRounded ? _unsnappedHeight - AbsoluteHeight : 0;

    // The Absolute* values without this element's own rounding, for an editor that works out the X, Y, Width or
    // Height to save: read from the rounded values, a drag would save the rounding too.
    // Layout places the origin with the rounded size, so the size taken away moves the left and top edges only here.
    internal float UnroundedAbsoluteX => AbsoluteX + RoundedOffX;
    internal float UnroundedAbsoluteY => AbsoluteY + RoundedOffY;
    internal float UnroundedAbsoluteLeft => AbsoluteLeft + RoundedOffX - RoundedOffWidth * XOrigin switch
    {
        HorizontalAlignment.Center => .5f,
        HorizontalAlignment.Right => 1,
        _ => 0
    };
    internal float UnroundedAbsoluteTop => AbsoluteTop + RoundedOffY - RoundedOffHeight * YOrigin switch
    {
        VerticalAlignment.Center => .5f,
        VerticalAlignment.Bottom or VerticalAlignment.TextBaseline => 1,
        _ => 0
    };
    internal float UnroundedAbsoluteWidth => AbsoluteWidth + RoundedOffWidth;
    internal float UnroundedAbsoluteHeight => AbsoluteHeight + RoundedOffHeight;
    internal float UnroundedAbsoluteRight => UnroundedAbsoluteLeft + UnroundedAbsoluteWidth;
    internal float UnroundedAbsoluteBottom => UnroundedAbsoluteTop + UnroundedAbsoluteHeight;

    /// <summary>
    /// Resolves the snap from this element's own setting, its effective parent or the project, and pushes a change down to
    /// every descendant that inherits it. Returns whether the resolved value changed.
    /// </summary>
    private bool RefreshEffectiveSnap()
    {
        bool resolved = _snapLayoutToWholePixels ?? EffectiveParentGue?._effectiveSnapLayoutToWholePixels ??
            _snapLayoutToWholePixelsFromProject;
        if (resolved == _effectiveSnapLayoutToWholePixels)
        {
            return false;
        }
        SetEffectiveSnapRecursive(resolved);
        return true;
    }

    private void SetEffectiveSnapRecursive(bool resolved)
    {
        _effectiveSnapLayoutToWholePixels = resolved;
        // Layout rounds with it, so what this element's last layout found no longer holds.
        _subtreeLayoutClean = false;
        var children = _childrenWrapper;
        for (int i = 0; i < children.Count; i++)
        {
            var child = children[i];
            if (child._snapLayoutToWholePixels == null && child._effectiveSnapLayoutToWholePixels != resolved)
            {
                child.SetEffectiveSnapRecursive(resolved);
            }
        }
        // Contained instances with no Parent have this element as their effective parent.
        for (int i = 0; i < mWhatThisContains.Count; i++)
        {
            var contained = mWhatThisContains[i];
            if (contained._parent == null && contained._snapLayoutToWholePixels == null &&
                contained._effectiveSnapLayoutToWholePixels != resolved)
            {
                contained.SetEffectiveSnapRecursive(resolved);
            }
        }
    }

    // A half pixel always rounds toward +x/+y, so a centered child moves the same way whether it is smaller or
    // larger than its parent. Added in double so a value just under a half does not round up.
    private static float RoundToWholePixel(float value) =>
        (float)System.Math.Floor(value + 0.5d);

    /// <summary>
    /// Records the unrounded <paramref name="size"/> on one axis and returns the size to give the renderable.
    /// </summary>
    private float SnapSize(float size, XOrY axis)
    {
        if (!_isSnapSkippedForRotation && IsMeasuredFromChildren(axis == XOrY.X ? mWidthUnit : mHeightUnit))
        {
            // A size measured from content rounds up, so text never wraps from losing a fraction of a pixel.
            size = (float)System.Math.Ceiling(size - 0.001f);
        }

        if (axis == XOrY.X)
        {
            _unsnappedWidth = size;
        }
        else
        {
            _unsnappedHeight = size;
        }
        return GetSnappedSize(size, axis);
    }

    /// <summary>
    /// The whole-pixel size for an unrounded <paramref name="size"/>: the distance between the rounded edges when
    /// a stack or grid places this element on <paramref name="axis"/>, otherwise the rounded size.
    /// </summary>
    private float GetSnappedSize(float size, XOrY axis)
    {
        if (_isSnapSkippedForRotation)
        {
            return size;
        }
        float start = GetUnsnappedStackStart(axis);
        if (float.IsNaN(start))
        {
            start = GetUnsnappedGridStart(axis, size);
        }
        if (float.IsNaN(start))
        {
            return RoundToWholePixel(size);
        }
        if (IsReversedByParentOn(axis))
        {
            // A reversed stack or grid mirrors the edges, so round them where they are drawn.
            float mirrorSize = GetReverseMirrorSize(axis);
            return RoundToWholePixel(mirrorSize - start) - RoundToWholePixel(mirrorSize - start - size);
        }
        return RoundToWholePixel(start + size) - RoundToWholePixel(start);
    }

    /// <summary>
    /// Where a stack places this element on <paramref name="axis"/> before rounding, or NaN when that position is
    /// not known before the size is (wrapping, a fixed-size stack, a flipped parent, or a position that reads
    /// this element's own size or its parent's).
    /// </summary>
    private float GetUnsnappedStackStart(XOrY axis)
    {
        var parent = EffectiveParentGue;
        if (parent == null || parent.WrapsChildren)
        {
            return float.NaN;
        }

        var layout = GetParentChildrenLayoutForThis(parent);
        float offset;
        if (axis == XOrY.X)
        {
            if (layout != ChildrenLayout.LeftToRightStack || mXUnits != GeneralUnitType.PixelsFromSmall ||
                mXOrigin != HorizontalAlignment.Left || parent.GetAbsoluteFlipHorizontal())
            {
                return float.NaN;
            }
            offset = mX;
        }
        else
        {
            if (layout != ChildrenLayout.TopToBottomStack || parent.UseFixedStackChildrenSize ||
                mYUnits != GeneralUnitType.PixelsFromSmall || mYOrigin != VerticalAlignment.Top)
            {
                return float.NaN;
            }
            offset = mY;
        }

        var previous = GetPreviousPlacedSibling(parent);
        return previous == null ? offset : GetStackedEnd(previous, axis) + parent.StackSpacing + offset;
    }

    /// <summary>
    /// Where a grid places this element on <paramref name="axis"/> before rounding or reversing, given its unrounded
    /// <paramref name="size"/>, so elements that fill their cells meet. NaN when no grid places it, or when the grid is
    /// flipped or sized from its children (its cells are not known before their sizes are).
    /// </summary>
    private float GetUnsnappedGridStart(XOrY axis, float size)
    {
        if (!GetIfParentIsAutoGrid())
        {
            return float.NaN;
        }
        var grid = EffectiveParentGue!;
        if (IsMeasuredFromChildren(axis == XOrY.X ? grid.mWidthUnit : grid.mHeightUnit) ||
            grid.GetAbsoluteFlipHorizontal())
        {
            return float.NaN;
        }

        float originFraction;
        if (axis == XOrY.X)
        {
            originFraction = mXOrigin == HorizontalAlignment.Left ? 0
                : mXOrigin == HorizontalAlignment.Center ? .5f : 1;
        }
        else if (mYOrigin == VerticalAlignment.TextBaseline)
        {
            return float.NaN;
        }
        else
        {
            originFraction = mYOrigin == VerticalAlignment.Top ? 0
                : mYOrigin == VerticalAlignment.Center ? .5f : 1;
        }

        GetCellDimensions(GetIndexInPlacedSiblings(), out int xIndex, out int yIndex, out float cellWidth, out float cellHeight);
        int index = axis == XOrY.X ? xIndex : yIndex;
        float cellSize = axis == XOrY.X ? cellWidth : cellHeight;
        float start = index * (cellSize + grid.StackSpacing) + (axis == XOrY.X ? mX : mY) - size * originFraction;
        switch (axis == XOrY.X ? mXUnits : mYUnits)
        {
            case GeneralUnitType.PixelsFromSmall:
                return start;
            case GeneralUnitType.PixelsFromMiddle:
                return start + cellSize / 2f;
            case GeneralUnitType.PixelsFromLarge:
                return start + cellSize;
            default:
                return float.NaN;
        }
    }

    /// <summary>
    /// Records the unrounded position on one axis and returns the position to give the renderable.
    /// </summary>
    private float SnapPosition(float position, XOrY axis)
    {
        if (axis == XOrY.X)
        {
            _unsnappedX = position;
        }
        else
        {
            _unsnappedY = position;
        }
        if (_isSnapSkippedForRotation)
        {
            return position;
        }

        float size = axis == XOrY.X ? _unsnappedWidth : _unsnappedHeight;
        float gridStart = GetUnsnappedGridStart(axis, size);
        if (!float.IsNaN(gridStart))
        {
            // The same edge the size was measured from.
            position = IsReversedByParentOn(axis) ? GetReverseMirrorSize(axis) - gridStart - size : gridStart;
        }
        return RoundToWholePixel(position);
    }

    /// <summary>
    /// Where the previous sibling in a stack ends on the stacking axis, unrounded when it is snapped so the
    /// rounding of one sibling does not carry into the next.
    /// </summary>
    private static float GetStackedEnd(GraphicalUiElement previous, XOrY axis)
    {
        var ipso = (IPositionedSizedObject)previous;
        float start;
        float size;
        if (previous._effectiveSnapLayoutToWholePixels && !previous._isSnapSkippedForRotation)
        {
            start = axis == XOrY.X ? previous._unsnappedX : previous._unsnappedY;
            size = axis == XOrY.X ? previous._unsnappedWidth : previous._unsnappedHeight;
        }
        else
        {
            start = axis == XOrY.X ? ipso.X : ipso.Y;
            size = axis == XOrY.X ? ipso.Width : ipso.Height;
        }
        if (previous.IsReversedByParentOn(axis))
        {
            // Undo the mirror, which used the laid-out size (see MirrorIfReversedByParent).
            start = previous.GetReverseMirrorSize(axis) - start - (axis == XOrY.X ? ipso.Width : ipso.Height);
        }
        return start + size;
    }

    #endregion

    static bool IsSizedFromOtherDimension(DimensionUnitType unit) =>
        unit == DimensionUnitType.PercentageOfOtherDimension || unit == DimensionUnitType.MaintainFileAspectRatio;

    static bool IsMeasuredFromChildren(DimensionUnitType unit) =>
        unit.GetDependencyType() == HierarchyDependencyType.DependsOnChildren || unit == DimensionUnitType.RelativeToMaxParentOrChildren;

    public void UpdateHeight(float parentHeight, bool considerWrappedStacked)
    {
        float pixelHeightToSet = mHeight;

        // Tell a contained text whether its Height is derived from its own lines, so
        // TextOverflowVerticalMode.TruncateLine does not cap the lines by a height that came from
        // those lines (issue #3372). Set before the switch because the RelativeToChildren branch below
        // temporarily reassigns the text's Width, which re-wraps it. Mirrors how a RelativeToChildren
        // width pushes a null wrap Width onto the renderable.
        if (mContainedObjectAsIpso is IWrappedText wrappedText)
        {
            wrappedText.IsHeightDependentOnLines = mHeightUnit == DimensionUnitType.RelativeToChildren;
        }

        switch (mHeightUnit)
        {

            #region AbsoluteMultipliedByFontScale

            case DimensionUnitType.AbsoluteMultipliedByFontScale:
                {
                    pixelHeightToSet *= GlobalFontScale;
                }
                break;

            #endregion

            #region ScreenPixel

            case DimensionUnitType.ScreenPixel:
                pixelHeightToSet /= GetScreenPixelCameraZoom();
                break;

            #endregion

            #region RelativeToChildren

            case DimensionUnitType.RelativeToChildren:
                {
                    float maxHeight = 0;


                    if (this.mContainedObjectAsIpso != null)
                    {
                        if (mContainedObjectAsIpso is IText asText)
                        {
                            // Note: UpdateWidth's equivalent text path wraps WrappedTextWidth in a
                            // try/catch for BadImageFormatException (Skia platform bug). If a similar
                            // crash is ever observed here for WrappedTextHeight, add the same handling.
                            var oldWidth = mContainedObjectAsIpso.Width;
                            if (WidthUnits == DimensionUnitType.RelativeToChildren)
                            {
                                if (EffectiveMaxWidth != null)
                                {
                                    mContainedObjectAsIpso.Width = EffectiveMaxWidth.Value;
                                }
                                else
                                {
                                    // A null Width is how a text is measured unwrapped. An infinite width would measure the
                                    // same, but renderables reject it under FULL_DIAGNOSTICS (#6477).
                                    asText.Width = null;
                                }
                            }
                            maxHeight = asText.WrappedTextHeight;
                            mContainedObjectAsIpso.Width = oldWidth;
                        }

                        if (useFixedStackChildrenSize && this.ChildrenLayout == ChildrenLayout.TopToBottomStack && this.Children.Count > 1 &&
                            GetFirstPlacedChild() is GraphicalUiElement element)
                        {
                            // A first child sized from this parent (a percent of it) is ignored like any such
                            // child, so it stands in for the others as zero. Reading its height would size this
                            // stack from its own previous height.
                            var firstChildCounts = element.GetChildLayoutType(XOrY.Y, this) == ChildType.Absolute;
                            float elementHeight = 0;
                            if (firstChildCounts)
                            {
                                if (element.HeightUnits == DimensionUnitType.RelativeToMaxParentOrChildren &&
                                    element.mContainedObjectAsIpso != null)
                                {
                                    // Its laid-out height includes this stack's own previous height, so measure it by
                                    // its content only, as GetMaxCellHeight does.
                                    elementHeight = ClampToMinMax(element.GetMaxCellHeight(considerWrappedStacked, 0) + element.mHeight,
                                        element.MinHeight, element.MaxHeight);
                                    maxHeight = elementHeight;
                                }
                                else
                                {
                                    maxHeight = element.GetRequiredParentHeight();
                                    elementHeight = element.AbsoluteHeight;
                                }
                            }
                            else
                            {
                                maxHeight = 0;
                            }
                            maxHeight += (StackSpacing + elementHeight) * (GetPlacedChildCount() - 1);
                            // The first child stands in only for the stacked children; skipped ones count as in a Regular parent.
                            maxHeight = System.Math.Max(maxHeight, GetIgnoredByParentLayoutHeight());
                        }
                        else
                        {
                            float maxCellHeight = GetMaxCellHeight(considerWrappedStacked, maxHeight, out float ignoredByLayoutHeight);
                            _measuredLineHeight = maxCellHeight;

                            maxHeight = System.Math.Max(maxCellHeight, ignoredByLayoutHeight);

                            if (this.ChildrenLayout == ChildrenLayout.AutoGridHorizontal || this.ChildrenLayout == ChildrenLayout.AutoGridVertical)
                            {
                                // Cell counts below 1 are placed as 1 (see GetCellDimensions), so size them the same way.
                                var numberOfVerticalCells = System.Math.Max(1, this.AutoGridVerticalCells);

                                if (this.ChildrenLayout == ChildrenLayout.AutoGridHorizontal)
                                {
                                    var columnCount = System.Math.Max(1, this.AutoGridHorizontalCells);
                                    var requiredRowCount = (int)Math.Ceiling((float)GetPlacedChildCount() / columnCount);
                                    numberOfVerticalCells = System.Math.Max(numberOfVerticalCells, requiredRowCount);
                                }

                                // We got the largest size for one child, but that child must be contained within a cell, and all cells must be
                                // at least that same size, so we multiply the size by the number of cells tall
                                maxHeight = maxCellHeight * numberOfVerticalCells + (numberOfVerticalCells-1) * StackSpacing;
                                // A child the grid skips takes no cell and counts as in a Regular parent.
                                maxHeight = System.Math.Max(maxHeight, ignoredByLayoutHeight);
                            }

                        }
                    }

                    pixelHeightToSet = maxHeight + mHeight;
                }
                break;

            #endregion

            #region Percentage (of parent)

            case DimensionUnitType.PercentageOfParent:
                {
                    pixelHeightToSet = parentHeight * mHeight / 100.0f;
                }
                break;
            #endregion

            #region PercentageOfSourceFile

            case DimensionUnitType.PercentageOfSourceFile:
                {
                    bool wasSet = false;

                    if (mTextureHeight > 0 && TextureAddress != TextureAddress.EntireTexture)
                    {
                        pixelHeightToSet = mTextureHeight * mHeight / 100.0f;
                        wasSet = true;
                    }

                    if (mContainedObjectAsIpso is ITextureCoordinate iTextureCoordinate)
                    {
                        if (iTextureCoordinate.TextureHeight != null)
                        {
                            pixelHeightToSet = iTextureCoordinate.TextureHeight.Value * mHeight / 100.0f;
                            wasSet = true;
                        }

                        // If the address is dimension based, then that means texture coords depend on dimension...but we
                        // can't make dimension based on texture coords as that would cause a circular reference
                        if (iTextureCoordinate.SourceRectangle.HasValue && mTextureAddress != TextureAddress.DimensionsBased)
                        {
                            pixelHeightToSet = GetLayoutSourceSize(iTextureCoordinate, iTextureCoordinate.SourceRectangle.Value).Height * mHeight / 100.0f;
                            wasSet = true;
                        }
                    }

                    if (!wasSet)
                    {
                        pixelHeightToSet = 64 * mHeight / 100.0f;
                    }
                }
                break;
            #endregion

            #region MaintainFileAspectRatio

            case DimensionUnitType.MaintainFileAspectRatio:
                {
                    bool wasSet = false;


                    if (mContainedObjectAsIpso is IAspectRatio aspectRatioObject && IsUsableAspectRatio(aspectRatioObject.AspectRatio))
                    {
                        pixelHeightToSet = AbsoluteWidth * (mHeight / 100.0f) / aspectRatioObject.AspectRatio;
                        wasSet = true;

                        if (wasSet && mContainedObjectAsIpso is ITextureCoordinate textureCoordinate)
                        {
                            // If the address is dimension based, then that means texture coords depend on dimension...but we
                            // can't make dimension based on texture coords as that would cause a circular reference
                            if (textureCoordinate.SourceRectangle.HasValue && mTextureAddress != TextureAddress.DimensionsBased)
                            {
                                var sourceSize = GetLayoutSourceSize(textureCoordinate, textureCoordinate.SourceRectangle.Value);
                                var scale = 1f;
                                if (sourceSize.Width != 0)
                                {
                                    scale = AbsoluteWidth / sourceSize.Width;
                                }
                                pixelHeightToSet = sourceSize.Height * scale * mHeight / 100.0f;
                            }
                        }
                    }
                    if (!wasSet)
                    {
                        pixelHeightToSet = 64 * mHeight / 100.0f;
                    }
                }
                break;
            #endregion

            #region RelativeToParent (in pixels)

            case DimensionUnitType.RelativeToParent:
                {
                    pixelHeightToSet = parentHeight + mHeight;
                }
                break;
            #endregion

            #region PercentageOfOtherDimension

            case DimensionUnitType.PercentageOfOtherDimension:
                {
                    pixelHeightToSet = RequiredContainedObject.Width * mHeight / 100.0f;
                }
                break;
            #endregion

            #region Ratio
            case DimensionUnitType.Ratio:
                {
                    pixelHeightToSet = GetRatioSize(parentHeight, isWidth: false);
                }
                break;
                #endregion

            #region RelativeToMaxParentOrChildren

            case DimensionUnitType.RelativeToMaxParentOrChildren:
                {
                    float parentBasedSize = parentHeight;

                    float childrenBasedSize = 0;
                    if (this.mContainedObjectAsIpso != null)
                    {
                        childrenBasedSize = GetMaxCellHeight(considerWrappedStacked, childrenBasedSize);
                    }
                    _measuredLineHeight = childrenBasedSize;
                    // mHeight acts as padding on children, matching RelativeToChildren behavior
                    childrenBasedSize += mHeight;

                    pixelHeightToSet = System.Math.Max(parentBasedSize, childrenBasedSize);
                }
                break;

            #endregion
        }


        pixelHeightToSet = ClampToMinMax(ToFiniteSize(pixelHeightToSet), _minHeight, _maxHeight);

        if (_effectiveSnapLayoutToWholePixels)
        {
            pixelHeightToSet = SnapSize(pixelHeightToSet, XOrY.Y);
        }
        RequiredContainedObject.Height = pixelHeightToSet;
    }

    /// <summary>
    /// The unclamped size a <see cref="DimensionUnitType.Ratio"/> width (<paramref name="isWidth"/>) or height takes
    /// from the space its siblings leave in <paramref name="parentSize"/>, reading the siblings as they are now. Only
    /// for an axis whose units are Ratio.
    /// </summary>
    private float GetRatioSize(float parentSize, bool isWidth)
    {
        float ratio = isWidth ? Width : Height;
        // A negative ratio takes no space, like 0.
        if (ratio <= 0)
        {
            return 0;
        }
        if (GetIfParentIsAutoGrid())
        {
            // Each grid child has its own cell, so there are no siblings to share it with.
            return parentSize;
        }

        IList<GraphicalUiElement>? siblings = GetLayoutSiblings(out bool onlyParentless);
        GraphicalUiElement? host = EffectiveParentGue;
        // A stack or grid skips the children it ignores, so they take none of the space. A Regular parent does not.
        bool skipsIgnored = host != null && host.ChildrenLayout != ChildrenLayout.Regular;

        float spaceLeft = parentSize;
        int siblingCount = 0;
        float totalRatio = 0;
        if (siblings != null)
        {
            RatioSiblingTotals? totals = host?._ratioSiblingTotals;
            // The totals take in every sibling the same way, this one included, so they are no use to a child that
            // counts its own ratio although its parent skips it.
            if (CacheRatioSiblingTotals && totals != null && totals.Pass != 0 &&
                !(ignoredByParentLayout && skipsIgnored) &&
                (uint)_cachedSiblingIndex < (uint)siblings.Count && siblings[_cachedSiblingIndex] == this)
            {
                RatioSiblingAxisTotals axisTotals = isWidth ? totals.Width : totals.Height;
                axisTotals.Refresh(totals.Pass, siblings, onlyParentless, skipsIgnored, parentSize, isWidth);
                spaceLeft = axisTotals.SpaceLeft;
                // This element is among the siblings the totals counted, taking no space as a Ratio size.
                siblingCount = axisTotals.IncludedCount - (IsLayoutSibling(this, onlyParentless) && Visible ? 1 : 0);
                totalRatio = axisTotals.TotalRatio;
            }
            else
            {
                for (int i = 0; i < siblings.Count; i++)
                {
                    RatioSiblingVisitCount++;
                    var sibling = siblings[i];
                    if (IsLayoutSibling(sibling, onlyParentless) && sibling is GraphicalUiElement && sibling.Visible &&
                        (sibling == this || !(sibling.ignoredByParentLayout && skipsIgnored)))
                    {
                        if (sibling != this)
                        {
                            spaceLeft -= GetSpaceTakenBySibling(sibling, parentSize, isWidth);
                            siblingCount++;
                        }
                        if ((isWidth ? sibling.WidthUnits : sibling.HeightUnits) == DimensionUnitType.Ratio)
                        {
                            totalRatio += System.Math.Max(0, isWidth ? sibling.Width : sibling.Height);
                        }
                    }
                }
            }
        }

        if (host != null &&
            GetParentChildrenLayoutForThis(host) == (isWidth ? ChildrenLayout.LeftToRightStack : ChildrenLayout.TopToBottomStack) &&
            host.StackSpacing != 0)
        {
            spaceLeft -= siblingCount * host.StackSpacing;
        }

        // Siblings that overflow the parent leave no space, not negative space.
        spaceLeft = System.Math.Max(0, spaceLeft);

        return totalRatio > 0 ? spaceLeft * (ratio / totalRatio) : spaceLeft;
    }

    /// <summary>
    /// The space <paramref name="sibling"/> takes from its parent's <paramref name="parentSize"/> on one axis. A Ratio
    /// size takes none: the Ratio siblings share what the others leave.
    /// </summary>
    private static float GetSpaceTakenBySibling(GraphicalUiElement sibling, float parentSize, bool isWidth)
    {
        float size = isWidth ? sibling.Width : sibling.Height;
        switch (isWidth ? sibling.WidthUnits : sibling.HeightUnits)
        {
            case DimensionUnitType.Absolute:
                return size;
            case DimensionUnitType.AbsoluteMultipliedByFontScale:
                return size * GlobalFontScale;
            case DimensionUnitType.RelativeToParent:
                return parentSize + size;
            case DimensionUnitType.PercentageOfParent:
                return (parentSize * size) / 100f;
            // Sizes that come from more than the parent are laid out before the Ratio siblings read them.
            case DimensionUnitType.RelativeToChildren:
            case DimensionUnitType.PercentageOfOtherDimension:
            case DimensionUnitType.PercentageOfSourceFile:
            case DimensionUnitType.MaintainFileAspectRatio:
            case DimensionUnitType.ScreenPixel:
            case DimensionUnitType.RelativeToMaxParentOrChildren:
                return isWidth ? sibling.AbsoluteWidth : sibling.AbsoluteHeight;
            default:
                return 0;
        }
    }

    // A visual with no managers (created in code, drawn only through GumBatch) uses the camera of the process-wide
    // ISystemManagers.Default, which follows IGumService.Default. InteractiveGue uses the same fallback for hit testing (#9409).
    private float GetScreenPixelCameraZoom() =>
        (EffectiveManagers ?? ISystemManagers.Default)?.Renderer.Camera.Zoom ?? 1;

    #region Ratio sibling totals

    // Every Ratio child of a parent reads the same space its siblings leave and the same sum of their ratios. Through
    // one pass over the parent's children the parent works them out once per axis instead of once per Ratio child.
    // They are worked out again whenever something they read may have changed since: any layout input (see
    // MarkLayoutInputChanged), a global layout input, the parent's size or children, or the size of a sibling that is
    // laid out before the Ratio siblings read it. A size such a sibling gets from its layout is the only one a pass
    // changes without recording a layout input change.
    private RatioSiblingTotals? _ratioSiblingTotals;
    private static long s_lastRatioSiblingPass;

    private sealed class RatioSiblingTotals
    {
        // The pass over the parent's children running now, 0 when none is.
        public long Pass;
        public readonly RatioSiblingAxisTotals Width = new RatioSiblingAxisTotals();
        public readonly RatioSiblingAxisTotals Height = new RatioSiblingAxisTotals();
    }

    private sealed class RatioSiblingAxisTotals
    {
        // Bumped when a sibling whose size on this axis is laid out first changes size.
        public int SizeVersion;

        // The parent's size less the space its visible siblings take, the number of them, and their Ratio sizes'
        // ratios added up. The siblings a stack or grid skips are left out.
        public float SpaceLeft;
        public int IncludedCount;
        public float TotalRatio;

        // What they were worked out from.
        private long _pass;
        private int _invalidationCount;
        private int _sizeVersion;
        private int _globalInputsEpoch;
        private float _parentSize;
        private IList<GraphicalUiElement>? _siblings;
        private int _siblingCount;
        private bool _onlyParentless;
        private bool _skipsIgnored;

        public void Refresh(long pass, IList<GraphicalUiElement> siblings, bool onlyParentless, bool skipsIgnored,
            float parentSize, bool isWidth)
        {
            int globalInputsEpoch = GetGlobalLayoutInputsEpoch();
            if (pass == _pass && s_layoutInvalidationCount == _invalidationCount && SizeVersion == _sizeVersion &&
                globalInputsEpoch == _globalInputsEpoch && parentSize == _parentSize && siblings == _siblings &&
                siblings.Count == _siblingCount && onlyParentless == _onlyParentless && skipsIgnored == _skipsIgnored)
            {
                return;
            }

            float spaceLeft = parentSize;
            int includedCount = 0;
            float totalRatio = 0;
            for (int i = 0; i < siblings.Count; i++)
            {
                RatioSiblingVisitCount++;
                var sibling = siblings[i];
                if (IsLayoutSibling(sibling, onlyParentless) && sibling is GraphicalUiElement && sibling.Visible &&
                    !(sibling.ignoredByParentLayout && skipsIgnored))
                {
                    // Subtracting a Ratio sibling's 0 leaves the space exactly as it was.
                    spaceLeft -= GetSpaceTakenBySibling(sibling, parentSize, isWidth);
                    includedCount++;
                    if ((isWidth ? sibling.WidthUnits : sibling.HeightUnits) == DimensionUnitType.Ratio)
                    {
                        totalRatio += System.Math.Max(0, isWidth ? sibling.Width : sibling.Height);
                    }
                }
            }

            SpaceLeft = spaceLeft;
            IncludedCount = includedCount;
            TotalRatio = totalRatio;
            _pass = pass;
            _invalidationCount = s_layoutInvalidationCount;
            _sizeVersion = SizeVersion;
            _globalInputsEpoch = globalInputsEpoch;
            _parentSize = parentSize;
            _siblings = siblings;
            _siblingCount = siblings.Count;
            _onlyParentless = onlyParentless;
            _skipsIgnored = skipsIgnored;
        }
    }

    // Opens a pass over this element's children for their Ratio sizes to share totals through, returning the pass
    // it interrupts for EndRatioSiblingPass to restore.
    private long BeginRatioSiblingPass()
    {
        _ratioSiblingTotals ??= new RatioSiblingTotals();
        long previousPass = _ratioSiblingTotals.Pass;
        _ratioSiblingTotals.Pass = System.Threading.Interlocked.Increment(ref s_lastRatioSiblingPass);
        return previousPass;
    }

    private void EndRatioSiblingPass(long previousPass)
    {
        if (_ratioSiblingTotals != null)
        {
            _ratioSiblingTotals.Pass = previousPass;
        }
    }

    // A sibling laid out before the Ratio children read its size has a new size, so totals that took it in are out of date.
    private void NoteSizeChangeForRatioSiblings(float widthBefore, float heightBefore)
    {
        RatioSiblingTotals? totals = EffectiveParentGue?._ratioSiblingTotals;
        if (totals == null)
        {
            return;
        }
        if (widthBefore != mContainedObjectAsIpso!.Width && DoesDimensionNeedUpdateFirstForRatio(mWidthUnit))
        {
            totals.Width.SizeVersion++;
        }
        if (heightBefore != mContainedObjectAsIpso.Height && DoesDimensionNeedUpdateFirstForRatio(mHeightUnit))
        {
            totals.Height.SizeVersion++;
        }
    }

    #endregion

    // Circular units (#5959) can grow a size every layout until it is infinite. Written as 0 instead, so it cannot
    // spread to positions and to the sizes of the parent and siblings. NaN is left alone: it comes from bad input
    // such as a NaN canvas size, which FULL_DIAGNOSTICS reports.
    static float ToFiniteSize(float size) => float.IsInfinity(size) ? 0 : size;

    // Min wins over max when they conflict. A bound that is not a finite number is no limit (#6473, see
    // EffectiveMinWidth); it would otherwise hand an infinite size to the renderable, which throws under FULL_DIAGNOSTICS.
    static float ClampToMinMax(float value, float? min, float? max)
    {
        min = FiniteBoundOrNull(min);
        max = FiniteBoundOrNull(max);
        if (value > max)
        {
            value = max.Value;
        }
        if (value < min)
        {
            value = min.Value;
        }
        return value;
    }

    // A zero, negative or non-finite aspect ratio (such as from an empty texture) cannot size the
    // other axis, so MaintainFileAspectRatio falls back as if the renderable had no aspect ratio.
    static bool IsUsableAspectRatio(float aspectRatio) => aspectRatio > 0 && !float.IsInfinity(aspectRatio);

    // The source size PercentageOfSourceFile and MaintainFileAspectRatio read from a source rectangle: the
    // rectangle itself, or the original (untrimmed) size when the renderable shows a trimmed atlas frame.
    static (float Width, float Height) GetLayoutSourceSize(ITextureCoordinate textureCoordinate, Rectangle sourceRectangle)
    {
        if (textureCoordinate is ITrimmedFrameSource trimmed && trimmed.TryGetFrameTrim(out FrameTrim trim))
        {
            return (trim.OriginalWidth, trim.OriginalHeight);
        }
        return (sourceRectangle.Width, sourceRectangle.Height);
    }

    // The height needed by the counted children this stack skips (IgnoredByParentLayout), for the fixed-size measure,
    // which reads only one stacked child. Visits the flagged children only, so a long list costs a flag check per child.
    private float GetIgnoredByParentLayoutHeight()
    {
        float height = 0;
        for (int i = 0; i < Children!.Count; i++)
        {
            var element = Children[i];
            if (element.ignoredByParentLayout && element.Visible && !element.IgnoredByParentSize &&
                element.GetChildLayoutType(XOrY.Y, this) == ChildType.Absolute)
            {
                height = System.Math.Max(height, element.GetRequiredParentHeight());
            }
        }
        return height;
    }

    private float GetMaxCellHeight(bool considerWrappedStacked, float maxHeight) =>
        System.Math.Max(GetMaxCellHeight(considerWrappedStacked, maxHeight, out float ignoredByLayoutHeight), ignoredByLayoutHeight);

    // ignoredByLayoutHeight: the height needed by the counted children the stack or grid skips
    // (IgnoredByParentLayout), measured as in a Regular parent and left out of the return value.
    private float GetMaxCellHeight(bool considerWrappedStacked, float maxHeight, out float ignoredByLayoutHeight)
    {
        float maxCellHeight = maxHeight;
        float lineHeight = maxHeight;
        bool hasCountedVisibleChild = false;
        ignoredByLayoutHeight = 0;
        for (int i = 0; i < Children!.Count; i++)
        {
            var element = Children[i];
            var childLayout = element.GetChildLayoutType(XOrY.Y, this);
            var considerChild = (childLayout == ChildType.Absolute || (considerWrappedStacked && childLayout == ChildType.StackedWrapped)) && element.IgnoredByParentSize == false;
            if (considerChild && element.Visible)
            {
                var elementHeight = element.GetRequiredParentHeight();

                // If the child uses RelativeToMaxParentOrChildren, its absolute height
                // includes max(parentHeight, childrenHeight). Using that here creates a
                // circular dependency where stale parent values ratchet upward. Instead,
                // use only the children-based size. Position offsets on the child are
                // intentionally not considered — RelativeToMaxParentOrChildren is designed
                // for siblings that fill their parent, not for positioned children.
                if (element.HeightUnits == DimensionUnitType.RelativeToMaxParentOrChildren &&
                    element.mContainedObjectAsIpso != null)
                {
                    elementHeight = ClampToMinMax(element.GetMaxCellHeight(considerWrappedStacked, 0) + element.mHeight,
                        element.MinHeight, element.MaxHeight);
                }

                if (element.IgnoredByParentLayout)
                {
                    ignoredByLayoutHeight = System.Math.Max(ignoredByLayoutHeight, elementHeight);
                }
                else if (this.ChildrenLayout == ChildrenLayout.TopToBottomStack)
                {
                    // Stack spacing is only added between visible children, so skip it
                    // for the first visible child in its line regardless of its index in Children.
                    var lineWithElement = lineHeight + elementHeight;
                    if (hasCountedVisibleChild)
                    {
                        lineWithElement += StackSpacing;
                    }

                    // A wrapping stack moves a child that crosses the max to a new line, so the size is
                    // its longest line (#5806). Lines break against the max, not the current size, so the
                    // measured size does not change where they break. A non-wrapping stack keeps the
                    // child in this line and the caller clamps the full size to the max.
                    if (WrapsChildren && hasCountedVisibleChild && lineWithElement > this.EffectiveMaxHeight)
                    {
                        lineWithElement = elementHeight;
                    }
                    lineHeight = lineWithElement;
                    maxCellHeight = System.Math.Max(maxCellHeight, lineHeight);
                }
                else
                {
                    maxCellHeight = System.Math.Max(maxCellHeight, elementHeight);
                }
                hasCountedVisibleChild |= !element.IgnoredByParentLayout;
            }
        }

        return maxCellHeight;
    }

    /// <summary>
    /// The wrap width a contained text uses in place of its box width (see <see cref="IWrappedText.WrapWidthOverride"/>).
    /// A RelativeToChildren text with a negative Width is narrower than its lines, so its lines stay unwrapped
    /// (or wrapped at MaxWidth) and draw past the box rather than wrapping at it (#8993). A zero or positive
    /// Width makes a box at least as wide as the lines, so they wrap at the box as before.
    /// </summary>
    private float? GetTextWrapWidthOverride() =>
        mWidthUnit == DimensionUnitType.RelativeToChildren && mWidth < 0
            ? EffectiveMaxWidth ?? float.PositiveInfinity
            : null;

    public void UpdateWidth(float parentWidth, bool considerWrappedStacked)
    {
        float pixelWidthToSet = mWidth;

        switch (mWidthUnit)
        {

            #region AbsoluteMultipliedByFontScale

            case DimensionUnitType.AbsoluteMultipliedByFontScale:
                {
                    pixelWidthToSet *= GlobalFontScale;
                }
                break;
            #endregion

            #region ScreenPixel

            case DimensionUnitType.ScreenPixel:
                pixelWidthToSet /= GetScreenPixelCameraZoom();
                break;
            #endregion

            #region RelativeToChildren

            case DimensionUnitType.RelativeToChildren:
                {
                    float maxWidth = 0;

                    if (this.mContainedObjectAsIpso != null)
                    {
                        if (mContainedObjectAsIpso is IText asText)
                        {

                            // Sometimes this crashes in Skia.
                            // Not sure why, but I think it is some kind of internal error. We can tolerate it instead of blow up:
                            try
                            {
                                // It's possible that the text has itself wrapped, but the dimensions changed.
                                if (
                                    // Skia text doesn't have a wrapped text, but we can just check if the text itself is not null or empty
                                    //asText.WrappedText.Count > 0 &&
                                    !string.IsNullOrEmpty(asText.RawText) && asText.Width != null)
                                {
                                    // this could be either because it wrapped, or because the raw text
                                    // actually has newlines. Vic says - this difference could maybe be tested
                                    // but I'm not sure it's worth the extra code for the minor savings here, so just
                                    // set the wrap width to positive infinity and refresh the text
                                    asText.Width = null;
                                }

                                // The width is measured unwrapped even when the lines wrap at MaxWidth.
                                float? wrapWidthOverride = (asText as IWrappedText)?.WrapWidthOverride;
                                if (wrapWidthOverride != null && !float.IsPositiveInfinity(wrapWidthOverride.Value))
                                {
                                    ((IWrappedText)asText).WrapWidthOverride = float.PositiveInfinity;
                                    maxWidth = asText.WrappedTextWidth;
                                    ((IWrappedText)asText).WrapWidthOverride = wrapWidthOverride;
                                }
                                else
                                {
                                    maxWidth = asText.WrappedTextWidth;
                                }
                            }
                            catch (BadImageFormatException)
                            {
                                // not sure why but let's tolerate:
                                // https://appcenter.ms/orgs/Mtn-Green-Engineering/apps/BioCheck-2/crashes/errors/738313670/overview
                                maxWidth = 64;

                                //        // It's possible that the text has itself wrapped, but the dimensions changed.
                                //        if (asText.WrappedText.Count > 0 &&
                                //            (asText.Width != 0 && float.IsPositiveInfinity(asText.Width) == false))
                                //        {
                                //            // this could be either because it wrapped, or because the raw text
                                //            // actually has newlines. Vic says - this difference could maybe be tested
                                //            // but I'm not sure it's worth the extra code for the minor savings here, so just
                                //            // set the wrap width to positive infinity and refresh the text
                                //            asText.Width = float.PositiveInfinity;
                                //        }

                                //        maxWidth = asText.WrappedTextWidth;
                            }
                        }

                        float maxCellWidth = GetMaxCellWidth(considerWrappedStacked, maxWidth, out float ignoredByLayoutWidth);
                        _measuredLineWidth = maxCellWidth;

                        maxWidth = System.Math.Max(maxCellWidth, ignoredByLayoutWidth);

                        if (this.ChildrenLayout == ChildrenLayout.AutoGridHorizontal || this.ChildrenLayout == ChildrenLayout.AutoGridVertical)
                        {
                            // Cell counts below 1 are placed as 1 (see GetCellDimensions), so size them the same way.
                            var numberOfHorizontalCells = System.Math.Max(1, this.AutoGridHorizontalCells);

                            // If auto grid vertical, then it can expand horizontally
                            if (ChildrenLayout == ChildrenLayout.AutoGridVertical)
                            {
                                var rowCount = System.Math.Max(1, this.AutoGridVerticalCells);
                                var requiredColumnCount = (int)Math.Ceiling((float)GetPlacedChildCount() / rowCount);
                                numberOfHorizontalCells = System.Math.Max(numberOfHorizontalCells, requiredColumnCount);
                            }
                            // We got the largest size for one child, but that child must be contained within a cell, and all cells must be
                            // at least that same size, so we multiply the size by the number of cells wide
                            maxWidth = maxCellWidth * numberOfHorizontalCells + (numberOfHorizontalCells-1) * StackSpacing;
                            // A child the grid skips takes no cell and counts as in a Regular parent.
                            maxWidth = System.Math.Max(maxWidth, ignoredByLayoutWidth);
                        }
                    }

                    pixelWidthToSet = maxWidth + mWidth;
                }
                break;
            #endregion

            #region Percentage (of parent)

            case DimensionUnitType.PercentageOfParent:
                {
                    pixelWidthToSet = parentWidth * mWidth / 100.0f;
                }
                break;
            #endregion

            #region PercentageOfSourceFile

            case DimensionUnitType.PercentageOfSourceFile:
                {
                    bool wasSet = false;

                    if (mTextureWidth > 0 && TextureAddress != TextureAddress.EntireTexture)
                    {
                        pixelWidthToSet = mTextureWidth * mWidth / 100.0f;
                        wasSet = true;
                    }

                    if (mContainedObjectAsIpso is ITextureCoordinate iTextureCoordinate)
                    {
                        var width = iTextureCoordinate.TextureWidth;
                        if (width != null)
                        {
                            pixelWidthToSet = width.Value * mWidth / 100.0f;
                            wasSet = true;
                        }

                        // If the address is dimension based, then that means texture coords depend on dimension...but we
                        // can't make dimension based on texture coords as that would cause a circular reference
                        if (iTextureCoordinate.SourceRectangle.HasValue && mTextureAddress != TextureAddress.DimensionsBased)
                        {
                            pixelWidthToSet = GetLayoutSourceSize(iTextureCoordinate, iTextureCoordinate.SourceRectangle.Value).Width * mWidth / 100.0f;
                            wasSet = true;
                        }
                    }

                    if (!wasSet)
                    {
                        pixelWidthToSet = 64 * mWidth / 100.0f;
                    }
                }
                break;
            #endregion

            #region MaintainFileAspectRatio

            case DimensionUnitType.MaintainFileAspectRatio:
                {
                    bool wasSet = false;

                    if (mContainedObjectAsIpso is IAspectRatio aspectRatioObject && IsUsableAspectRatio(aspectRatioObject.AspectRatio))
                    {
                        // mWidth is a percent where 100 means maintain aspect ratio
                        pixelWidthToSet = AbsoluteHeight * aspectRatioObject.AspectRatio * (mWidth / 100.0f);
                        wasSet = true;

                        if (wasSet && mContainedObjectAsIpso is ITextureCoordinate iTextureCoordinate)
                        {
                            if (iTextureCoordinate.SourceRectangle.HasValue && mTextureAddress != TextureAddress.DimensionsBased)
                            {
                                var sourceSize = GetLayoutSourceSize(iTextureCoordinate, iTextureCoordinate.SourceRectangle.Value);
                                var scale = 1f;
                                if (sourceSize.Height != 0)
                                {
                                    scale = AbsoluteHeight / sourceSize.Height;
                                }
                                pixelWidthToSet = sourceSize.Width * scale * mWidth / 100.0f;
                            }
                        }
                    }
                    if (!wasSet)
                    {
                        pixelWidthToSet = 64 * mWidth / 100.0f;
                    }
                }
                break;
            #endregion

            #region RelativeToParent (in pixels)

            case DimensionUnitType.RelativeToParent:
                {
                    pixelWidthToSet = parentWidth + mWidth;
                }
                break;
            #endregion

            #region PercentageOfOtherDimension

            case DimensionUnitType.PercentageOfOtherDimension:
                {
                    pixelWidthToSet = RequiredContainedObject.Height * mWidth / 100.0f;
                }
                break;
            #endregion

            #region Ratio

            case DimensionUnitType.Ratio:
                {
                    pixelWidthToSet = GetRatioSize(parentWidth, isWidth: true);
                }
                break;
                #endregion

            #region RelativeToMaxParentOrChildren

            case DimensionUnitType.RelativeToMaxParentOrChildren:
                {
                    float parentBasedSize = parentWidth;

                    float childrenBasedSize = 0;
                    if (this.mContainedObjectAsIpso != null)
                    {
                        childrenBasedSize = GetMaxCellWidth(considerWrappedStacked, childrenBasedSize);
                    }
                    _measuredLineWidth = childrenBasedSize;
                    // mWidth acts as padding on children, matching RelativeToChildren behavior
                    childrenBasedSize += mWidth;

                    pixelWidthToSet = System.Math.Max(parentBasedSize, childrenBasedSize);
                }
                break;

            #endregion
        }


        pixelWidthToSet = ClampToMinMax(ToFiniteSize(pixelWidthToSet), _minWidth, _maxWidth);
        if (_effectiveSnapLayoutToWholePixels)
        {
            pixelWidthToSet = SnapSize(pixelWidthToSet, XOrY.X);
        }

        RequiredContainedObject.Width = pixelWidthToSet;


    }

    private float GetMaxCellWidth(bool considerWrappedStacked, float maxWidth) =>
        System.Math.Max(GetMaxCellWidth(considerWrappedStacked, maxWidth, out float ignoredByLayoutWidth), ignoredByLayoutWidth);

    // ignoredByLayoutWidth: the width needed by the counted children the stack or grid skips
    // (IgnoredByParentLayout), measured as in a Regular parent and left out of the return value.
    private float GetMaxCellWidth(bool considerWrappedStacked, float maxWidth, out float ignoredByLayoutWidth)
    {
        float maxCellWidth = maxWidth;
        float lineWidth = maxWidth;
        bool hasCountedVisibleChild = false;
        ignoredByLayoutWidth = 0;
        for (int i = 0; i < this.Children!.Count; i++)
        {
            var element = this.Children[i];
            var childLayout = element.GetChildLayoutType(XOrY.X, this);
            var considerChild = (childLayout == ChildType.Absolute || (considerWrappedStacked && childLayout == ChildType.StackedWrapped)) && element.IgnoredByParentSize == false;

            if (considerChild && element.Visible)
            {
                var elementWidth = element.GetRequiredParentWidth();

                // If the child uses RelativeToMaxParentOrChildren, its absolute width
                // includes max(parentWidth, childrenWidth). Using that here creates a
                // circular dependency where stale parent values ratchet upward. Instead,
                // use only the children-based size. Position offsets on the child are
                // intentionally not considered — RelativeToMaxParentOrChildren is designed
                // for siblings that fill their parent, not for positioned children.
                if (element.WidthUnits == DimensionUnitType.RelativeToMaxParentOrChildren &&
                    element.mContainedObjectAsIpso != null)
                {
                    elementWidth = ClampToMinMax(element.GetMaxCellWidth(considerWrappedStacked, 0) + element.mWidth,
                        element.MinWidth, element.MaxWidth);
                }

                if (element.IgnoredByParentLayout)
                {
                    ignoredByLayoutWidth = System.Math.Max(ignoredByLayoutWidth, elementWidth);
                }
                else if (this.ChildrenLayout == ChildrenLayout.LeftToRightStack)
                {
                    // Stack spacing is only added between visible children, so skip it
                    // for the first visible child in its line regardless of its index in Children.
                    var lineWithElement = lineWidth + elementWidth;
                    if (hasCountedVisibleChild)
                    {
                        lineWithElement += StackSpacing;
                    }

                    // A wrapping stack moves a child that crosses the max to a new line, so the size is
                    // its longest line (#5806). Lines break against the max, not the current size, so the
                    // measured size does not change where they break. A non-wrapping stack keeps the
                    // child in this line and the caller clamps the full size to the max.
                    if (WrapsChildren && hasCountedVisibleChild && lineWithElement > this.EffectiveMaxWidth)
                    {
                        lineWithElement = elementWidth;
                    }
                    lineWidth = lineWithElement;
                    maxCellWidth = System.Math.Max(maxCellWidth, lineWidth);
                }
                else
                {
                    maxCellWidth = System.Math.Max(maxCellWidth, elementWidth);
                }
                hasCountedVisibleChild |= !element.IgnoredByParentLayout;
            }
        }

        return maxCellWidth;
    }
}
