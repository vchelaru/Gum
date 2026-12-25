using Gum.Converters;
using Gum.DataTypes;
using Gum.Wireframe;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

#if FRB
namespace MonoGameGum.Forms.Controls;
#endif


#if !FRB
namespace Gum.Forms.Controls;


#endif

/// <summary>
/// Control which allows the user to resize two adjacent siblings.
/// </summary>
public class Splitter : Gum.Forms.Controls.FrameworkElement

{
    /// <summary>
    /// The explicitly-set resize behavior. If null, resize behavior is determined
    /// by layout.
    /// </summary>
    public ResizeBehavior? ResizeBehavior
    {
        get => _resizeBehavior;
        set
        {
            if (_resizeBehavior != value)
            {
                _resizeBehavior = value;
                ReportFormsPropertyChanged();
            }
        }
    }

    ResizeBehavior? _resizeBehavior;

    ResizeBehavior EffectiveResizeBehavior
    {
        get
        {
            if (ResizeBehavior.HasValue)
            {
                return ResizeBehavior.Value;
            }

            var parentAsPanel = Visual.Parent as GraphicalUiElement;
            if (parentAsPanel != null)
            {
                if (parentAsPanel.ChildrenLayout == Gum.Managers.ChildrenLayout.LeftToRightStack)
                {
                    return Controls.ResizeBehavior.Columns;
                }
                else if (parentAsPanel.ChildrenLayout == Gum.Managers.ChildrenLayout.TopToBottomStack)
                {
                    return Controls.ResizeBehavior.Rows;
                }
            }

            if (Visual.WidthUnits == Gum.DataTypes.DimensionUnitType.RelativeToParent ||
                Visual.WidthUnits == Gum.DataTypes.DimensionUnitType.PercentageOfParent)
            {
                // it's stretched horizontally, so it is probably resizing rows:
                return Controls.ResizeBehavior.Rows;
            }
            if (Visual.HeightUnits == Gum.DataTypes.DimensionUnitType.RelativeToParent ||
                Visual.HeightUnits == Gum.DataTypes.DimensionUnitType.PercentageOfParent)
            {
                // it's stretched vertically, so it is probably resizing columns:
                return Controls.ResizeBehavior.Columns;
            }

            return Controls.ResizeBehavior.Rows;
        }
    }

    /// <summary>
    /// Creates a new Splitter using default visuals.
    /// </summary>
    public Splitter() : base() { }

    /// <summary>
    /// Creates a new Splitter using the specified visual.
    /// </summary>
    /// <param name="visual">The visual to use.</param>
    public Splitter(InteractiveGue visual) : base(visual) { }

    protected override void ReactToVisualChanged()
    {
        if (Visual != null)
        {
            Visual.RollOn += HandleRollOn;
            Visual.Push += HandleVisualPush;
            Visual.Dragging += HandleVisualDragging;
        }
        base.ReactToVisualChanged();
    }

    /// <inheritdoc/>
    protected override void ReactToVisualRemoved()
    {
        base.ReactToVisualRemoved();

        Visual.RollOn -= HandleRollOn;
        Visual.Push -= HandleVisualPush;
        Visual.Dragging -= HandleVisualDragging;

        // The grab offsets were measured against the removed visual.
        leftGrabbedInOffset = null;
        topGrabbedInOffset = null;
    }

    float? leftGrabbedInOffset;
    float? topGrabbedInOffset;

    private void HandleRollOn(object? sender, EventArgs e)
    {
        CustomCursor = EffectiveResizeBehavior == Controls.ResizeBehavior.Columns ?
            Cursors.SizeWE :
            Cursors.SizeNS;
    }

    private void HandleVisualPush(object? sender, EventArgs e)
    {

        var cursorX = FrameworkElement.MainCursor.XRespectingGumZoomAndBounds();
        var cursorY = FrameworkElement.MainCursor.YRespectingGumZoomAndBounds();

        leftGrabbedInOffset = null;
        topGrabbedInOffset = null;

        var relativeToLeftIn = cursorX - Visual.AbsoluteLeft;
        var relativeToTopIn = cursorY - Visual.AbsoluteTop;

        leftGrabbedInOffset = relativeToLeftIn;
        topGrabbedInOffset = relativeToTopIn;
    }

    private void HandleVisualDragging(object? sender, EventArgs e)
    {
        var parent = this.Visual.Parent as GraphicalUiElement;

        if (parent == null || topGrabbedInOffset == null || leftGrabbedInOffset == null)
        {
            // can't do anything without a parent
            return;
        }

        float changeInPixels = 0;

        if (EffectiveResizeBehavior == Controls.ResizeBehavior.Rows)
        {
            var cursorY = FrameworkElement.MainCursor.YRespectingGumZoomAndBounds();
            changeInPixels = cursorY - (Visual.AbsoluteTop + topGrabbedInOffset!.Value);

        }
        else
        {
            var cursorX = FrameworkElement.MainCursor.XRespectingGumZoomAndBounds();
            changeInPixels = cursorX - (Visual.AbsoluteLeft + leftGrabbedInOffset!.Value);
        }

        if(changeInPixels != 0)
        {
            int index = parent.Children.IndexOf(this.Visual);
            GraphicalUiElement? previous = index > 0 ? parent.Children[index - 1] : null;
            GraphicalUiElement? next = index < parent.Children.Count - 1 ? parent.Children[index + 1] : null;
            VisualLayout previousBefore = VisualLayout.Of(previous);
            VisualLayout nextBefore = VisualLayout.Of(next);

            ApplyResizeChangeInPixels(changeInPixels);

            RecordDrag(previous, previousBefore);
            RecordDrag(next, nextBefore);
        }

    }

