using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using Shouldly;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// Whether a parent has a Ratio-sized child is cached on its Children collection (#8616). A size set on one child
/// of a large Regular parent no longer walks the siblings, and every way of adding, removing or reparenting a child,
/// or switching its units to or from Ratio, gives the layout a full layout gives.
/// </summary>
public class RatioChildCacheTests : BaseTestClass
{
    public enum AddPath
    {
        ChildrenAdd,
        ChildrenInsert,
        ChildrenReplace,
        ParentSetter,
        RenderableParentSetter,
        RenderableChildrenAdd,
        InsertWithoutNotification,
        ReparentFromOtherParent,
        WidthUnitsToRatio,
        HeightUnitsToRatio,
    }

    public enum RemovePath
    {
        ChildrenRemove,
        ChildrenRemoveAt,
        ChildrenReplace,
        ParentSetToNull,
        ReparentToOtherParent,
        RenderableChildrenRemove,
        UnitsFromRatio,
    }

    private static ContainerRuntime MakeAbsolute(float width, float height)
    {
        ContainerRuntime element = new();
        element.WidthUnits = DimensionUnitType.Absolute;
        element.Width = width;
        element.HeightUnits = DimensionUnitType.Absolute;
        element.Height = height;
        return element;
    }

    private static ContainerRuntime MakeRatio()
    {
        ContainerRuntime element = new();
        element.WidthUnits = DimensionUnitType.Ratio;
        element.Width = 1;
        element.HeightUnits = DimensionUnitType.Ratio;
        element.Height = 1;
        return element;
    }

    private static ContainerRuntime MakeRoot(int absoluteChildCount, out List<ContainerRuntime> children)
    {
        ContainerRuntime root = MakeAbsolute(400, 300);
        children = new();
        for (int i = 0; i < absoluteChildCount; i++)
        {
            ContainerRuntime child = MakeAbsolute(20 + i, 10 + i);
            root.Children.Add(child);
            children.Add(child);
        }
        root.UpdateLayout();
        return root;
    }

    private static List<(float, float, float, float)> Snapshot(GraphicalUiElement root) =>
        new[] { root }.Concat(root.Children)
            .Select(e => (e.AbsoluteLeft, e.AbsoluteTop, e.GetAbsoluteWidth(), e.GetAbsoluteHeight()))
            .ToList();

    private static void ShouldMatchFullLayout(GraphicalUiElement root)
    {
        var afterChange = Snapshot(root);
        root.UpdateLayout();
        afterChange.ShouldBe(Snapshot(root));
    }

    [Fact]
    public void ResizeChildOfLargeRegularParent_DoesNotWalkSiblings()
    {
        ContainerRuntime root = MakeRoot(150, out var children);
        ContainerRuntime changed = children[75];
        changed.Width = 1;
        int scansBefore = GraphicalUiElement.ParentRatioSiblingScanCount;

        changed.Width = 77;
        changed.Height = 33;

        (GraphicalUiElement.ParentRatioSiblingScanCount - scansBefore).ShouldBe(0);
    }

    [Theory]
    [InlineData(AddPath.ChildrenAdd)]
    [InlineData(AddPath.ChildrenInsert)]
    [InlineData(AddPath.ChildrenReplace)]
    [InlineData(AddPath.ParentSetter)]
    [InlineData(AddPath.RenderableParentSetter)]
    [InlineData(AddPath.RenderableChildrenAdd)]
    [InlineData(AddPath.InsertWithoutNotification)]
    [InlineData(AddPath.ReparentFromOtherParent)]
    [InlineData(AddPath.WidthUnitsToRatio)]
    [InlineData(AddPath.HeightUnitsToRatio)]
    public void RatioChildAdded_SiblingResize_MatchesFullLayout(AddPath path)
    {
        ContainerRuntime root = MakeRoot(5, out var children);
        ContainerRuntime resized = children[0];
        // Made before the cache is filled: setting Ratio units on any element drops every cached answer.
        ContainerRuntime ratio = MakeRatio();
        ContainerRuntime other = MakeAbsolute(200, 200);
        if (path == AddPath.ReparentFromOtherParent)
        {
            other.Children.Add(ratio);
            other.UpdateLayout();
        }
        // Caches "no Ratio child" before the Ratio child arrives.
        resized.Width = 60;

        switch (path)
        {
            case AddPath.ChildrenAdd:
                root.Children.Add(ratio);
                break;
            case AddPath.ChildrenInsert:
                root.Children.Insert(1, ratio);
                break;
            case AddPath.ChildrenReplace:
                root.Children[4] = ratio;
                break;
            case AddPath.ParentSetter:
                ratio.Parent = root;
                break;
            case AddPath.RenderableParentSetter:
                ((IRenderableIpso)ratio).Parent = root;
                break;
            case AddPath.RenderableChildrenAdd:
                ((IRenderableIpso)root.RenderableComponent).Children.Add(ratio);
                break;
            case AddPath.InsertWithoutNotification:
                ((ObservableCollectionNoReset<GraphicalUiElement>)root.Children).InsertWithoutNotification(1, ratio);
                break;
            case AddPath.ReparentFromOtherParent:
                ratio.Parent = root;
                break;
            case AddPath.WidthUnitsToRatio:
                ratio = children[2];
                ratio.Width = 1;
                ratio.WidthUnits = DimensionUnitType.Ratio;
                break;
            case AddPath.HeightUnitsToRatio:
                ratio = children[2];
                ratio.Height = 1;
                ratio.HeightUnits = DimensionUnitType.Ratio;
                break;
        }
        root.Children.ShouldContain(ratio);

        resized.Width = 120;
        resized.Height = 90;

        ShouldMatchFullLayout(root);
    }

