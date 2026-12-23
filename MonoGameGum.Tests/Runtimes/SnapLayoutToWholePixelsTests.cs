using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Converters;
using Gum.Managers;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

public class SnapLayoutToWholePixelsTests : BaseTestClass
{
    private static ProgressBar CreateProgressBar(bool? snap, out ContainerRuntime indicator)
    {
        ContainerRuntime visual = new() { Width = 128, SnapLayoutToWholePixels = snap };
        ContainerRuntime track = new() { Name = "TrackInstance", Width = 0, WidthUnits = DimensionUnitType.RelativeToParent };
        visual.AddChild(track);
        indicator = new ContainerRuntime { Name = "IndicatorInstance" };
        track.AddChild(indicator);
        return new ProgressBar(visual);
    }

    private static void ShouldBeWhole(float value) => value.ShouldBe(MathF.Round(value));

    [Fact]
    public void ProgressBar_Snapped_FillIsWholePixels()
    {
        var bar = CreateProgressBar(true, out var indicator);

        bar.Value = 10;
        indicator.AbsoluteWidth.ShouldBe(13f);

        bar.Value = 33;
        indicator.AbsoluteWidth.ShouldBe(42f);
    }

    [Fact]
    public void ProgressBar_Unset_FillStaysFractional()
    {
        var bar = CreateProgressBar(null, out var indicator);

        bar.Value = 10;

        indicator.AbsoluteWidth.ShouldBe(12.8f, 0.001f);
    }

    [Fact]
    public void Ratio_OneOneOneOf100_TilesTheParentWithNoGap()
    {
        ContainerRuntime parent = new()
        {
            Width = 100, Height = 10, SnapLayoutToWholePixels = true, ChildrenLayout = ChildrenLayout.LeftToRightStack
        };
        for (int i = 0; i < 3; i++)
        {
            parent.AddChild(new ContainerRuntime { Width = 1, WidthUnits = DimensionUnitType.Ratio });
        }

        parent.UpdateLayout();

        AssertTiles(parent, expectedRight: 100);
    }

    [Fact]
    public void Ratio_WithStackSpacing_TilesTheParentWithNoGap()
    {
        ContainerRuntime parent = new()
        {
            Width = 10, Height = 101, SnapLayoutToWholePixels = true,
            ChildrenLayout = ChildrenLayout.TopToBottomStack, StackSpacing = 2
        };
        for (int i = 0; i < 3; i++)
        {
            parent.AddChild(new ContainerRuntime { Height = 1, HeightUnits = DimensionUnitType.Ratio });
        }

        parent.UpdateLayout();

        var kids = parent.Children.Cast<GraphicalUiElement>().ToArray();
        kids[0].AbsoluteTop.ShouldBe(0);
        for (int i = 0; i < kids.Length; i++)
        {
            ShouldBeWhole(kids[i].AbsoluteTop);
            ShouldBeWhole(kids[i].AbsoluteHeight);
            if (i > 0)
            {
                kids[i].AbsoluteTop.ShouldBe(kids[i - 1].AbsoluteBottom + 2);
            }
        }
        kids[^1].AbsoluteBottom.ShouldBe(101);
    }

    [Fact]
    public void Percentage_ThreeThirdsOf101InAStack_TileTheParentWithNoOverflow()
    {
        ContainerRuntime parent = new()
        {
            Width = 101, Height = 10, SnapLayoutToWholePixels = true, ChildrenLayout = ChildrenLayout.LeftToRightStack
        };
        for (int i = 0; i < 3; i++)
        {
            parent.AddChild(new ContainerRuntime { Width = 100 / 3f, WidthUnits = DimensionUnitType.PercentageOfParent });
        }

        parent.UpdateLayout();

        AssertTiles(parent, expectedRight: 101);
    }

    private static void AssertTiles(ContainerRuntime parent, float expectedRight)
    {
        var kids = parent.Children.Cast<GraphicalUiElement>().ToArray();
        kids[0].AbsoluteLeft.ShouldBe(0);
        for (int i = 0; i < kids.Length; i++)
        {
            ShouldBeWhole(kids[i].AbsoluteLeft);
            ShouldBeWhole(kids[i].AbsoluteWidth);
            if (i > 0)
            {
                kids[i].AbsoluteLeft.ShouldBe(kids[i - 1].AbsoluteRight);
            }
        }
        kids[^1].AbsoluteRight.ShouldBe(expectedRight);
    }

