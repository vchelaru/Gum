using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// ReversesChildren: children fill in the opposite order on every axis the parent's layout fills. A stack mirrors
/// along its stacking axis (and its line axis when it wraps); an auto-grid mirrors on both axes. A child's offset on
/// a reversed axis still means the gap after the previous child, now toward the start edge.
/// </summary>
public class LayoutReversesChildrenTests : BaseTestClass
{
    static ContainerRuntime Box(float width, float height, float x = 0, float y = 0)
    {
        ContainerRuntime box = new();
        box.WidthUnits = DimensionUnitType.Absolute;
        box.HeightUnits = DimensionUnitType.Absolute;
        box.Width = width;
        box.Height = height;
        box.X = x;
        box.Y = y;
        return box;
    }

    static ContainerRuntime Parent(ChildrenLayout layout, float width, float height, bool reverses)
    {
        ContainerRuntime parent = Box(width, height);
        parent.ChildrenLayout = layout;
        parent.ReversesChildren = reverses;
        return parent;
    }

    // A stack child sized (main, cross) along the stack.
    static ContainerRuntime StackChild(ChildrenLayout stack, float main, float cross, float mainOffset = 0, float crossOffset = 0) =>
        stack == ChildrenLayout.TopToBottomStack
            ? Box(cross, main, x: crossOffset, y: mainOffset)
            : Box(main, cross, x: mainOffset, y: crossOffset);

    static float MainStart(ChildrenLayout stack, GraphicalUiElement element) =>
        stack == ChildrenLayout.TopToBottomStack ? element.AbsoluteTop : element.AbsoluteLeft;

    static float CrossStart(ChildrenLayout stack, GraphicalUiElement element) =>
        stack == ChildrenLayout.TopToBottomStack ? element.AbsoluteLeft : element.AbsoluteTop;

    [Theory]
    [InlineData(ChildrenLayout.TopToBottomStack, false, 0, 25, 60)]
    [InlineData(ChildrenLayout.LeftToRightStack, false, 0, 25, 60)]
    // Parent is 200 along the stack: the first child ends at 200, each next one ends 5 before the previous starts.
    [InlineData(ChildrenLayout.TopToBottomStack, true, 180, 145, 100)]
    [InlineData(ChildrenLayout.LeftToRightStack, true, 180, 145, 100)]
    public void Stack_ShouldFillFromFarEdge_WhenReversed(ChildrenLayout stack, bool reverses, float first, float second, float third)
    {
        ContainerRuntime parent = Parent(stack, 200, 200, reverses);
        parent.StackSpacing = 5;
        ContainerRuntime a = StackChild(stack, 20, 10);
        ContainerRuntime b = StackChild(stack, 30, 10);
        ContainerRuntime c = StackChild(stack, 40, 10);
        parent.AddChild(a);
        parent.AddChild(b);
        parent.AddChild(c);

        MainStart(stack, a).ShouldBe(first);
        MainStart(stack, b).ShouldBe(second);
        MainStart(stack, c).ShouldBe(third);
        CrossStart(stack, c).ShouldBe(0);
    }

    [Theory]
    [InlineData(ChildrenLayout.TopToBottomStack, false, 10, 38)]
    [InlineData(ChildrenLayout.LeftToRightStack, false, 10, 38)]
    // First child: 10 in from the far edge (ends at 190). Second: 5 spacing plus its own 3 before the first child's start.
    [InlineData(ChildrenLayout.TopToBottomStack, true, 170, 132)]
    [InlineData(ChildrenLayout.LeftToRightStack, true, 170, 132)]
    public void Stack_ShouldTreatChildOffsetAsGapAfterPrevious_WhenReversed(ChildrenLayout stack, bool reverses, float first, float second)
    {
        ContainerRuntime parent = Parent(stack, 200, 200, reverses);
        parent.StackSpacing = 5;
        ContainerRuntime a = StackChild(stack, 20, 10, mainOffset: 10, crossOffset: 7);
        ContainerRuntime b = StackChild(stack, 30, 10, mainOffset: 3, crossOffset: 9);
        parent.AddChild(a);
        parent.AddChild(b);

        MainStart(stack, a).ShouldBe(first);
        MainStart(stack, b).ShouldBe(second);
        // The cross axis of a stack that does not wrap is not reversed.
        CrossStart(stack, a).ShouldBe(7);
        CrossStart(stack, b).ShouldBe(9);
    }

