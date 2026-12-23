using System;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using MonoGameGum.TestsCommon;
using RenderingLibrary;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// GraphicalUiElement.RunWithAllLayoutSuspended and GumService.SuspendLayout/ResumeLayout run the layout
/// deferred on every element the change dirtied, not only under the flush root (#6736, #8872).
/// </summary>
public class GlobalSuspensionFlushTests : BaseTestClass
{
    private static ContainerRuntime CreateChildOf300WideParent()
    {
        ContainerRuntime parent = new();
        parent.WidthUnits = DimensionUnitType.Absolute;
        parent.Width = 300;
        ContainerRuntime child = new();
        child.WidthUnits = DimensionUnitType.Absolute;
        child.Width = 10;
        parent.Children!.Add(child);
        return child;
    }

    [Fact]
    public void ExceptionInChange_LaterChangeStillLaysOut()
    {
        ContainerRuntime child = CreateChildOf300WideParent();
        Should.Throw<InvalidOperationException>(() => GraphicalUiElement.RunWithAllLayoutSuspended(
            () => { child.Width = 50; throw new InvalidOperationException(); }, flushRoot: null));

        GraphicalUiElement.RunWithAllLayoutSuspended(() => child.Width = 80, flushRoot: null);

        GraphicalUiElement.IsAllLayoutSuspended.ShouldBeFalse();
        child.AbsoluteWidth.ShouldBe(80);
    }

    [Fact]
    public void CloneMadeDuringChange_LaterChangeLaysOutTheClone()
    {
        ContainerRuntime child = CreateChildOf300WideParent();
        GraphicalUiElement clone = null!;
        GraphicalUiElement.RunWithAllLayoutSuspended(() =>
        {
            child.Width = 50;
            clone = child.Clone();
        }, flushRoot: null);
        child.Parent!.Children!.Add(clone);
        clone.UpdateLayout();

        GraphicalUiElement.RunWithAllLayoutSuspended(() => clone.Width = 80, flushRoot: null);

        clone.AbsoluteWidth.ShouldBe(80);
    }

    [Fact]
    public void ParentlessElementOtherThanTheFlushRoot_LaysOut()
    {
        ContainerRuntime root = new();
        root.WidthUnits = DimensionUnitType.Absolute;
        root.Width = 10;

        GraphicalUiElement.RunWithAllLayoutSuspended(() => root.Width = 80, flushRoot: null);

        root.AbsoluteWidth.ShouldBe(80);
    }

    [Fact]
    public void GumServiceResumeLayout_LaysOutElementChangedWhileSuspended()
    {
        ContainerRuntime child = CreateChildOf300WideParent();

        Gum.GumService.Default.SuspendLayout();
        child.Width = 80;
        child.AbsoluteWidth.ShouldBe(10);
        Gum.GumService.Default.ResumeLayout();

        GraphicalUiElement.IsAllLayoutSuspended.ShouldBeFalse();
        child.AbsoluteWidth.ShouldBe(80);
    }

    [Fact]
    public void GumServiceResumeLayout_DoesNotLayOutUnchangedElements()
    {
        ContainerRuntime unchangedParent = new();
        unchangedParent.Children!.Add(new ContainerRuntime());
        unchangedParent.Children.Add(new ContainerRuntime());
        ContainerRuntime changed = new();
        changed.WidthUnits = DimensionUnitType.Absolute;
        changed.Width = 10;

        IGumService service = Gum.GumService.Default;
        service.SuspendLayout();
        changed.Width = 80;
        int countBeforeResume = GraphicalUiElement.UpdateLayoutCallCount;
        service.ResumeLayout();

        (GraphicalUiElement.UpdateLayoutCallCount - countBeforeResume).ShouldBe(1);
        changed.AbsoluteWidth.ShouldBe(80);
    }