    [Fact]
    public void BothSizesFromTheOtherDimension_InAStack_AreWholeAndTheNextSiblingFollows()
    {
        ContainerRuntime parent = new()
        {
            Width = 100, Height = 20, SnapLayoutToWholePixels = true, ChildrenLayout = ChildrenLayout.LeftToRightStack
        };
        // Each size reads the other, so layout uses the values as pixels.
        ContainerRuntime first = new()
        {
            Width = 10.4f, WidthUnits = DimensionUnitType.PercentageOfOtherDimension,
            Height = 5.3f, HeightUnits = DimensionUnitType.PercentageOfOtherDimension
        };
        ContainerRuntime second = new() { Width = 10, Height = 10 };
        parent.AddChild(first);
        parent.AddChild(second);

        first.AbsoluteWidth.ShouldBe(10);
        first.AbsoluteHeight.ShouldBe(5);
        second.AbsoluteLeft.ShouldBe(10);

        first.Width = 10.6f;

        first.AbsoluteWidth.ShouldBe(11);
        second.AbsoluteLeft.ShouldBe(11);
    }

    [Fact]
    public void Centered_InAnOddParent_LandsOnWholePixels()
    {
        ContainerRuntime parent = new() { Width = 101, Height = 101, SnapLayoutToWholePixels = true };
        ContainerRuntime child = new() { Width = 10, Height = 10 };
        parent.AddChild(child);

        child.Anchor(Anchor.Center);

        ShouldBeWhole(child.AbsoluteLeft);
        ShouldBeWhole(child.AbsoluteTop);
        child.AbsoluteWidth.ShouldBe(10);
    }

    [Theory]
    [InlineData(11f, 10f, 1f)]
    [InlineData(101f, 10f, 46f)]
    [InlineData(10f, 11f, 0f)]
    [InlineData(10f, 21f, -5f)]
    public void Centered_OnAHalfPixel_RoundsRightAndDownWhateverItsSize(float parentSize, float childSize, float expectedLeft)
    {
        ContainerRuntime parent = new() { Width = parentSize, Height = parentSize, SnapLayoutToWholePixels = true };
        ContainerRuntime child = new()
        {
            Width = childSize, Height = childSize,
            XUnits = GeneralUnitType.PixelsFromMiddle, XOrigin = HorizontalAlignment.Center,
            YUnits = GeneralUnitType.PixelsFromMiddle, YOrigin = VerticalAlignment.Center,
        };
        parent.AddChild(child);

        parent.UpdateLayout();

        child.AbsoluteLeft.ShouldBe(expectedLeft);
        child.AbsoluteTop.ShouldBe(expectedLeft);
    }

    [Theory]
    [InlineData(-0.5f, 0f)]
    [InlineData(-2.5f, -2f)]
    public void NegativeHalfPixelPosition_RoundsRightAndDown(float position, float expected)
    {
        ContainerRuntime parent = new() { Width = 100, Height = 100, SnapLayoutToWholePixels = true };
        ContainerRuntime child = new() { Width = 10, Height = 10 };
        parent.AddChild(child);

        child.X = position;
        child.Y = position;

        child.AbsoluteLeft.ShouldBe(expected);
        child.AbsoluteTop.ShouldBe(expected);
        child.AbsoluteWidth.ShouldBe(10);
        child.AbsoluteHeight.ShouldBe(10);
    }

    [Fact]
    public void Stack_FirstChildAtNegativeHalfPixel_RoundsRightAndTheNextSiblingFollows()
    {
        ContainerRuntime parent = new()
        {
            Width = 100, Height = 10, SnapLayoutToWholePixels = true, ChildrenLayout = ChildrenLayout.LeftToRightStack
        };
        ContainerRuntime first = new() { Width = 10, Height = 10, X = -0.5f };
        ContainerRuntime second = new() { Width = 10, Height = 10 };
        parent.AddChild(first);
        parent.AddChild(second);

        parent.UpdateLayout();

        first.AbsoluteLeft.ShouldBe(0);
        first.AbsoluteWidth.ShouldBe(10);
        second.AbsoluteLeft.ShouldBe(10);
    }