    [Theory]
    [InlineData(ChildrenLayout.TopToBottomStack)]
    [InlineData(ChildrenLayout.LeftToRightStack)]
    public void Stack_ShouldSkipInvisibleChild_WhenReversed(ChildrenLayout stack)
    {
        ContainerRuntime parent = Parent(stack, 200, 200, reverses: true);
        parent.StackSpacing = 5;
        ContainerRuntime a = StackChild(stack, 20, 10);
        ContainerRuntime hidden = StackChild(stack, 30, 10);
        hidden.Visible = false;
        ContainerRuntime c = StackChild(stack, 40, 10);
        parent.AddChild(a);
        parent.AddChild(hidden);
        parent.AddChild(c);

        MainStart(stack, a).ShouldBe(180);
        MainStart(stack, c).ShouldBe(135);

        hidden.Visible = true;

        MainStart(stack, hidden).ShouldBe(145);
        MainStart(stack, c).ShouldBe(100);
    }

    [Theory]
    [InlineData(ChildrenLayout.TopToBottomStack)]
    [InlineData(ChildrenLayout.LeftToRightStack)]
    public void Stack_ShouldSizeToChildrenAsUnreversed_WhenReversedAndRelativeToChildren(ChildrenLayout stack)
    {
        ContainerRuntime parent = Parent(stack, 0, 0, reverses: true);
        parent.WidthUnits = DimensionUnitType.RelativeToChildren;
        parent.HeightUnits = DimensionUnitType.RelativeToChildren;
        parent.StackSpacing = 5;
        ContainerRuntime a = StackChild(stack, 20, 10);
        ContainerRuntime b = StackChild(stack, 30, 10);
        parent.AddChild(a);
        parent.AddChild(b);

        (stack == ChildrenLayout.TopToBottomStack ? parent.AbsoluteHeight : parent.AbsoluteWidth).ShouldBe(55);
        MainStart(stack, a).ShouldBe(35);
        MainStart(stack, b).ShouldBe(0);

        // Growing a child grows the parent, which moves every child.
        if (stack == ChildrenLayout.TopToBottomStack) b.Height = 40; else b.Width = 40;

        MainStart(stack, a).ShouldBe(45);
        MainStart(stack, b).ShouldBe(0);
    }

    [Theory]
    [InlineData(ChildrenLayout.TopToBottomStack)]
    [InlineData(ChildrenLayout.LeftToRightStack)]
    public void Stack_ShouldMoveLaterChildren_WhenEarlierChildResizes(ChildrenLayout stack)
    {
        ContainerRuntime parent = Parent(stack, 200, 200, reverses: true);
        ContainerRuntime a = StackChild(stack, 20, 10);
        ContainerRuntime b = StackChild(stack, 30, 10);
        parent.AddChild(a);
        parent.AddChild(b);

        if (stack == ChildrenLayout.TopToBottomStack) a.Height = 50; else a.Width = 50;

        MainStart(stack, a).ShouldBe(150);
        MainStart(stack, b).ShouldBe(120);
    }

    [Fact]
    public void Stack_ShouldReLayOut_WhenReversesChildrenChanges()
    {
        ContainerRuntime parent = Parent(ChildrenLayout.TopToBottomStack, 200, 200, reverses: false);
        ContainerRuntime a = Box(10, 20);
        ContainerRuntime b = Box(10, 30);
        parent.AddChild(a);
        parent.AddChild(b);

        parent.ReversesChildren = true;

        a.AbsoluteTop.ShouldBe(180);
        b.AbsoluteTop.ShouldBe(150);

        parent.ReversesChildren = false;

        a.AbsoluteTop.ShouldBe(0);
        b.AbsoluteTop.ShouldBe(20);
    }

