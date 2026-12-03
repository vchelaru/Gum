using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using MonoGameGum.TestsCommon;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Performance;

/// <summary>
/// Whole-pixel layout (<see cref="Gum.Wireframe.GraphicalUiElement.SnapLayoutToWholePixels"/>) must not allocate,
/// neither while laying out a snapped tree nor when the setting is changed and pushed down the subtree.
/// </summary>
public class SnapLayoutAllocationTests : BaseTestClass
{
    private static ContainerRuntime BuildSnappedStack()
    {
        ContainerRuntime stack = new()
        {
            Width = 101, Height = 0, HeightUnits = DimensionUnitType.RelativeToChildren,
            ChildrenLayout = ChildrenLayout.LeftToRightStack, SnapLayoutToWholePixels = true
        };
        for (int i = 0; i < 6; i++)
        {
            ContainerRuntime item = new()
            {
                Width = i % 2 == 0 ? 1 : 100 / 7f,
                WidthUnits = i % 2 == 0 ? DimensionUnitType.Ratio : DimensionUnitType.PercentageOfParent,
                Height = 10.5f
            };
            item.AddChild(new ContainerRuntime { Width = 0, WidthUnits = DimensionUnitType.RelativeToParent, Height = 3.3f });
            stack.AddChild(item);
        }
        stack.UpdateLayout();
        return stack;
    }

    [Fact]
    public void UpdateLayout_SnappedStack_IsZeroAllocation()
    {
        ContainerRuntime stack = BuildSnappedStack();

        AllocationResult result = AllocationMeasurer.Measure(
            () => stack.UpdateLayout(),
            warmupIterations: 50,
            measuredIterations: 200);

        result.TotalBytes.ShouldBe(0);
    }

    [Fact]
    public void SettingTheSnap_OnARootWithChildren_IsZeroAllocation()
    {
        ContainerRuntime stack = BuildSnappedStack();
        bool? snap = true;

        AllocationResult result = AllocationMeasurer.Measure(
            () =>
            {
                snap = snap == true ? null : true;
                stack.SnapLayoutToWholePixels = snap;
            },
            warmupIterations: 50,
            measuredIterations: 200);

        stack.Children[0].EffectiveSnapLayoutToWholePixels.ShouldBe(snap == true);
        result.TotalBytes.ShouldBe(0);
    }
}
