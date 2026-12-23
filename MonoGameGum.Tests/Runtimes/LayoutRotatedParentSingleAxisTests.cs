using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.Collections.Generic;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// Setting one of X, Y, Width or Height in a rotated tree leaves every element where a full layout puts it.
/// A rotation mixes the axes, so a layout asked for one axis still has to place both.
/// </summary>
public class LayoutRotatedParentSingleAxisTests : BaseTestClass
{
    public enum Property
    {
        X,
        Y,
        Width,
        Height,
    }

    public enum Scenario
    {
        Plain,
        OffAxisAngle,
        RotatedGrandparent,
        RotatedChild,
        CenterOrigin,
        RightBottomOrigin,
        PercentUnits,
        FlippedParent,
        StackingParent,
        ContentSizedParent,
        WholePixels,
    }

    class Tree
    {
        public ContainerRuntime Grandparent = new();
        public ContainerRuntime Parent = new();
        public ContainerRuntime Sibling = new();
        public ContainerRuntime Child = new();
        public ContainerRuntime Inner = new();

        public Tree()
        {
            Place(Grandparent, 10, 20, 400, 300);
            Place(Parent, 40, 300, 200, 100);
            Place(Sibling, 5, 6, 30, 20);
            Place(Child, 80, 20, 50, 30);
            Place(Inner, 7, 9, 10, 10);
            Inner.XUnits = GeneralUnitType.PixelsFromMiddle;
            Inner.YUnits = GeneralUnitType.PixelsFromLarge;
            Grandparent.AddChild(Parent);
            Parent.AddChild(Sibling);
            Parent.AddChild(Child);
            Child.AddChild(Inner);
        }

        static void Place(ContainerRuntime element, float x, float y, float width, float height)
        {
            element.X = x;
            element.Y = y;
            element.Width = width;
            element.Height = height;
            element.WidthUnits = DimensionUnitType.Absolute;
            element.HeightUnits = DimensionUnitType.Absolute;
        }

        public float[] Snapshot()
        {
            List<float> values = new();
            foreach (ContainerRuntime element in new[] { Grandparent, Parent, Sibling, Child, Inner })
            {
                values.Add(element.AbsoluteX);
                values.Add(element.AbsoluteY);
                values.Add(element.AbsoluteWidth);
                values.Add(element.AbsoluteHeight);
            }
            return values.ToArray();
        }
    }

    static Tree BuildTree(Scenario scenario)
    {
        Tree tree = new();
        tree.Parent.Rotation = 90;
        switch (scenario)
        {
            case Scenario.OffAxisAngle:
                tree.Parent.Rotation = 33;
                break;
            case Scenario.RotatedGrandparent:
                tree.Parent.Rotation = 0;
                tree.Grandparent.Rotation = 33;
                break;
            case Scenario.RotatedChild:
                tree.Parent.Rotation = 0;
                tree.Child.Rotation = 33;
                tree.Child.XOrigin = HorizontalAlignment.Center;
                tree.Child.YOrigin = VerticalAlignment.Bottom;
                break;
            case Scenario.CenterOrigin:
                tree.Child.XOrigin = HorizontalAlignment.Center;
                tree.Child.YOrigin = VerticalAlignment.Center;
                break;
            case Scenario.RightBottomOrigin:
                tree.Child.XOrigin = HorizontalAlignment.Right;
                tree.Child.YOrigin = VerticalAlignment.Bottom;
                tree.Child.XUnits = GeneralUnitType.PixelsFromLarge;
                tree.Child.YUnits = GeneralUnitType.PixelsFromLarge;
                break;
            case Scenario.PercentUnits:
                tree.Child.XUnits = GeneralUnitType.Percentage;
                tree.Child.YUnits = GeneralUnitType.Percentage;
                tree.Child.WidthUnits = DimensionUnitType.PercentageOfParent;
                tree.Child.HeightUnits = DimensionUnitType.PercentageOfParent;
                break;
            case Scenario.FlippedParent:
                tree.Parent.FlipHorizontal = true;
                break;
            case Scenario.StackingParent:
                tree.Parent.ChildrenLayout = ChildrenLayout.TopToBottomStack;
                break;
            case Scenario.ContentSizedParent:
                tree.Parent.WidthUnits = DimensionUnitType.RelativeToChildren;
                tree.Parent.HeightUnits = DimensionUnitType.RelativeToChildren;
                break;
            case Scenario.WholePixels:
                tree.Parent.Rotation = 33;
                tree.Grandparent.SnapLayoutToWholePixels = true;
                break;
        }
        tree.Grandparent.UpdateLayout();
        return tree;
    }

    static void Set(GraphicalUiElement element, Property property, float value)
    {
        switch (property)
        {
            case Property.X:
                element.X = value;
                break;
            case Property.Y:
                element.Y = value;
                break;
            case Property.Width:
                element.Width = value;
                break;
            case Property.Height:
                element.Height = value;
                break;
        }
    }

    static void ShouldMatchFullLayout(Tree tree, string description)
    {
        float[] actual = tree.Snapshot();
        tree.Grandparent.UpdateLayout();
        float[] expected = tree.Snapshot();
        for (int i = 0; i < expected.Length; i++)
        {
            actual[i].ShouldBe(expected[i], tolerance: 0.01f, $"value {i} of {description}");
        }
    }

    public static TheoryData<Scenario, Property> AllScenarios()
    {
        TheoryData<Scenario, Property> data = new();
        foreach (Scenario scenario in Enum.GetValues<Scenario>())
        {
            foreach (Property property in Enum.GetValues<Property>())
            {
                data.Add(scenario, property);
            }
        }
        return data;
    }