    [Fact]
    public void Stack_ShouldFillFromFarEdge_WhenReversedWithFixedChildrenSize()
    {
        ContainerRuntime parent = Parent(ChildrenLayout.TopToBottomStack, 100, 200, reverses: true);
        parent.UseFixedStackChildrenSize = true;
        parent.StackSpacing = 5;
        ContainerRuntime a = Box(10, 20);
        ContainerRuntime b = Box(10, 20);
        ContainerRuntime c = Box(10, 20);
        parent.AddChild(a);
        parent.AddChild(b);
        parent.AddChild(c);

        a.AbsoluteTop.ShouldBe(180);
        b.AbsoluteTop.ShouldBe(155);
        c.AbsoluteTop.ShouldBe(130);
    }

    [Fact]
    public void LeftToRightStack_ShouldRunLeftToRight_WhenFlippedHorizontallyAndReversed()
    {
        ContainerRuntime parent = Parent(ChildrenLayout.LeftToRightStack, 200, 200, reverses: true);
        parent.FlipHorizontal = true;
        ContainerRuntime a = Box(20, 10);
        ContainerRuntime b = Box(30, 10);
        parent.AddChild(a);
        parent.AddChild(b);

        a.AbsoluteLeft.ShouldBe(0);
        b.AbsoluteLeft.ShouldBe(20);
    }

    [Theory]
    // Unreversed: column/row 0 holds the first two children, the third wraps to the next line.
    [InlineData(ChildrenLayout.TopToBottomStack, false, 0, 0, 0, 45, 35, 0)]
    [InlineData(ChildrenLayout.LeftToRightStack, false, 0, 0, 45, 0, 0, 35)]
    // Reversed: the first line sits at the far cross edge and fills from the far main edge.
    [InlineData(ChildrenLayout.TopToBottomStack, true, 70, 60, 70, 15, 35, 60)]
    [InlineData(ChildrenLayout.LeftToRightStack, true, 60, 70, 15, 70, 60, 35)]
    public void WrappingStack_ShouldStartAtFarCorner_WhenReversed(ChildrenLayout stack, bool reverses,
        float aLeft, float aTop, float bLeft, float bTop, float cLeft, float cTop)
    {
        ContainerRuntime parent = Parent(stack, 100, 100, reverses);
        parent.WrapsChildren = true;
        parent.StackSpacing = 5;
        // 40 along the stack, 30 across: two fit in a line of 100 (40 + 5 + 40), the third wraps.
        ContainerRuntime a = StackChild(stack, 40, 30);
        ContainerRuntime b = StackChild(stack, 40, 30);
        ContainerRuntime c = StackChild(stack, 40, 30);
        parent.AddChild(a);
        parent.AddChild(b);
        parent.AddChild(c);

        a.AbsoluteLeft.ShouldBe(aLeft);
        a.AbsoluteTop.ShouldBe(aTop);
        b.AbsoluteLeft.ShouldBe(bLeft);
        b.AbsoluteTop.ShouldBe(bTop);
        c.AbsoluteLeft.ShouldBe(cLeft);
        c.AbsoluteTop.ShouldBe(cTop);
    }

    [Theory]
    [InlineData(ChildrenLayout.TopToBottomStack)]
    [InlineData(ChildrenLayout.LeftToRightStack)]
    public void WrappingStack_ShouldSizeToChildrenAsUnreversed_WhenReversedAndRelativeToChildren(ChildrenLayout stack)
    {
        ContainerRuntime parent = Parent(stack, 100, 100, reverses: true);
        parent.WrapsChildren = true;
        if (stack == ChildrenLayout.TopToBottomStack) parent.WidthUnits = DimensionUnitType.RelativeToChildren;
        else parent.HeightUnits = DimensionUnitType.RelativeToChildren;
        parent.Width = stack == ChildrenLayout.TopToBottomStack ? 0 : 100;
        parent.Height = stack == ChildrenLayout.TopToBottomStack ? 100 : 0;
        ContainerRuntime a = StackChild(stack, 60, 30);
        ContainerRuntime b = StackChild(stack, 60, 20);
        parent.AddChild(a);
        parent.AddChild(b);

        // Two lines, 30 then 20 across: 50 total.
        (stack == ChildrenLayout.TopToBottomStack ? parent.AbsoluteWidth : parent.AbsoluteHeight).ShouldBe(50);
        CrossStart(stack, a).ShouldBe(20);
        CrossStart(stack, b).ShouldBe(0);
        MainStart(stack, a).ShouldBe(40);
        MainStart(stack, b).ShouldBe(40);
    }

