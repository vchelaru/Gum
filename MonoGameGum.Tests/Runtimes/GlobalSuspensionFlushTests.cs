using System;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Wireframe;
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
}