    /// <summary>
    /// Resizes the previous and next siblings based on the changeInPixels parameter.
    /// </summary>
    /// <param name="changeInPixels">The number of pixels to resize, where positive is to the right or down dependin gon the effective resize behavior.</param>
    public void ApplyResizeChangeInPixels(float changeInPixels)
    {
        if (this.Visual.Parent is not GraphicalUiElement parent)
        {
            return;
        }

        var index = parent.Children.IndexOf(this.Visual);

        GraphicalUiElement? firstVisual = null;
        GraphicalUiElement? secondVisual = null;

        if (index > 0)
        {
            firstVisual = parent.Children[index - 1] as GraphicalUiElement;
        }
        if (index < parent.Children.Count - 1)
        {
            secondVisual = parent.Children[index + 1] as GraphicalUiElement;
        }

        var resizeBehavior = EffectiveResizeBehavior;
        if(firstVisual != null)
        {
            if(resizeBehavior == Controls.ResizeBehavior.Rows)
            {
                var absoluteHeight = firstVisual.AbsoluteHeight;
                if(firstVisual.EffectiveMinHeight != null)
                {
                    absoluteHeight -= firstVisual.EffectiveMinHeight.Value;
                }
                changeInPixels = Math.Max(-absoluteHeight, changeInPixels);
            }
            else
            {
                var absoluteWidth = firstVisual.AbsoluteWidth;
                if(firstVisual.EffectiveMinWidth != null)
                {
                    absoluteWidth -= firstVisual.EffectiveMinWidth.Value;
                }
                changeInPixels = Math.Max(-absoluteWidth, changeInPixels);
            }
        }
        if (secondVisual != null)
        {
            if(resizeBehavior == Controls.ResizeBehavior.Rows)
            {
                var absoluteHeight = secondVisual.AbsoluteHeight;
                if(secondVisual.EffectiveMinHeight != null)
                {
                    absoluteHeight -= secondVisual.EffectiveMinHeight.Value;
                }
                changeInPixels = Math.Min(absoluteHeight, changeInPixels);
            }
            else
            {
                var absoluteWidth = secondVisual.AbsoluteWidth;
                if(secondVisual.EffectiveMinWidth != null)
                {
                    absoluteWidth -= secondVisual.EffectiveMinWidth.Value;
                }
                changeInPixels = Math.Min(absoluteWidth, changeInPixels);
            }
        }

        DimensionUnitType? firstUnits;
        DimensionUnitType? secondUnits;


        if (resizeBehavior == Controls.ResizeBehavior.Rows)
        {
            firstUnits = firstVisual?.HeightUnits;
            secondUnits = secondVisual?.HeightUnits;
        }
        else
        {
            firstUnits = firstVisual?.WidthUnits;
            secondUnits = secondVisual?.WidthUnits;
        }

        var isFirstAbsolute =
            firstUnits != DimensionUnitType.PercentageOfParent &&
            firstUnits != DimensionUnitType.Ratio &&
            firstUnits != DimensionUnitType.PercentageOfSourceFile &&
            firstUnits != DimensionUnitType.PercentageOfOtherDimension &&
            firstUnits != DimensionUnitType.MaintainFileAspectRatio;

        var isSecondAbsolute =
            secondUnits != DimensionUnitType.PercentageOfParent &&
            secondUnits != DimensionUnitType.Ratio &&
            secondUnits != DimensionUnitType.PercentageOfSourceFile &&
            secondUnits != DimensionUnitType.PercentageOfOtherDimension &&
            secondUnits != DimensionUnitType.MaintainFileAspectRatio;

        var wasFirstLayoutSuspended = firstVisual?.IsLayoutSuspended;
        var wasSecondLayoutSuspended = secondVisual?.IsLayoutSuspended;

        if (firstVisual != null && firstVisual.IsLayoutSuspended == false)
        {
            firstVisual.SuspendLayout();
        }
        if (secondVisual != null && secondVisual.IsLayoutSuspended == false)
        {
            secondVisual.SuspendLayout();
        }

        // Ratios have to be handled together
        if (firstVisual != null && secondVisual != null &&
            firstUnits == DimensionUnitType.Ratio && secondUnits == DimensionUnitType.Ratio)
        {
            if (resizeBehavior == Controls.ResizeBehavior.Rows)
            {
                var ratioToAdd = RatioResizeCalculator.GetRatioDeltaForPixelDelta(
                    firstVisual.Height, firstVisual.AbsoluteHeight, changeInPixels);
                firstVisual.Height += ratioToAdd;
                secondVisual.Height -= ratioToAdd;
            }
            else
            {
                var ratioToAdd = RatioResizeCalculator.GetRatioDeltaForPixelDelta(
                    firstVisual.Width, firstVisual.AbsoluteWidth, changeInPixels);
                firstVisual.Width += ratioToAdd;
                secondVisual.Width -= ratioToAdd;
            }
        }
        else
        {
            if (firstVisual == null)
            {
                // no previous sibling to resize
            }
            else if (firstUnits == DimensionUnitType.PercentageOfParent)
            {
                if (resizeBehavior == Controls.ResizeBehavior.Rows)
                {
                    var heightInPixels = firstVisual.AbsoluteHeight;
                    var newAbsoluteHeight = heightInPixels + changeInPixels;

                    // convert considering the parent's absolute height
                    firstVisual.Height =
                        (newAbsoluteHeight / parent.AbsoluteHeight) * 100.0f;

                }
                else // columns
                {
                    var widthInPixels = firstVisual.AbsoluteWidth;
                    var newAbsoluteWidth = widthInPixels + changeInPixels;

                    // convert considering the parent's absolute width
                    firstVisual.Width =
                        (newAbsoluteWidth / parent.AbsoluteWidth) * 100.0f;
                }
            }
            else if (isFirstAbsolute)
            {
                if (resizeBehavior == Controls.ResizeBehavior.Rows)
                {
                    firstVisual.Height += changeInPixels;
                }
                else // columns
                {
                    firstVisual.Width += changeInPixels;
                }
            }
            else if(firstUnits == DimensionUnitType.Ratio)
            {
                if (resizeBehavior == Controls.ResizeBehavior.Rows)
                {
                    firstVisual.Height += RatioResizeCalculator.GetRatioDeltaForPixelDelta(
                        firstVisual.Height, firstVisual.AbsoluteHeight, changeInPixels);
                }
                else // columns
                {
                    firstVisual.Width += RatioResizeCalculator.GetRatioDeltaForPixelDelta(
                        firstVisual.Width, firstVisual.AbsoluteWidth, changeInPixels);
                }
            }


            if (secondVisual == null)
            {
                // no next sibling to resize
            }
            else if (secondUnits == DimensionUnitType.PercentageOfParent)
            {
                if (resizeBehavior == Controls.ResizeBehavior.Rows)
                {
                    var heightInPixels = secondVisual.AbsoluteHeight;
                    var newAbsoluteHeight = heightInPixels - changeInPixels;
                    // convert considering the parent's absolute height
                    secondVisual.Height =
                        (newAbsoluteHeight / parent.AbsoluteHeight) * 100.0f;
                }
                else // columns
                {
                    var widthInPixels = secondVisual.AbsoluteWidth;
                    var newAbsoluteWidth = widthInPixels - changeInPixels;
                    // convert considering the parent's absolute width
                    secondVisual.Width =
                        (newAbsoluteWidth / parent.AbsoluteWidth) * 100.0f;
                }
            }
            else if (isSecondAbsolute)
            {
                if (resizeBehavior == Controls.ResizeBehavior.Rows)
                {
                    secondVisual.Height -= changeInPixels;
                }
                else // columns
                {
                    secondVisual.Width -= changeInPixels;
                }
            }
            else if(secondUnits == DimensionUnitType.Ratio)
            {
                if (resizeBehavior == Controls.ResizeBehavior.Rows)
                {
                    secondVisual.Height -= RatioResizeCalculator.GetRatioDeltaForPixelDelta(
                        secondVisual.Height, secondVisual.AbsoluteHeight, changeInPixels);
                }
                else // columns
                {
                    secondVisual.Width -= RatioResizeCalculator.GetRatioDeltaForPixelDelta(
                        secondVisual.Width, secondVisual.AbsoluteWidth, changeInPixels);
                }
            }
        }

        if(wasFirstLayoutSuspended == false)
        {
            firstVisual?.ClearDirtyLayoutState();
            firstVisual?.ResumeLayout();
        }
        if(wasSecondLayoutSuspended == false)
        {
            secondVisual?.ClearDirtyLayoutState();
            secondVisual?.ResumeLayout();
        }

        // If we do not take extra precautions on layouts, then resizing the splitter causes:
        // 1. The first item to resize, which can propagate upward to the parent object recursively, causing
        //    a top-level layout
        // 2. The second item to resize, which can also propagate upward to the parent object recursively, causing
        //    a top-level layout
        // This can be very expensive. When a resize happens, the net size should be the same before and after
        // the resize, so nothing above the splitter's parent should need a resize. Therefore, we can
        // suppress and clear all layouts on the first/second, then do a single layout on the parent.
        // This can reduce layout calls considerably, especially if the parent is itself in a complex layout.
        parent.UpdateLayout(updateParent: false, updateChildren: true);
    }
}
