using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using Shouldly;
using System;
using System.Collections.Generic;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// A size change on an element whose layout is skipped (suspended, or hidden under a hidden parent) does not scan
/// its siblings for Ratio sizes, and the layout that runs once it resumes or is shown is the one it would have had
/// without the deferral (#8616).
/// </summary>
public class SuspendedSizeChangeSiblingScanTests : BaseTestClass
{
    public enum Deferral
    {
        SuspendedElement,
        RecursivelySuspendedParent,
        AllLayoutSuspended,
        HiddenUnderHiddenParent,
        HiddenUnderVisibleParent,
    }

    public enum ParentKind
    {
        Regular,
        TopToBottomStack,
        SizedToChildren,
    }

    private sealed class Scene
    {
        public ContainerRuntime Root = null!;
        public ContainerRuntime Changed = null!;
        public ContainerRuntime Ratio = null!;
        public ContainerRuntime RatioChild = null!;
        public List<ContainerRuntime> Fillers = new();
    }

    private static Scene Build(ParentKind parentKind)
    {
        Scene scene = new();
        scene.Root = new ContainerRuntime();
        if (parentKind == ParentKind.SizedToChildren)
        {
            scene.Root.WidthUnits = DimensionUnitType.RelativeToChildren;
            scene.Root.Width = 0;
            scene.Root.HeightUnits = DimensionUnitType.RelativeToChildren;
            scene.Root.Height = 0;
        }
        else
        {
            scene.Root.WidthUnits = DimensionUnitType.Absolute;
            scene.Root.Width = 400;
            scene.Root.HeightUnits = DimensionUnitType.Absolute;
            scene.Root.Height = 300;
        }
        if (parentKind == ParentKind.TopToBottomStack)
        {
            scene.Root.ChildrenLayout = ChildrenLayout.TopToBottomStack;
        }

        scene.Changed = new ContainerRuntime();
        scene.Changed.WidthUnits = DimensionUnitType.Absolute;
        scene.Changed.Width = 50;
        scene.Changed.HeightUnits = DimensionUnitType.Absolute;
        scene.Changed.Height = 40;
        scene.Root.Children.Add(scene.Changed);

        for (int i = 0; i < 3; i++)
        {
            ContainerRuntime filler = new();
            filler.WidthUnits = DimensionUnitType.Absolute;
            filler.Width = 10;
            filler.HeightUnits = DimensionUnitType.Absolute;
            filler.Height = 10;
            scene.Root.Children.Add(filler);
            scene.Fillers.Add(filler);
        }

        scene.Ratio = new ContainerRuntime();
        scene.Ratio.WidthUnits = DimensionUnitType.Ratio;
        scene.Ratio.Width = 1;
        scene.Ratio.HeightUnits = DimensionUnitType.Ratio;
        scene.Ratio.Height = 1;
        scene.Root.Children.Add(scene.Ratio);

        scene.RatioChild = new ContainerRuntime();
        scene.RatioChild.WidthUnits = DimensionUnitType.PercentageOfParent;
        scene.RatioChild.Width = 50;
        scene.RatioChild.HeightUnits = DimensionUnitType.PercentageOfParent;
        scene.RatioChild.Height = 50;
        scene.Ratio.Children.Add(scene.RatioChild);

        scene.Root.UpdateLayout();
        return scene;
    }

    private static void Resize(ContainerRuntime element)
    {
        element.Width = 120;
        element.Height = 90;
    }

