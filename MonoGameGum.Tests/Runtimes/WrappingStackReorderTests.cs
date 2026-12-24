using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

// A child of a wrapping stack is placed from the line of the sibling before it, and that sibling can still have the
// line of an earlier order, or of another stack (#9835).
public class WrappingStackReorderTests : BaseTestClass
{
    private static ContainerRuntime MakeStack(ChildrenLayout layout) => new()
    {
        Width = 50,
        Height = 50,
        ChildrenLayout = layout,
        WrapsChildren = true,
    };

    [Theory]
    [InlineData(ChildrenLayout.LeftToRightStack)]
    [InlineData(ChildrenLayout.TopToBottomStack)]
    public void MoveChildToFrontOfAnotherStack_ShouldRestack_WhenItWasOnALaterLine(ChildrenLayout layout)
    {
        ContainerRuntime source = MakeStack(layout);
        ContainerRuntime target = MakeStack(layout);
        ContainerRuntime alreadyInTarget = new() { Width = 50, Height = 50 };
        // Fills its line across the stack, so the stack's pass over its absolute children leaves it out.
        ContainerRuntime moved = layout == ChildrenLayout.LeftToRightStack
            ? new()
            {
                Width = 50,
                Height = 100,
                HeightUnits = DimensionUnitType.PercentageOfParent,
                XUnits = GeneralUnitType.Percentage,
            }
            : new()
            {
                Width = 100,
                WidthUnits = DimensionUnitType.PercentageOfParent,
                Height = 50,
                YUnits = GeneralUnitType.Percentage,
            };
        source.Children.Add(new ContainerRuntime { Width = 50, Height = 50 });
        source.Children.Add(moved);
        target.Children.Add(alreadyInTarget);

        source.Children.Remove(moved);
        target.Children.Insert(0, moved);

        bool isLeftToRight = layout == ChildrenLayout.LeftToRightStack;
        (isLeftToRight ? moved.AbsoluteTop : moved.AbsoluteLeft).ShouldBe(0);
        (isLeftToRight ? alreadyInTarget.AbsoluteTop : alreadyInTarget.AbsoluteLeft).ShouldBe(50);
    }

    [Fact]
    public void MoveLastChildToFront_ShouldRestack_WhenAChildIsAlignedToTheBottomOfItsLine()
    {
        ContainerRuntime stack = MakeStack(ChildrenLayout.LeftToRightStack);
        ContainerRuntime first = new()
        {
            Width = 50,
            Height = 50,
            XUnits = GeneralUnitType.Percentage,
            YUnits = GeneralUnitType.Percentage,
        };
        ContainerRuntime bottomAligned = new()
        {
            Width = 50,
            Height = 30,
            HeightUnits = DimensionUnitType.PercentageOfParent,
            XUnits = GeneralUnitType.Percentage,
            YUnits = GeneralUnitType.PixelsFromLarge,
            YOrigin = VerticalAlignment.Bottom,
        };
        ContainerRuntime last = new()
        {
            Width = 1,
            WidthUnits = DimensionUnitType.Ratio,
            Height = 90,
            HeightUnits = DimensionUnitType.PercentageOfParent,
        };
        stack.Children.Add(first);
        stack.Children.Add(bottomAligned);
        stack.Children.Add(last);

        stack.Children.Remove(last);
        stack.Children.Insert(0, last);

        // The others leave no width for the Ratio child, so it shares the first line. That line is 45 high: a child
        // placed by a percent does not count toward its line.
        last.AbsoluteTop.ShouldBe(0);
        first.AbsoluteTop.ShouldBe(0);
        bottomAligned.AbsoluteTop.ShouldBe(45);
    }

    [Fact]
    public void AddChildren_ShouldLayOut_WhenTheStackIsSizedToChildrenPlacedFromItsBottom()
    {
        ContainerRuntime stack = MakeStack(ChildrenLayout.TopToBottomStack);
        stack.Height = 0;
        stack.HeightUnits = DimensionUnitType.RelativeToChildren;
        for (int i = 0; i < 3; i++)
        {
            stack.Children.Add(new ContainerRuntime { Width = 50, Height = 50 });
        }
        stack.Children.Add(new ContainerRuntime
        {
            Width = -10,
            WidthUnits = DimensionUnitType.RelativeToParent,
            Height = 50,
            XUnits = GeneralUnitType.PixelsFromLarge,
            YUnits = GeneralUnitType.PixelsFromLarge,
        });

        Should.NotThrow(() => stack.Children.Add(new ContainerRuntime
        {
            Width = 50,
            Height = 50,
            YUnits = GeneralUnitType.PixelsFromLarge,
        }));
    }
}