    [Theory]
    [InlineData(RemovePath.ChildrenRemove)]
    [InlineData(RemovePath.ChildrenRemoveAt)]
    [InlineData(RemovePath.ChildrenReplace)]
    [InlineData(RemovePath.ParentSetToNull)]
    [InlineData(RemovePath.ReparentToOtherParent)]
    [InlineData(RemovePath.RenderableChildrenRemove)]
    [InlineData(RemovePath.UnitsFromRatio)]
    public void RatioChildRemoved_SiblingResize_LaysOutAsParentWithoutRatioChild(RemovePath path)
    {
        ContainerRuntime root = MakeRoot(5, out var children);
        ContainerRuntime ratio = MakeRatio();
        root.Children.Add(ratio);
        ContainerRuntime resized = children[0];
        // Caches "has a Ratio child" before it goes.
        resized.Width = 60;

        switch (path)
        {
            case RemovePath.ChildrenRemove:
                root.Children.Remove(ratio);
                break;
            case RemovePath.ChildrenRemoveAt:
                root.Children.RemoveAt(root.Children.IndexOf(ratio));
                break;
            case RemovePath.ChildrenReplace:
                ContainerRuntime replacement = MakeAbsolute(25, 15);
                root.Children[root.Children.IndexOf(ratio)] = replacement;
                break;
            case RemovePath.ParentSetToNull:
                ratio.Parent = null;
                break;
            case RemovePath.ReparentToOtherParent:
                ratio.Parent = MakeAbsolute(200, 200);
                break;
            case RemovePath.RenderableChildrenRemove:
                ((IRenderableIpso)root.RenderableComponent).Children.Remove(ratio);
                break;
            case RemovePath.UnitsFromRatio:
                ratio.WidthUnits = DimensionUnitType.Absolute;
                ratio.HeightUnits = DimensionUnitType.Absolute;
                break;
        }
        root.Children.Any(c => c.WidthUnits == DimensionUnitType.Ratio || c.HeightUnits == DimensionUnitType.Ratio)
            .ShouldBeFalse();
        // A parent that never had a Ratio child does not lay out its other children for a sibling's resize.
        resized.Width = 61;
        int layoutsBefore = GraphicalUiElement.UpdateLayoutCallCount;

        resized.Width = 120;

        (GraphicalUiElement.UpdateLayoutCallCount - layoutsBefore).ShouldBe(1);
        ShouldMatchFullLayout(root);
    }

    // An item inserted without notification gets no Parent and no layout, so no layout result shows a stale answer;
    // the walk on the next resize does.
    [Fact]
    public void InsertWithoutNotification_NextResizeChecksChildrenAgain()
    {
        ContainerRuntime root = MakeRoot(5, out var children);
        ContainerRuntime ratio = MakeRatio();
        children[0].Width = 60;
        ((ObservableCollectionNoReset<GraphicalUiElement>)root.Children).InsertWithoutNotification(1, ratio);
        int scansBefore = GraphicalUiElement.ParentRatioSiblingScanCount;

        children[0].Width = 120;

        (GraphicalUiElement.ParentRatioSiblingScanCount - scansBefore).ShouldBe(1);
    }

    // Each child removed by Clear tells the parent, which lays itself out again only if a Ratio child is left.
    [Fact]
    public void ClearParentWithRatioChild_LaysOutAsParentWithoutRatioChild()
    {
        ContainerRuntime control = MakeRoot(6, out var controlChildren);
        controlChildren[0].Width = 60;
        int controlBefore = GraphicalUiElement.UpdateLayoutCallCount;
        control.Children.Clear();
        int controlLayouts = GraphicalUiElement.UpdateLayoutCallCount - controlBefore;

        ContainerRuntime root = MakeRoot(5, out var children);
        root.Children.Add(MakeRatio());
        // Caches "has a Ratio child" before the clear.
        children[0].Width = 60;
        int layoutsBefore = GraphicalUiElement.UpdateLayoutCallCount;

        root.Children.Clear();

        (GraphicalUiElement.UpdateLayoutCallCount - layoutsBefore).ShouldBe(controlLayouts);
    }
}