    private static void BeginDeferral(Scene scene, Deferral deferral)
    {
        switch (deferral)
        {
            case Deferral.SuspendedElement:
                scene.Changed.SuspendLayout();
                break;
            case Deferral.RecursivelySuspendedParent:
                scene.Root.SuspendLayout(recursive: true);
                break;
            case Deferral.AllLayoutSuspended:
                GraphicalUiElement.IsAllLayoutSuspended = true;
                break;
            case Deferral.HiddenUnderHiddenParent:
                scene.Root.Visible = false;
                scene.Changed.Visible = false;
                break;
            case Deferral.HiddenUnderVisibleParent:
                scene.Changed.Visible = false;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(deferral));
        }
    }

    private static void EndDeferral(Scene scene, Deferral deferral)
    {
        switch (deferral)
        {
            case Deferral.SuspendedElement:
                scene.Changed.ResumeLayout();
                break;
            case Deferral.RecursivelySuspendedParent:
                scene.Root.ResumeLayout(recursive: true);
                break;
            case Deferral.AllLayoutSuspended:
                GraphicalUiElement.IsAllLayoutSuspended = false;
                scene.Root.ResumeLayout(recursive: true);
                break;
            case Deferral.HiddenUnderHiddenParent:
                scene.Changed.Visible = true;
                scene.Root.Visible = true;
                break;
            case Deferral.HiddenUnderVisibleParent:
                scene.Changed.Visible = true;
                break;
        }
    }

    private static void ShouldMatch(GraphicalUiElement actual, GraphicalUiElement expected)
    {
        actual.AbsoluteLeft.ShouldBe(expected.AbsoluteLeft);
        actual.AbsoluteTop.ShouldBe(expected.AbsoluteTop);
        actual.AbsoluteWidth.ShouldBe(expected.AbsoluteWidth);
        actual.AbsoluteHeight.ShouldBe(expected.AbsoluteHeight);
    }

    [Theory]
    [InlineData(Deferral.SuspendedElement, ParentKind.Regular)]
    [InlineData(Deferral.RecursivelySuspendedParent, ParentKind.Regular)]
    [InlineData(Deferral.AllLayoutSuspended, ParentKind.Regular)]
    [InlineData(Deferral.HiddenUnderHiddenParent, ParentKind.Regular)]
    [InlineData(Deferral.HiddenUnderVisibleParent, ParentKind.Regular)]
    [InlineData(Deferral.HiddenUnderVisibleParent, ParentKind.TopToBottomStack)]
    [InlineData(Deferral.HiddenUnderVisibleParent, ParentKind.SizedToChildren)]
    [InlineData(Deferral.HiddenUnderHiddenParent, ParentKind.TopToBottomStack)]
    [InlineData(Deferral.HiddenUnderHiddenParent, ParentKind.SizedToChildren)]
    public void DeferredResize_EndOfDeferral_MatchesImmediateResize(Deferral deferral, ParentKind parentKind)
    {
        Scene expected = Build(parentKind);
        Resize(expected.Changed);

        Scene actual = Build(parentKind);
        BeginDeferral(actual, deferral);
        Resize(actual.Changed);
        EndDeferral(actual, deferral);

        // Sanity: the resize moves or resizes a sibling, so the comparison below can tell a stale layout.
        Scene unchanged = Build(parentKind);
        (expected.Ratio.AbsoluteWidth != unchanged.Ratio.AbsoluteWidth ||
            expected.Ratio.AbsoluteHeight != unchanged.Ratio.AbsoluteHeight ||
            expected.Fillers[0].AbsoluteTop != unchanged.Fillers[0].AbsoluteTop ||
            expected.Root.AbsoluteWidth != unchanged.Root.AbsoluteWidth)
            .ShouldBeTrue();

        ShouldMatch(actual.Root, expected.Root);
        ShouldMatch(actual.Changed, expected.Changed);
        for (int i = 0; i < expected.Fillers.Count; i++)
        {
            ShouldMatch(actual.Fillers[i], expected.Fillers[i]);
        }
        ShouldMatch(actual.Ratio, expected.Ratio);
        ShouldMatch(actual.RatioChild, expected.RatioChild);
    }

    // Hiding an element relays out its parent and siblings as a full layout would.
    [Theory]
    [InlineData(ParentKind.Regular)]
    [InlineData(ParentKind.TopToBottomStack)]
    [InlineData(ParentKind.SizedToChildren)]
    public void Hide_SiblingsAndParent_MatchFullLayout(ParentKind parentKind)
    {
        Scene expected = Build(parentKind);
        expected.Changed.Visible = false;
        expected.Root.UpdateLayout();

        Scene actual = Build(parentKind);
        actual.Changed.Visible = false;

        ShouldMatch(actual.Root, expected.Root);
        for (int i = 0; i < expected.Fillers.Count; i++)
        {
            ShouldMatch(actual.Fillers[i], expected.Fillers[i]);
        }
        ShouldMatch(actual.Ratio, expected.Ratio);
        ShouldMatch(actual.RatioChild, expected.RatioChild);
    }

    // The scan only runs in a Regular parent: a stacking or content-sized parent answers updateParent first.
    // A hidden element under a visible parent still scans: whether it lays out depends on the answer, and code reads
    // a hidden element's layout (a TextBox's caret).
    [Theory]
    [InlineData(Deferral.SuspendedElement)]
    [InlineData(Deferral.RecursivelySuspendedParent)]
    [InlineData(Deferral.AllLayoutSuspended)]
    [InlineData(Deferral.HiddenUnderHiddenParent)]
    public void DeferredResize_DoesNotScanSiblingsForRatioSizes(Deferral deferral)
    {
        Scene scene = Build(ParentKind.Regular);
        BeginDeferral(scene, deferral);
        int scansBefore = GraphicalUiElement.ParentRatioSiblingScanCount;

        Resize(scene.Changed);

        int scans = GraphicalUiElement.ParentRatioSiblingScanCount - scansBefore;
        EndDeferral(scene, deferral);
        scans.ShouldBe(0);
    }
}
