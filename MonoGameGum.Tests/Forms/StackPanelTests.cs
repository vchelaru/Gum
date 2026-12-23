using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.Managers;
using Shouldly;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// StackPanel lays its children out along its Orientation, Spacing apart, with no UpdateLayout call by hand.
/// </summary>
public class StackPanelTests : BaseTestClass
{
    [Theory]
    [InlineData(Orientation.Vertical)]
    [InlineData(Orientation.Horizontal)]
    public void Spacing_ShouldSpaceChildren_InBothOrientations(Orientation orientation)
    {
        StackPanel stackPanel = new StackPanel { Orientation = orientation, Spacing = 6 };
        List<Panel> children = new List<Panel>();
        for (int i = 0; i < 3; i++)
        {
            Panel child = new Panel();
            child.Visual.WidthUnits = DimensionUnitType.Absolute;
            child.Visual.HeightUnits = DimensionUnitType.Absolute;
            child.Width = 40;
            child.Height = 20;
            stackPanel.AddChild(child);
            children.Add(child);
        }

        stackPanel.Spacing.ShouldBe(6);
        AssertStacked(orientation);

        Orientation other = orientation == Orientation.Vertical ? Orientation.Horizontal : Orientation.Vertical;
        stackPanel.Orientation = other;

        AssertStacked(other);

        void AssertStacked(Orientation expected)
        {
            bool isVertical = expected == Orientation.Vertical;
            stackPanel.Visual.ChildrenLayout.ShouldBe(
                isVertical ? ChildrenLayout.TopToBottomStack : ChildrenLayout.LeftToRightStack);
            children.Select(child => child.Visual.AbsoluteTop)
                .ShouldBe(isVertical ? new float[] { 0, 26, 52 } : new float[] { 0, 0, 0 });
            children.Select(child => child.Visual.AbsoluteLeft)
                .ShouldBe(isVertical ? new float[] { 0, 0, 0 } : new float[] { 0, 46, 92 });
        }
    }
}