    [Fact]
    public void GumServiceResumeLayout_UpdatesParentSizedByChildren()
    {
        ContainerRuntime parent = new();
        parent.WidthUnits = DimensionUnitType.RelativeToChildren;
        parent.Width = 0;
        ContainerRuntime child = new();
        child.WidthUnits = DimensionUnitType.Absolute;
        child.Width = 10;
        parent.Children!.Add(child);
        parent.AbsoluteWidth.ShouldBe(10);

        Gum.GumService.Default.SuspendLayout();
        child.Width = 120;
        Gum.GumService.Default.ResumeLayout();

        parent.AbsoluteWidth.ShouldBe(120);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GumServiceResumeLayout_RestacksAfterInsertMoveHideAndReparent(bool suspended)
    {
        static ContainerRuntime CreateStack(params float[] rowHeights)
        {
            ContainerRuntime stack = new();
            stack.ChildrenLayout = ChildrenLayout.TopToBottomStack;
            stack.StackSpacing = 2;
            stack.HeightUnits = DimensionUnitType.RelativeToChildren;
            stack.Height = 0;
            foreach (float rowHeight in rowHeights)
            {
                stack.AddChild(new ContainerRuntime { Height = rowHeight });
            }
            return stack;
        }
        ContainerRuntime stack = CreateStack(10, 20, 30);
        ContainerRuntime otherStack = CreateStack(8);
        GraphicalUiElement row10 = stack.Children[0];
        GraphicalUiElement row20 = stack.Children[1];
        GraphicalUiElement row30 = stack.Children[2];
        ContainerRuntime inserted = new() { Height = 5 };

        if (suspended)
        {
            Gum.GumService.Default.SuspendLayout();
        }
        stack.Children.Insert(0, inserted);
        stack.Children.Move(3, 1);
        row20.Visible = false;
        row30.Parent = null;
        row30.Parent = otherStack;
        if (suspended)
        {
            Gum.GumService.Default.ResumeLayout();
        }

        inserted.AbsoluteTop.ShouldBe(0);
        row10.AbsoluteTop.ShouldBe(7);
        stack.AbsoluteHeight.ShouldBe(17);
        row30.AbsoluteTop.ShouldBe(10);
        otherStack.AbsoluteHeight.ShouldBe(40);
    }

    [Fact]
    public void GumServicePair_InsideAnotherPair_LaysOutOnceAtOuterResume()
    {
        ContainerRuntime child = CreateChildOf300WideParent();
        Gum.GumService service = Gum.GumService.Default;
        int countBefore = GraphicalUiElement.UpdateLayoutCallCount;

        service.SuspendLayout();
        child.Width = 50;
        service.SuspendLayout();
        child.Height = 60;
        service.ResumeLayout();

        GraphicalUiElement.IsAllLayoutSuspended.ShouldBeTrue();
        child.Width = 80;
        child.AbsoluteWidth.ShouldBe(10);
        GraphicalUiElement.UpdateLayoutCallCount.ShouldBe(countBefore);

        service.ResumeLayout();

        GraphicalUiElement.IsAllLayoutSuspended.ShouldBeFalse();
        child.AbsoluteWidth.ShouldBe(80);
        child.AbsoluteHeight.ShouldBe(60);
    }

    [Fact]
    public void GumServicePair_InsideIsAllLayoutSuspended_LeavesFlagAndDeferredWorkToTheCaller()
    {
        ContainerRuntime child = CreateChildOf300WideParent();

        GraphicalUiElement.IsAllLayoutSuspended = true;
        Gum.GumService.Default.SuspendLayout();
        child.Width = 80;
        Gum.GumService.Default.ResumeLayout();

        GraphicalUiElement.IsAllLayoutSuspended.ShouldBeTrue();
        child.AbsoluteWidth.ShouldBe(10);

        GraphicalUiElement.IsAllLayoutSuspended = false;
        child.Parent!.UpdateLayout();
        child.AbsoluteWidth.ShouldBe(80);
    }

    // A nesting count would stay one too high here and leave layout off for good.
    [Fact]
    public void GumServicePair_AfterMissedResumeAndFlagClearedDirectly_StillEndsSuspension()
    {
        ContainerRuntime child = CreateChildOf300WideParent();
        Gum.GumService service = Gum.GumService.Default;
        service.SuspendLayout();
        GraphicalUiElement.IsAllLayoutSuspended = false;

        service.SuspendLayout();
        child.Width = 80;
        service.ResumeLayout();

        GraphicalUiElement.IsAllLayoutSuspended.ShouldBeFalse();
        child.AbsoluteWidth.ShouldBe(80);
    }

    // GumSKElement.ForceGumLayout clears the flag, lays out, and puts it back.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BatchWhileFlagIsTemporarilyCleared_OuterResumeStillLaysOut(bool innerThrows)
    {
        ContainerRuntime changedBefore = CreateChildOf300WideParent();
        ContainerRuntime changedInside = CreateChildOf300WideParent();
        ContainerRuntime changedAfter = CreateChildOf300WideParent();

        Gum.GumService.Default.SuspendLayout();
        changedBefore.Width = 60;
        GraphicalUiElement.IsAllLayoutSuspended = false;
        if (innerThrows)
        {
            Should.Throw<InvalidOperationException>(() => GraphicalUiElement.RunWithAllLayoutSuspended(
                () => { changedInside.Width = 70; throw new InvalidOperationException(); }, flushRoot: null));
        }
        else
        {
            GraphicalUiElement.RunWithAllLayoutSuspended(() => changedInside.Width = 70, flushRoot: null);
            changedInside.AbsoluteWidth.ShouldBe(70);
        }
        GraphicalUiElement.IsAllLayoutSuspended = true;
        changedAfter.Width = 80;
        Gum.GumService.Default.ResumeLayout();

        GraphicalUiElement.IsAllLayoutSuspended.ShouldBeFalse();
        changedBefore.AbsoluteWidth.ShouldBe(60);
        changedInside.AbsoluteWidth.ShouldBe(70);
        changedAfter.AbsoluteWidth.ShouldBe(80);
    }

    [Fact]
    public void GumServicePair_WhileFlagIsTemporarilyCleared_OuterResumeStillLaysOut()
    {
        ContainerRuntime changedBefore = CreateChildOf300WideParent();
        ContainerRuntime changedInside = CreateChildOf300WideParent();
        ContainerRuntime changedAfter = CreateChildOf300WideParent();
        Gum.GumService service = Gum.GumService.Default;

        service.SuspendLayout();
        changedBefore.Width = 60;
        bool saved = GraphicalUiElement.IsAllLayoutSuspended;
        GraphicalUiElement.IsAllLayoutSuspended = false;
        service.SuspendLayout();
        changedInside.Width = 70;
        service.ResumeLayout();
        GraphicalUiElement.IsAllLayoutSuspended.ShouldBeFalse();
        changedInside.AbsoluteWidth.ShouldBe(70);
        GraphicalUiElement.IsAllLayoutSuspended = saved;
        changedBefore.Width = 65;
        changedAfter.Width = 80;
        changedAfter.AbsoluteWidth.ShouldBe(10);
        service.ResumeLayout();

        GraphicalUiElement.IsAllLayoutSuspended.ShouldBeFalse();
        changedBefore.AbsoluteWidth.ShouldBe(65);
        changedAfter.AbsoluteWidth.ShouldBe(80);
    }

    [Fact]
    public void GumServicePair_MissedInnerResume_LayoutStaysOffUntilFlagIsCleared()
    {
        ContainerRuntime child = CreateChildOf300WideParent();
        Gum.GumService service = Gum.GumService.Default;

        service.SuspendLayout();
        service.SuspendLayout();
        service.ResumeLayout();

        GraphicalUiElement.IsAllLayoutSuspended.ShouldBeTrue();
        service.SuspendLayout();
        child.Width = 50;
        service.ResumeLayout();
        GraphicalUiElement.IsAllLayoutSuspended.ShouldBeTrue();
        child.AbsoluteWidth.ShouldBe(10);

        GraphicalUiElement.IsAllLayoutSuspended = false;
        child.Width = 80;
        child.AbsoluteWidth.ShouldBe(80);

        // Later pairs work again.
        service.SuspendLayout();
        child.Width = 90;
        child.AbsoluteWidth.ShouldBe(80);
        service.ResumeLayout();
        child.AbsoluteWidth.ShouldBe(90);
    }

    [Fact]
    public void GumServiceUpdate_AfterMissedResumeAndFlagClearedDirectly_LaysOutDeferredWorkAndReleasesLaterElements()
    {
        ContainerRuntime child = CreateChildOf300WideParent();
        Gum.GumService service = Gum.GumService.Default;
        service.SuspendLayout();
        child.Width = 80;
        GraphicalUiElement.IsAllLayoutSuspended = false;

        // A later pair must not put the missed one back to recording for good.
        service.SuspendLayout();
        service.ResumeLayout();
        WeakReference beforeUpdate = ChangeUnderTheFlagAndDrop();
        service.Update(new Microsoft.Xna.Framework.GameTime());
        WeakReference afterUpdate = ChangeUnderTheFlagAndDrop();
        for (int i = 0; i < 3; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        child.AbsoluteWidth.ShouldBe(80);
        beforeUpdate.IsAlive.ShouldBeFalse();
        afterUpdate.IsAlive.ShouldBeFalse();
    }

    [Fact]
    public void GumServiceUpdate_AfterMissedResumeWithNoLaterPair_LaysOutDeferredWork()
    {
        ContainerRuntime child = CreateChildOf300WideParent();
        Gum.GumService.Default.SuspendLayout();
        child.Width = 80;
        GraphicalUiElement.IsAllLayoutSuspended = false;
        child.AbsoluteWidth.ShouldBe(10);

        Gum.GumService.Default.Update(new Microsoft.Xna.Framework.GameTime());

        child.AbsoluteWidth.ShouldBe(80);
    }

    [Fact]
    public void GumServiceUpdate_SeveralTimesWhileSuspended_LeavesDeferredWorkToResume()
    {
        ContainerRuntime child = CreateChildOf300WideParent();
        Gum.GumService service = Gum.GumService.Default;
        service.SuspendLayout();
        service.SuspendLayout();
        child.Width = 80;

        for (int i = 0; i < 3; i++)
        {
            service.Update(new Microsoft.Xna.Framework.GameTime());
            GraphicalUiElement.IsAllLayoutSuspended.ShouldBeTrue();
            child.AbsoluteWidth.ShouldBe(10);
        }

        service.ResumeLayout();
        child.AbsoluteWidth.ShouldBe(10);
        service.ResumeLayout();
        child.AbsoluteWidth.ShouldBe(80);
    }

    [Fact]
    public void EndAbandonedLayoutSuspension_NothingRecording_DoesNoWork()
    {
        Gum.GumService.Default.SuspendLayout();
        Gum.GumService.Default.ResumeLayout();
        GraphicalUiElement.EndAbandonedLayoutSuspension();
        int flushesBefore = GraphicalUiElement.DeferredLayoutFlushCount;

        AllocationResult result = AllocationMeasurer.Measure(GraphicalUiElement.EndAbandonedLayoutSuspension);

        result.TotalBytes.ShouldBe(0);
        GraphicalUiElement.DeferredLayoutFlushCount.ShouldBe(flushesBefore);
    }

    // Sets the flag directly around a change, as the Forms controls do.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference ChangeUnderTheFlagAndDrop()
    {
        ContainerRuntime dropped = new();
        GraphicalUiElement.IsAllLayoutSuspended = true;
        dropped.Width = 50;
        GraphicalUiElement.IsAllLayoutSuspended = false;
        return new WeakReference(dropped);
    }

    [Fact]
    public void GumServiceResumeLayout_WithoutSuspendLayout_ClearsFlag()
    {
        GraphicalUiElement.IsAllLayoutSuspended = true;

        Gum.GumService.Default.ResumeLayout();

        GraphicalUiElement.IsAllLayoutSuspended.ShouldBeFalse();
    }
}
