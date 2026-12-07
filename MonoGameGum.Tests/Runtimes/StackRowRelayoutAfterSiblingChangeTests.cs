using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using System;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// A row of a stack is changed through one of the layout inputs, then the stack is laid out again because
/// a sibling row changed size. Every element of the changed row must end where a layout from scratch puts it.
/// </summary>
public class StackRowRelayoutAfterSiblingChangeTests : BaseTestClass
{
    static ContainerRuntime AddBox(GraphicalUiElement parent, string name, float width, float height)
    {
        ContainerRuntime box = new() { Name = name };
        box.WidthUnits = DimensionUnitType.Absolute;
        box.HeightUnits = DimensionUnitType.Absolute;
        box.Width = width;
        box.Height = height;
        parent.AddChild(box);
        return box;
    }

    static ContainerRuntime AddSizedToChildren(GraphicalUiElement parent, string name, ChildrenLayout layout)
    {
        ContainerRuntime container = new() { Name = name };
        container.WidthUnits = DimensionUnitType.RelativeToChildren;
        container.HeightUnits = DimensionUnitType.RelativeToChildren;
        container.Width = 0;
        container.Height = 0;
        container.ChildrenLayout = layout;
        parent.AddChild(container);
        return container;
    }

    static void ThreeBoxesInStack(SiblingRows rows)
    {
        rows.Subject.ChildrenLayout = ChildrenLayout.LeftToRightStack;
        AddBox(rows.Subject, "A", 30, 10);
        AddBox(rows.Subject, "B", 40, 20);
        AddBox(rows.Subject, "C", 50, 15);
    }

    static void Check(Action<SiblingRows> fill, Action<SiblingRows> change) =>
        SiblingRows.ShouldMatchFreshLayoutAfterSiblingChange(fill, change);

    #region Deferred changes

    [Fact]
    public void ApplyState_ShouldLayOutNestedChild_WhenItSetsTwoValuesOnIt()
    {
        // Both values are deferred while the state applies, one after the other on the same element.
        Check(
            rows =>
            {
                ContainerRuntime middle = AddSizedToChildren(rows.Subject, "Middle", ChildrenLayout.TopToBottomStack);
                AddBox(middle, "Leaf", 20, 10);
                AddBox(middle, "Below", 20, 10);
            },
            rows =>
            {
                StateSave state = new();
                state.Variables.Add(new VariableSave { Name = "Leaf.Width", Value = 70f, SetsValue = true });
                state.Variables.Add(new VariableSave { Name = "Leaf.Height", Value = 35f, SetsValue = true });
                rows.Subject.ApplyState(state);
            });
    }

    [Fact]
    public void SuspendedChild_ShouldLayOut_WhenResumedAfterTwoChanges()
    {
        Check(
            rows =>
            {
                ContainerRuntime middle = AddSizedToChildren(rows.Subject, "Middle", ChildrenLayout.TopToBottomStack);
                AddBox(middle, "Leaf", 20, 10);
                AddBox(middle, "Below", 20, 10);
            },
            rows =>
            {
                GraphicalUiElement leaf = rows.Get("Leaf");
                leaf.SuspendLayout();
                leaf.Width = 70;
                leaf.Height = 35;
                leaf.ResumeLayout();
            });
    }

    [Fact]
    public void ChangeWhileRowHidden_ShouldApply_WhenRowShownAgain()
    {
        Check(
            ThreeBoxesInStack,
            rows =>
            {
                rows.Subject.Visible = false;
                rows.Get("B").Width = 90;
                rows.Get("B").Height = 40;
                rows.Subject.Visible = true;
            });
    }

    [Fact]
    public void ChangeWhileMiddleHidden_ShouldApply_WhenSiblingLaysOutInBetween()
    {
        // The stack is laid out while the change is still waiting on the hidden container.
        Check(
            rows =>
            {
                ContainerRuntime middle = AddSizedToChildren(rows.Subject, "Middle", ChildrenLayout.TopToBottomStack);
                AddBox(middle, "Leaf", 20, 10);
            },
            rows =>
            {
                GraphicalUiElement middle = rows.Get("Middle");
                middle.Visible = false;
                rows.Get("Leaf").Width = 50;
                rows.Sibling.Width = 120;
                rows.Get("Leaf").Width = 80;
                middle.Visible = true;
            });
    }

    #endregion

    #region Setters on the row's subtree

    [Fact]
    public void WidthUnitsChanged_ShouldResizeChild()
    {
        Check(ThreeBoxesInStack, rows =>
        {
            rows.Subject.ChildrenLayout = ChildrenLayout.TopToBottomStack;
            GraphicalUiElement a = rows.Get("A");
            a.WidthUnits = DimensionUnitType.PercentageOfOtherDimension;
            a.Width = 300;
        });
    }

    [Fact]
    public void ChildrenLayoutChanged_ShouldRestackChildren()
    {
        Check(ThreeBoxesInStack, rows => rows.Subject.ChildrenLayout = ChildrenLayout.TopToBottomStack);
    }

    [Fact]
    public void StackSpacingChanged_ShouldSpreadChildren()
    {
        Check(ThreeBoxesInStack, rows => rows.Subject.StackSpacing = 7);
    }

    [Fact]
    public void MaxWidthSet_ShouldClampRowSizedToChildren()
    {
        Check(ThreeBoxesInStack, rows => rows.Subject.MaxWidth = 60);
    }