    [Fact]
    public void ReversedStack_OfHalfPixelChildren_StartsAtZero()
    {
        ContainerRuntime parent = new()
        {
            Width = 0, WidthUnits = DimensionUnitType.RelativeToChildren, Height = 10,
            SnapLayoutToWholePixels = true, ChildrenLayout = ChildrenLayout.LeftToRightStack, ReversesChildren = true
        };
        ContainerRuntime first = new() { Width = 10.5f, Height = 10 };
        ContainerRuntime second = new() { Width = 10.5f, Height = 10 };
        parent.AddChild(first);
        parent.AddChild(second);

        parent.UpdateLayout();

        MathF.Min(first.AbsoluteLeft, second.AbsoluteLeft).ShouldBe(0);
    }

    [Fact]
    public void XSetter_InARegularParent_RoundsThePosition()
    {
        ContainerRuntime parent = new() { Width = 100, Height = 100, SnapLayoutToWholePixels = true };
        ContainerRuntime child = new() { Width = 10, Height = 10 };
        parent.AddChild(child);
        parent.UpdateLayout();

        child.X = 10.4f;
        child.AbsoluteLeft.ShouldBe(10f);

        child.Y = 20.6f;
        child.AbsoluteTop.ShouldBe(21f);
    }

    [Fact]
    public void XSetter_MovingAFractionalWidth_KeepsTheSize()
    {
        ContainerRuntime parent = new() { Width = 100, Height = 100, SnapLayoutToWholePixels = true };
        ContainerRuntime child = new() { Width = 33.5f, Height = 10 };
        parent.AddChild(child);
        parent.UpdateLayout();
        child.AbsoluteWidth.ShouldBe(34);

        child.X = 0.6f;

        child.AbsoluteLeft.ShouldBe(1);
        child.AbsoluteWidth.ShouldBe(34);
    }

    [Fact]
    public void StackedChild_AfterAFractionalSiblingResizes_TakesTheRoundedEdges()
    {
        ContainerRuntime parent = new()
        {
            Width = 100, Height = 10, SnapLayoutToWholePixels = true, ChildrenLayout = ChildrenLayout.LeftToRightStack
        };
        ContainerRuntime first = new() { Width = 10.2f };
        ContainerRuntime second = new() { Width = 10.6f };
        parent.AddChild(first);
        parent.AddChild(second);
        // Edges 0, 10.2 and 20.8 round to 0, 10 and 21.
        second.AbsoluteLeft.ShouldBe(10);
        second.AbsoluteWidth.ShouldBe(11);

        // Edges 0, 10.4 and 21 round to 0, 10 and 21.
        first.Width = 10.4f;
        second.AbsoluteWidth.ShouldBe(11);

        // Edges 0, 10.6 and 21.2 round to 0, 11 and 21.
        first.Width = 10.6f;
        first.AbsoluteWidth.ShouldBe(11);
        second.AbsoluteLeft.ShouldBe(11);
        second.AbsoluteWidth.ShouldBe(10);
    }

    [Fact]
    public void RotatedParent_ChildIsNotSnapped()
    {
        ContainerRuntime parent = new() { Width = 100, Height = 100, Rotation = 30, SnapLayoutToWholePixels = true };
        ContainerRuntime child = new() { X = 10, Y = 0, Width = 10.4f, Height = 10 };
        parent.AddChild(child);

        parent.UpdateLayout();

        float dx = child.AbsoluteLeft - parent.AbsoluteLeft;
        float dy = child.AbsoluteTop - parent.AbsoluteTop;
        MathF.Sqrt(dx * dx + dy * dy).ShouldBe(10f, 0.001f);
        child.AbsoluteWidth.ShouldBe(10.4f, 0.001f);
    }

    [Fact]
    public void RotatedElement_ItsOwnSizeIsNotSnapped()
    {
        ContainerRuntime parent = new() { Width = 100, Height = 100, SnapLayoutToWholePixels = true };
        ContainerRuntime child = new() { X = 10.4f, Width = 10.4f, Height = 10, Rotation = 45 };
        parent.AddChild(child);

        parent.UpdateLayout();

        child.AbsoluteWidth.ShouldBe(10.4f, 0.001f);
    }