    [Theory]
    [InlineData(ChildrenLayout.AutoGridHorizontal, false, 0, 0, 55, 0, 0, 55)]
    [InlineData(ChildrenLayout.AutoGridVertical, false, 0, 0, 0, 55, 55, 0)]
    // Reversed: the first child takes the bottom-right cell, and its place in the cell mirrors too.
    [InlineData(ChildrenLayout.AutoGridHorizontal, true, 90, 90, 35, 90, 90, 35)]
    [InlineData(ChildrenLayout.AutoGridVertical, true, 90, 90, 90, 35, 35, 90)]
    public void AutoGrid_ShouldStartAtBottomRight_WhenReversed(ChildrenLayout layout, bool reverses,
        float aLeft, float aTop, float bLeft, float bTop, float cLeft, float cTop)
    {
        ContainerRuntime parent = Parent(layout, 100, 100, reverses);
        parent.AutoGridHorizontalCells = 2;
        parent.AutoGridVerticalCells = 2;
        parent.StackSpacing = 10;
        // Cells are 45 x 45 with a 10 gap.
        ContainerRuntime a = Box(10, 10);
        ContainerRuntime b = Box(10, 10);
        ContainerRuntime c = Box(10, 10);
        parent.AddChild(a);
        parent.AddChild(b);
        parent.AddChild(c);

        a.AbsoluteLeft.ShouldBe(aLeft);
        a.AbsoluteTop.ShouldBe(aTop);
        b.AbsoluteLeft.ShouldBe(bLeft);
        b.AbsoluteTop.ShouldBe(bTop);
        c.AbsoluteLeft.ShouldBe(cLeft);
        c.AbsoluteTop.ShouldBe(cTop);
    }

    [Fact]
    public void Regular_ShouldIgnoreReversesChildren()
    {
        ContainerRuntime parent = Parent(ChildrenLayout.Regular, 200, 200, reverses: true);
        ContainerRuntime a = Box(20, 20, x: 5, y: 6);
        parent.AddChild(a);

        a.AbsoluteLeft.ShouldBe(5);
        a.AbsoluteTop.ShouldBe(6);
    }

    [Fact]
    public void SetProperty_ShouldSetReversesChildren()
    {
        ContainerRuntime parent = Parent(ChildrenLayout.TopToBottomStack, 200, 200, reverses: false);

        parent.SetProperty("ReversesChildren", true);

        parent.ReversesChildren.ShouldBeTrue();
    }

    [Theory]
    // Unrounded edges of 10.5, 10 and 10 tall children: 0, 10.5, 20.5, 30.5 from the start, rounded away from zero.
    // Reversed, the edges are 100, 89.5, 79.5, 69.5 and round to different pixels.
    [InlineData(false, 0, 11, 21, 11, 10, 10)]
    [InlineData(true, 90, 80, 70, 10, 10, 10)]
    public void Stack_ShouldKeepSnappedSiblingsTouching_WhenReversed(bool reverses,
        float firstTop, float secondTop, float thirdTop, float firstHeight, float secondHeight, float thirdHeight)
    {
        ContainerRuntime parent = Parent(ChildrenLayout.TopToBottomStack, 100, 100, reverses);
        parent.SnapLayoutToWholePixels = true;
        ContainerRuntime a = Box(10, 10.5f);
        ContainerRuntime b = Box(10, 10);
        ContainerRuntime c = Box(10, 10);
        parent.AddChild(a);
        parent.AddChild(b);
        parent.AddChild(c);

        a.AbsoluteTop.ShouldBe(firstTop);
        b.AbsoluteTop.ShouldBe(secondTop);
        c.AbsoluteTop.ShouldBe(thirdTop);
        a.AbsoluteHeight.ShouldBe(firstHeight);
        b.AbsoluteHeight.ShouldBe(secondHeight);
        c.AbsoluteHeight.ShouldBe(thirdHeight);
    }
}