    [Fact]
    public void MinHeightSet_ShouldGrowRowSizedToChildren()
    {
        Check(ThreeBoxesInStack, rows => rows.Subject.MinHeight = 45);
    }

    [Fact]
    public void OriginChanged_ShouldMoveChild()
    {
        Check(ThreeBoxesInStack, rows =>
        {
            GraphicalUiElement b = rows.Get("B");
            b.XOrigin = RenderingLibrary.Graphics.HorizontalAlignment.Center;
            b.YOrigin = RenderingLibrary.Graphics.VerticalAlignment.Bottom;
        });
    }

    [Fact]
    public void IgnoredByParentLayoutSet_ShouldTakeChildOutOfStack()
    {
        Check(ThreeBoxesInStack, rows => rows.Get("B").IgnoredByParentLayout = true);
    }

    [Fact]
    public void ChildHidden_ShouldCloseItsSlotInStack()
    {
        Check(ThreeBoxesInStack, rows => rows.Get("A").Visible = false);
    }

    [Fact]
    public void WrapsChildrenSet_ShouldWrapChildrenIntoLines()
    {
        Check(
            rows =>
            {
                ThreeBoxesInStack(rows);
                rows.Subject.WidthUnits = DimensionUnitType.Absolute;
                rows.Subject.Width = 80;
            },
            rows => rows.Subject.WrapsChildren = true);
    }

    [Fact]
    public void AutoGridCellCountChanged_ShouldMoveChildrenToNewCells()
    {
        Check(
            rows =>
            {
                ThreeBoxesInStack(rows);
                rows.Subject.ChildrenLayout = ChildrenLayout.AutoGridHorizontal;
                rows.Subject.AutoGridHorizontalCells = 3;
                rows.Subject.AutoGridVerticalCells = 1;
            },
            rows => rows.Subject.AutoGridHorizontalCells = 2);
    }

    [Fact]
    public void RatioSiblingResized_ShouldResizeRatioChild()
    {
        Check(
            rows =>
            {
                rows.Subject.WidthUnits = DimensionUnitType.Absolute;
                rows.Subject.Width = 200;
                rows.Subject.ChildrenLayout = ChildrenLayout.LeftToRightStack;
                AddBox(rows.Subject, "Fixed", 50, 10);
                ContainerRuntime ratio = AddBox(rows.Subject, "Ratio", 1, 10);
                ratio.WidthUnits = DimensionUnitType.Ratio;
                AddBox(ratio, "Inner", 10, 10).WidthUnits = DimensionUnitType.RelativeToParent;
            },
            rows => rows.Get("Fixed").Width = 120);
    }

    [Fact]
    public void TextChanged_ShouldResizeNestedRow()
    {
        Check(
            rows =>
            {
                ContainerRuntime middle = AddSizedToChildren(rows.Subject, "Middle", ChildrenLayout.LeftToRightStack);
                TextRuntime text = new() { Name = "Label" };
                text.WidthUnits = DimensionUnitType.RelativeToChildren;
                text.HeightUnits = DimensionUnitType.RelativeToChildren;
                text.Width = 0;
                text.Height = 0;
                text.Text = "Short";
                middle.AddChild(text);
                AddBox(middle, "After", 10, 10);
            },
            rows => ((TextRuntime)rows.Get("Label")).Text = "A much longer label");
    }

    [Fact]
    public void ChildReparentedToOtherRow_ShouldLeaveAndJoinStacks()
    {
        Check(
            rows =>
            {
                ThreeBoxesInStack(rows);
                rows.Sibling.ChildrenLayout = ChildrenLayout.LeftToRightStack;
                AddBox(rows.Sibling, "Resident", 10, 10);
            },
            rows => rows.Get("B").Parent = rows.Sibling);
    }

    #endregion

    #region The stack's own size changes

    [Fact]
    public void SiblingWidensStack_ShouldRewrapRowSizedToStack()
    {
        // The sibling row is the widest, so it sets the stack's width, and the row follows the stack.
        Check(
            rows =>
            {
                rows.Root.WidthUnits = DimensionUnitType.RelativeToChildren;
                rows.Root.Width = 0;
                rows.Subject.WidthUnits = DimensionUnitType.RelativeToParent;
                rows.Subject.Width = 0;
                rows.Subject.ChildrenLayout = ChildrenLayout.LeftToRightStack;
                rows.Subject.WrapsChildren = true;
                AddBox(rows.Subject, "A", 40, 10);
                AddBox(rows.Subject, "B", 40, 10);
                AddBox(rows.Subject, "C", 40, 10);
                AddBox(rows.Subject, "Percent", 10, 10).WidthUnits = DimensionUnitType.PercentageOfParent;
            },
            rows => rows.Sibling.Width = 150);
    }

    [Fact]
    public void SiblingGrowsStackHeight_ShouldResizeRatioRow()
    {
        Check(
            rows =>
            {
                rows.Root.ChildrenLayout = ChildrenLayout.LeftToRightStack;
                rows.Root.WidthUnits = DimensionUnitType.Absolute;
                rows.Root.Width = 300;
                rows.Subject.WidthUnits = DimensionUnitType.Ratio;
                rows.Subject.Width = 1;
                rows.Subject.HeightUnits = DimensionUnitType.RelativeToParent;
                rows.Subject.Height = 0;
                AddBox(rows.Subject, "Inner", 50, 50).WidthUnits = DimensionUnitType.PercentageOfParent;
            },
            rows => rows.Sibling.Width = 200);
    }

    #endregion
}