    [Theory]
    [InlineData(Property.Width)]
    [InlineData(Property.Height)]
    public void SetSize_ShouldNotMoveChild_IfParentRotated(Property property)
    {
        ContainerRuntime parent = new();
        parent.X = 40;
        parent.Y = 300;
        parent.Rotation = 90;
        ContainerRuntime child = new();
        child.X = 80;
        child.Y = 20;
        parent.AddChild(child);
        child.AbsoluteX.ShouldBe(60, tolerance: 0.01f);
        child.AbsoluteY.ShouldBe(220, tolerance: 0.01f);

        Set(child, property, 75);

        child.AbsoluteX.ShouldBe(60, tolerance: 0.01f);
        child.AbsoluteY.ShouldBe(220, tolerance: 0.01f);
    }

    [Theory]
    [MemberData(nameof(AllScenarios))]
    public void SetOneProperty_ShouldMatchFullLayout(Scenario scenario, Property property)
    {
        Tree tree = BuildTree(scenario);

        Set(tree.Child, property, 63);

        ShouldMatchFullLayout(tree, $"{scenario} {property}");
    }

    [Theory]
    [MemberData(nameof(AllScenarios))]
    public void SetOneProperty_ShouldMatchFullLayout_IfSuspendedAndResumed(Scenario scenario, Property property)
    {
        Tree tree = BuildTree(scenario);

        tree.Child.SuspendLayout();
        Set(tree.Child, property, 63);
        tree.Child.ResumeLayout();

        ShouldMatchFullLayout(tree, $"suspended {scenario} {property}");
    }

    [Theory]
    [InlineData(XOrY.X)]
    [InlineData(XOrY.Y)]
    public void UpdateLayout_ShouldPlaceBothAxes_IfElementRotatedAndOneAxisRequested(XOrY axis)
    {
        Tree tree = BuildTree(Scenario.RotatedChild);
        tree.Child.SuspendLayout();
        Set(tree.Child, axis == XOrY.X ? Property.Width : Property.Height, 63);
        tree.Child.ResumeLayout();
        float[] expected = tree.Snapshot();

        tree = BuildTree(Scenario.RotatedChild);
        GraphicalUiElement.IsAllLayoutSuspended = true;
        try
        {
            Set(tree.Child, axis == XOrY.X ? Property.Width : Property.Height, 63);
        }
        finally
        {
            GraphicalUiElement.IsAllLayoutSuspended = false;
        }
        tree.Child.UpdateLayout(updateParent: false, childrenUpdateDepth: 10, xOrY: axis);

        tree.Snapshot().ShouldBe(expected);
    }

    [Fact]
    public void SetOneProperty_ShouldMatchFullLayout_InRandomTrees()
    {
        Random random = new(4817);
        Property[] properties = Enum.GetValues<Property>();
        GeneralUnitType[] positionUnits =
        {
            GeneralUnitType.PixelsFromSmall, GeneralUnitType.PixelsFromMiddle,
            GeneralUnitType.PixelsFromLarge, GeneralUnitType.Percentage,
        };
        DimensionUnitType[] sizeUnits =
        {
            DimensionUnitType.Absolute, DimensionUnitType.PercentageOfParent, DimensionUnitType.RelativeToParent,
        };
        float[] rotations = { 0, 90, 180, 270, 33, -57 };

        for (int i = 0; i < 300; i++)
        {
            Tree tree = new();
            ContainerRuntime[] elements = { tree.Grandparent, tree.Parent, tree.Sibling, tree.Child, tree.Inner };
            foreach (ContainerRuntime element in elements)
            {
                element.Rotation = rotations[random.Next(rotations.Length)];
                element.FlipHorizontal = random.Next(4) == 0;
                element.XUnits = positionUnits[random.Next(positionUnits.Length)];
                element.YUnits = positionUnits[random.Next(positionUnits.Length)];
                element.XOrigin = (HorizontalAlignment)random.Next(3);
                element.YOrigin = (VerticalAlignment)random.Next(3);
                if (element != tree.Grandparent)
                {
                    element.WidthUnits = sizeUnits[random.Next(sizeUnits.Length)];
                    element.HeightUnits = sizeUnits[random.Next(sizeUnits.Length)];
                }
            }
            tree.Grandparent.UpdateLayout();

            for (int change = 0; change < 3; change++)
            {
                int elementIndex = random.Next(elements.Length);
                Property property = properties[random.Next(properties.Length)];

                Set(elements[elementIndex], property, random.Next(1, 120));

                ShouldMatchFullLayout(tree, $"case {i}, change {change}: {property} of element {elementIndex}");
            }
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    public void SetSize_ShouldLayOutOnlyTheChildAndItsContent(float parentRotation)
    {
        Tree tree = BuildTree(Scenario.Plain);
        tree.Parent.Rotation = parentRotation;
        int callsBefore = GraphicalUiElement.UpdateLayoutCallCount;

        tree.Child.Width = 63;
        tree.Child.Height = 64;

        // The child and the element inside it, once per property.
        (GraphicalUiElement.UpdateLayoutCallCount - callsBefore).ShouldBe(4);
    }

    [Theory]
    [InlineData(Property.Width)]
    [InlineData(Property.Height)]
    public void SetSize_ShouldNotRaisePositionChanged_IfParentRotated(Property property)
    {
        Tree tree = BuildTree(Scenario.Plain);
        int raisedCount = 0;
        tree.Child.PositionChanged += (_, _) => raisedCount++;

        Set(tree.Child, property, 63);

        raisedCount.ShouldBe(0);
    }
}