    [Fact]
    public void TextSizedToItsContent_RoundsUpAndDoesNotWrap()
    {
        ContainerRuntime parent = new() { Width = 300, Height = 100 };
        // 0.3 pixels added to the measured text, so rounding to nearest would cut into the text.
        TextRuntime text = new() { Text = "Hello world ijl", Width = 0.3f, WidthUnits = DimensionUnitType.RelativeToChildren };
        parent.AddChild(text);
        parent.UpdateLayout();
        float unsnappedWidth = text.AbsoluteWidth;
        (unsnappedWidth - MathF.Floor(unsnappedWidth)).ShouldBeInRange(0.01f, 0.49f);

        parent.SnapLayoutToWholePixels = true;

        text.AbsoluteWidth.ShouldBe(MathF.Ceiling(unsnappedWidth));
        text.WrappedText.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void AbsoluteWidthSetToMeasuredTextWidth_DoesNotWrap(bool isSnapped, bool isAfterAFractionalSibling)
    {
        ContainerRuntime parent = new() { Width = 300, Height = 100, SnapLayoutToWholePixels = isSnapped };
        if (isAfterAFractionalSibling)
        {
            parent.ChildrenLayout = ChildrenLayout.LeftToRightStack;
            parent.AddChild(new ContainerRuntime { X = 0.5f, Width = 10 });
        }
        TextRuntime text = new() { FontScale = 0.5f, Text = "Self-delivering", WidthUnits = DimensionUnitType.RelativeToChildren };
        parent.AddChild(text);
        parent.UpdateLayout();
        float measuredWidth = text.AbsoluteWidth;

        text.WidthUnits = DimensionUnitType.Absolute;
        text.Width = measuredWidth;

        text.AbsoluteWidth.ShouldBe(measuredWidth);
        text.WrappedText.Count.ShouldBe(1);
    }

    [Fact]
    public void Setting_OnAParentWithChildren_IsInheritedUnlessTheChildOverrides()
    {
        ContainerRuntime root = new();
        ContainerRuntime child = new();
        ContainerRuntime grandchild = new();
        ContainerRuntime optOut = new() { SnapLayoutToWholePixels = false };
        ContainerRuntime underOptOut = new();
        root.AddChild(child);
        child.AddChild(grandchild);
        root.AddChild(optOut);
        optOut.AddChild(underOptOut);

        root.SnapLayoutToWholePixels = true;

        child.EffectiveSnapLayoutToWholePixels.ShouldBeTrue();
        grandchild.EffectiveSnapLayoutToWholePixels.ShouldBeTrue();
        optOut.EffectiveSnapLayoutToWholePixels.ShouldBeFalse();
        underOptOut.EffectiveSnapLayoutToWholePixels.ShouldBeFalse();

        root.SnapLayoutToWholePixels = null;

        grandchild.EffectiveSnapLayoutToWholePixels.ShouldBeFalse();
    }

    [Fact]
    public void Reparenting_EveryWay_RefreshesTheInheritedValue()
    {
        ContainerRuntime snapped = new() { SnapLayoutToWholePixels = true };

        ContainerRuntime viaAddChild = new();
        snapped.AddChild(viaAddChild);
        viaAddChild.EffectiveSnapLayoutToWholePixels.ShouldBeTrue();

        ContainerRuntime viaChildrenAdd = new();
        snapped.Children.Add(viaChildrenAdd);
        viaChildrenAdd.EffectiveSnapLayoutToWholePixels.ShouldBeTrue();

        ContainerRuntime viaInsert = new();
        snapped.Children.Insert(0, viaInsert);
        viaInsert.EffectiveSnapLayoutToWholePixels.ShouldBeTrue();

        ContainerRuntime viaParent = new();
        viaParent.Parent = snapped;
        viaParent.EffectiveSnapLayoutToWholePixels.ShouldBeTrue();

        ContainerRuntime replacement = new();
        snapped.Children[0] = replacement;
        replacement.EffectiveSnapLayoutToWholePixels.ShouldBeTrue();
        viaInsert.EffectiveSnapLayoutToWholePixels.ShouldBeFalse();

        snapped.Children.Remove(viaChildrenAdd);
        viaChildrenAdd.EffectiveSnapLayoutToWholePixels.ShouldBeFalse();

        snapped.Children.Clear();
        viaAddChild.EffectiveSnapLayoutToWholePixels.ShouldBeFalse();
    }

    [Fact]
    public void Constructor_WithAContainerThatHasNoRenderable_InheritsFromIt()
    {
        // A screen has no renderable, so the constructor records it as the container without setting Parent.
        GraphicalUiElement screen = new() { SnapLayoutToWholePixels = true };

        GraphicalUiElement instance = new(new InvisibleRenderable(), screen);

        instance.Parent.ShouldBeNull();
        instance.EffectiveSnapLayoutToWholePixels.ShouldBeTrue();
    }

    [Fact]
    public void ElementGueContainingThis_WhenSet_InheritsFromTheContainer()
    {
        GraphicalUiElement screen = new() { SnapLayoutToWholePixels = true };
        GraphicalUiElement instance = new(new InvisibleRenderable());

        instance.ElementGueContainingThis = screen;

        instance.EffectiveSnapLayoutToWholePixels.ShouldBeTrue();
    }

    [Fact]
    public void Clone_OfAnInheritingChild_StartsDetachedAndUnsnapped()
    {
        ContainerRuntime snapped = new() { SnapLayoutToWholePixels = true };
        ContainerRuntime child = new();
        snapped.AddChild(child);

        var clone = child.Clone();

        clone.EffectiveSnapLayoutToWholePixels.ShouldBeFalse();
    }

    // 1366 x 770 at zoom 3 and 4, a canvas just over a whole size, and a whole canvas.
    public static TheoryData<float, float, float, float> Canvases => new()
    {
        { 1366 / 3f, 770 / 3f, 456, 257 },
        { 1366 / 4f, 770 / 4f, 342, 193 },
        { 100.2f, 50.2f, 101, 51 },
        { 100, 50, 100, 50 },
    };

    // BaseTestClass puts the canvas back after each test.
    private static void SetCanvas(float width, float height)
    {
        GraphicalUiElement.CanvasWidth = width;
        GraphicalUiElement.CanvasHeight = height;
    }

    private static void ShouldFill(GraphicalUiElement element, float width, float height)
    {
        element.AbsoluteLeft.ShouldBe(0);
        element.AbsoluteTop.ShouldBe(0);
        element.AbsoluteRight.ShouldBe(width);
        element.AbsoluteBottom.ShouldBe(height);
    }

    [Theory]
    [MemberData(nameof(Canvases))]
    public void Canvas_ElementAddedToManagersOrALayer_CoversItOnWholePixels(
        float canvasWidth, float canvasHeight, float expectedWidth, float expectedHeight)
    {
        SetCanvas(canvasWidth, canvasHeight);
        SystemManagers managers = SystemManagers.Default;
        Layer layer = managers.Renderer.AddLayer();
        try
        {
            foreach (Layer? target in new Layer?[] { null, layer })
            {
                ContainerRuntime screen = new() { SnapLayoutToWholePixels = true };
                screen.Dock(Dock.Fill);
                ContainerRuntime corner = new() { Width = 10, Height = 10 };
                screen.AddChild(corner);
                corner.Anchor(Anchor.BottomRight);
                ContainerRuntime alone = new() { Width = 10, Height = 10, SnapLayoutToWholePixels = true };
                alone.Anchor(Anchor.BottomRight);
                screen.AddToManagers(managers, target);
                alone.AddToManagers(managers, target);
                try
                {
                    screen.UpdateLayout();
                    alone.UpdateLayout();

                    ShouldFill(screen, expectedWidth, expectedHeight);
                    foreach (ContainerRuntime element in new[] { corner, alone })
                    {
                        element.AbsoluteLeft.ShouldBe(expectedWidth - 10);
                        element.AbsoluteTop.ShouldBe(expectedHeight - 10);
                    }
                }
                finally
                {
                    screen.RemoveFromManagers();
                    alone.RemoveFromManagers();
                }
            }
        }
        finally
        {
            managers.Renderer.RemoveLayer(layer);
        }
    }

    [Theory]
    [MemberData(nameof(Canvases))]
    public void Canvas_SnappedScreenUnderAnUnsnappedRoot_CoversItAndTheRootKeepsTheCanvasSize(
        float canvasWidth, float canvasHeight, float expectedWidth, float expectedHeight)
    {
        SetCanvas(canvasWidth, canvasHeight);
        ContainerRuntime root = new();
        root.Dock(Dock.Fill);
        ContainerRuntime screen = new() { SnapLayoutToWholePixels = true };
        root.AddChild(screen);
        screen.Dock(Dock.Fill);
        root.UpdateLayout();

        ShouldFill(screen, expectedWidth, expectedHeight);
        root.AbsoluteWidth.ShouldBe(canvasWidth);
        root.AbsoluteHeight.ShouldBe(canvasHeight);
    }

    [Theory]
    [MemberData(nameof(Canvases))]
    public void Canvas_ScreenWithNoRenderable_AndItsChildrenCoverIt(
        float canvasWidth, float canvasHeight, float expectedWidth, float expectedHeight)
    {
        SetCanvas(canvasWidth, canvasHeight);
        GraphicalUiElement screen = new() { SnapLayoutToWholePixels = true };
        GraphicalUiElement fill = new(new InvisibleRenderable(), screen);
        fill.Dock(Dock.Fill);
        fill.UpdateLayout();

        screen.AbsoluteWidth.ShouldBe(expectedWidth);
        screen.AbsoluteHeight.ShouldBe(expectedHeight);
        ShouldFill(fill, expectedWidth, expectedHeight);
    }

    // Canvases that do and do not divide by the cell count, fractional and whole.
    [Theory]
    [InlineData(1366 / 3f, 770 / 3f, 456, 257, 3, false, false, 0f)]
    [InlineData(1366 / 3f, 770 / 3f, 456, 257, 5, false, false, 0f)]
    [InlineData(1366 / 3f, 770 / 3f, 456, 257, 5, true, false, 2f)]
    [InlineData(1366 / 3f, 770 / 3f, 456, 257, 5, true, true, 0f)]
    [InlineData(1366 / 4f, 770 / 4f, 342, 193, 4, true, false, 0f)]
    [InlineData(1366 / 4f, 770 / 4f, 342, 193, 4, false, true, 2f)]
    [InlineData(100f, 101f, 100, 101, 3, false, false, 0f)]
    [InlineData(101f, 100f, 101, 100, 3, true, true, 2f)]
    public void Grid_CellsFillTheParentWithNoGapOrOverlap(float canvasWidth, float canvasHeight,
        float expectedWidth, float expectedHeight, int columns, bool dockFill, bool reversed, float spacing)
    {
        SetCanvas(canvasWidth, canvasHeight);
        ContainerRuntime grid = new()
        {
            SnapLayoutToWholePixels = true, ChildrenLayout = ChildrenLayout.AutoGridHorizontal,
            AutoGridHorizontalCells = columns, AutoGridVerticalCells = 3,
            StackSpacing = spacing, ReversesChildren = reversed
        };
        grid.Dock(Dock.Fill);
        for (int i = 0; i < columns * 3; i++)
        {
            ContainerRuntime cell = new()
            {
                Width = 0, WidthUnits = DimensionUnitType.RelativeToParent,
                Height = 0, HeightUnits = DimensionUnitType.RelativeToParent
            };
            grid.AddChild(cell);
            if (dockFill)
            {
                cell.Dock(Dock.Fill);
            }
        }
        grid.UpdateLayout();

        GraphicalUiElement[] cells = grid.Children.Cast<GraphicalUiElement>().ToArray();
        if (reversed)
        {
            Array.Reverse(cells);
        }
        for (int i = 0; i < cells.Length; i++)
        {
            cells[i].AbsoluteLeft.ShouldBe(i % columns == 0 ? 0 : cells[i - 1].AbsoluteRight + spacing);
            cells[i].AbsoluteTop.ShouldBe(i < columns ? 0 : cells[i - columns].AbsoluteBottom + spacing);
            ShouldBeWhole(cells[i].AbsoluteRight);
            ShouldBeWhole(cells[i].AbsoluteBottom);
        }
        cells[^1].AbsoluteRight.ShouldBe(expectedWidth);
        cells[^1].AbsoluteBottom.ShouldBe(expectedHeight);
    }

    [Theory]
    [InlineData(Anchor.TopLeft)]
    [InlineData(Anchor.Center)]
    [InlineData(Anchor.BottomRight)]
    public void Grid_WholeSizedChildAnchoredInItsCell_KeepsItsSize(Anchor anchor)
    {
        ContainerRuntime grid = new()
        {
            Width = 100, Height = 101, SnapLayoutToWholePixels = true,
            ChildrenLayout = ChildrenLayout.AutoGridHorizontal, AutoGridHorizontalCells = 3, AutoGridVerticalCells = 3
        };
        for (int i = 0; i < 9; i++)
        {
            ContainerRuntime child = new() { Width = 10, Height = 10 };
            grid.AddChild(child);
            child.Anchor(anchor);
        }
        grid.UpdateLayout();

        foreach (GraphicalUiElement child in grid.Children)
        {
            ShouldBeWhole(child.AbsoluteLeft);
            ShouldBeWhole(child.AbsoluteTop);
            child.AbsoluteWidth.ShouldBe(10);
            child.AbsoluteHeight.ShouldBe(10);
        }
        if (anchor == Anchor.BottomRight)
        {
            grid.Children[8].AbsoluteRight.ShouldBe(100);
            grid.Children[8].AbsoluteBottom.ShouldBe(101);
        }
    }
}
