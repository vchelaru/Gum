using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using MonoGameGum.TestsCommon;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Performance;

/// <summary>
/// The work counters are the deterministic numbers the layout benchmarks report and the performance tests gate on.
/// Each test pins that one counter moves for the work it names, and stays put for the case that does none of it.
/// </summary>
public class WorkCountersTests : BaseTestClass
{
    private static ContainerRuntime Box(float width, float height)
    {
        ContainerRuntime box = new();
        box.WidthUnits = DimensionUnitType.Absolute;
        box.HeightUnits = DimensionUnitType.Absolute;
        box.Width = width;
        box.Height = height;
        return box;
    }

    private static ContainerRuntime StackOfWidths(params float[] widths)
    {
        ContainerRuntime stack = Box(400, 400);
        stack.ChildrenLayout = ChildrenLayout.TopToBottomStack;
        foreach (float width in widths)
        {
            stack.AddChild(Box(width, 10));
        }
        return stack;
    }

    [Fact]
    public void Measure_LayingOutAscendingWidths_ScansOnlyTheFirstChild()
    {
        ContainerRuntime stack = StackOfWidths(10, 20, 30, 40);

        WorkCounters work = WorkCounters.Measure(() => stack.UpdateLayout());

        work.UpdateLayoutCalls.ShouldBeGreaterThan(0);
        // The column's stored max is left over from the layout AddChild ran, so the first child rescans itself.
        work.RowColumnSiblingScans.ShouldBe(1);
    }

    [Fact]
    public void Measure_LayingOutDescendingWidths_ScansEarlierSiblings()
    {
        ContainerRuntime stack = StackOfWidths(40, 30, 20, 10);

        WorkCounters work = WorkCounters.Measure(() => stack.UpdateLayout());

        // Each child narrower than the column so far rescans the siblings up to itself: 2 + 3 + 4.
        work.RowColumnSiblingScans.ShouldBe(9);
    }

    [Fact]
    public void Measure_RatioChildren_CountsTheSiblingsTheyVisit()
    {
        ContainerRuntime parent = Box(300, 100);
        parent.ChildrenLayout = ChildrenLayout.LeftToRightStack;
        for (int i = 0; i < 3; i++)
        {
            ContainerRuntime child = new();
            child.WidthUnits = DimensionUnitType.Ratio;
            child.Width = 1;
            child.HeightUnits = DimensionUnitType.Absolute;
            child.Height = 10;
            parent.AddChild(child);
        }

        WorkCounters work = WorkCounters.Measure(() => parent.UpdateLayout());

        work.RatioSiblingVisits.ShouldBeGreaterThanOrEqualTo(9);
        work.RowColumnSiblingScans.ShouldBe(0);
    }

    [Fact]
    public void Measure_ChangingText_CountsAWrapPass()
    {
        TextRuntime text = new();
        text.Text = "one";

        WorkCounters work = WorkCounters.Measure(() => text.Text = "two");

        work.WrapPasses.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void Measure_AssigningABakedFont_CountsAFontFileProbe()
    {
        TextRuntime text = new();

        WorkCounters work = WorkCounters.Measure(() => text.FontSize = 19);

        work.FontFileProbes.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void Measure_RunWithAllLayoutSuspended_CountsTheDeferralAndOneFlush()
    {
        ContainerRuntime parent = Box(100, 100);
        ContainerRuntime child = Box(10, 10);
        parent.AddChild(child);
        parent.UpdateLayout();

        WorkCounters work = WorkCounters.Measure(() =>
            GraphicalUiElement.RunWithAllLayoutSuspended(() => child.Width = 20, flushRoot: null));

        work.DeferredLayoutsRecorded.ShouldBeGreaterThan(0);
        work.DeferredLayoutFlushes.ShouldBe(1);
    }

    [Fact]
    public void Measure_ResumeLayout_CountsTheResumedRaiseEvenWithoutASubscriber()
    {
        ContainerRuntime box = Box(10, 10);
        box.SuspendLayout();
        box.Width = 20;

        WorkCounters work = WorkCounters.Measure(() => box.ResumeLayout());

        work.LayoutResumedRaises.ShouldBe(1);
    }
}
