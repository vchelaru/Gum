using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Graphics.Animation;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using MonoGameGum.TestsCommon;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// A parent places a child instead of laying it out again when the child's last layout, in an earlier session,
/// left it and everything under it as it is now. Whatever was changed since has to be laid out, so the result is
/// what laying every child out gives.
/// </summary>
public class SubtreeLayoutReuseTests : BaseTestClass
{
    private const int RowCount = 100;

    [Fact]
    public void FullLayout_AbsoluteLeaf_AppliesItsDimensionsOnce()
    {
        Moq.Mock<IRenderableIpso> renderable = new();
        renderable.SetupAllProperties();
        renderable.SetupGet(r => r.Children).Returns(new System.Collections.ObjectModel.ObservableCollection<IRenderableIpso>());
        GraphicalUiElement leaf = new(renderable.Object) { Width = 31, Height = 17 };
        renderable.Invocations.Clear();

        leaf.UpdateLayout();

        renderable.VerifySet(r => r.Width = 31f, Moq.Times.Once());
        renderable.VerifySet(r => r.Height = 17f, Moq.Times.Once());
    }

    public enum Scenario
    {
        BoxResizedInOneRow,
        BoxResizedInOneRowOfAPanelUnderARenderablelessRoot,
        TextEditedWhileAllLayoutWasSuspended,
        FontChangedWhileAllLayoutWasSuspended,
        GlobalFontScaleChanged,
        CameraZoomChangedUnderScreenPixelSizes,
        PanelRotated,
        PanelFlipped,
        SnapTurnedOnForThePanel,
        CircularSizeInEveryRow,
        SuspendedRowResumedUnderGlobalSuspension,
        TextChangedOnItsRenderableThenRowUpdated,
        BoxMovedToAnotherRow,
        BoxRemoved,
        RowHiddenWhileAnotherRowChanged,
        TextOverflowModeChanged,
        DirtyStateClearedOnASuspendedRow,
        BoxMovedWhereItCannotBePlacedDirectly,
        TextGrewToTwoLinesAndBack,
        BoxClonedIntoAnotherRow,
        BoxClonedWhileAllLayoutWasSuspended,
        CanvasResizedUnderAPanelSizedToTheCanvas,
        RowSuspendedWhileARowAboveItGrew,
        PanelReversed,
        RowGrewInAReversedPanel,
        EditsBatchedByGumServiceSuspendLayout,
        TrimmedFrameWithTheSameRegionAdvancedInOneRow,
        UntrimmedFrameWithTheSameRegionAdvancedInOneRow,
    }

    private sealed class Row
    {
        public required ContainerRuntime Container { get; init; }
        public required ContainerRuntime A { get; init; }
        public required ContainerRuntime B { get; init; }
        public required TextRuntime Text { get; init; }
        public SpriteRuntime? Sprite { get; init; }
    }

    // A trimmed frame then a second frame packed into the same 20x10 region, trimmed to another original size
    // or not trimmed at all, so advancing the frame changes the size the sprite lays out at without changing
    // its texture coordinates.
    private static SpriteRuntime TrimmedSprite(bool isSecondFrameTrimmed)
    {
        AnimationChain chain = new() { Name = "c" };
        chain.Add(new AnimationFrame { FrameLength = 1, OriginalWidth = 32, OriginalHeight = 30, TrimX = 0, TrimY = 0 });
        chain.Add(isSecondFrameTrimmed
            ? new AnimationFrame { FrameLength = 1, OriginalWidth = 48, OriginalHeight = 30, TrimX = 0, TrimY = 0 }
            : new AnimationFrame { FrameLength = 1 });

        SpriteRuntime sprite = new();
        sprite.AnimationChains = new AnimationChainList { chain };
        sprite.Animate = true;
        sprite.TextureAddress = TextureAddress.Custom;
        sprite.TextureLeft = 0;
        sprite.TextureTop = 0;
        sprite.TextureWidth = 20;
        sprite.TextureHeight = 10;
        sprite.WidthUnits = DimensionUnitType.PercentageOfSourceFile;
        sprite.Width = 100;
        sprite.HeightUnits = DimensionUnitType.PercentageOfSourceFile;
        sprite.Height = 100;
        return sprite;
    }

    private static ContainerRuntime Box(float width, float height)
    {
        ContainerRuntime box = new();
        box.WidthUnits = DimensionUnitType.Absolute;
        box.HeightUnits = DimensionUnitType.Absolute;
        box.Width = width;
        box.Height = height;
        return box;
    }

    // A column of rows, each a row of two boxes and a text, all sized to their content.
    private static ContainerRuntime Panel(Scenario scenario, List<Row> rows)
    {
        ContainerRuntime panel = new();
        panel.ChildrenLayout = ChildrenLayout.TopToBottomStack;
        panel.StackSpacing = 2;
        panel.WidthUnits = DimensionUnitType.RelativeToChildren;
        panel.Width = 0;
        panel.HeightUnits = DimensionUnitType.RelativeToChildren;
        panel.Height = 0;
        if (scenario == Scenario.CanvasResizedUnderAPanelSizedToTheCanvas)
        {
            panel.WidthUnits = DimensionUnitType.PercentageOfParent;
            panel.Width = 100;
        }
        else if (scenario == Scenario.RowGrewInAReversedPanel)
        {
            panel.ReversesChildren = true;
        }
        float fraction = scenario == Scenario.SnapTurnedOnForThePanel ? 0.25f : 0;
        for (int i = 0; i < RowCount; i++)
        {
            ContainerRuntime container = new();
            container.ChildrenLayout = ChildrenLayout.LeftToRightStack;
            container.StackSpacing = 1;
            container.WidthUnits = DimensionUnitType.RelativeToChildren;
            container.Width = 0;
            container.HeightUnits = DimensionUnitType.RelativeToChildren;
            container.Height = 0;

            ContainerRuntime a = Box(10 + (i % 7) + fraction, 10 + fraction);
            if (scenario == Scenario.GlobalFontScaleChanged)
            {
                a.WidthUnits = DimensionUnitType.AbsoluteMultipliedByFontScale;
            }
            else if (scenario == Scenario.CameraZoomChangedUnderScreenPixelSizes)
            {
                a.WidthUnits = DimensionUnitType.ScreenPixel;
            }
            ContainerRuntime b = Box(20 + fraction, 10 + (i % 3));
            if (scenario == Scenario.CircularSizeInEveryRow)
            {
                b.WidthUnits = DimensionUnitType.PercentageOfParent;
                b.Width = 50;
            }
            TextRuntime text = new();
            text.Text = "row " + i.ToString(CultureInfo.InvariantCulture);

            container.AddChild(a);
            container.AddChild(b);
            container.AddChild(text);
            SpriteRuntime? sprite = null;
            if (i == 3 && scenario is Scenario.TrimmedFrameWithTheSameRegionAdvancedInOneRow
                or Scenario.UntrimmedFrameWithTheSameRegionAdvancedInOneRow)
            {
                sprite = TrimmedSprite(
                    isSecondFrameTrimmed: scenario == Scenario.TrimmedFrameWithTheSameRegionAdvancedInOneRow);
                container.AddChild(sprite);
            }
            panel.AddChild(container);
            rows.Add(new Row { Container = container, A = a, B = b, Text = text, Sprite = sprite });
        }
        return panel;
    }

    private static void Edit(Scenario scenario, ContainerRuntime panel, List<Row> rows)
    {
        switch (scenario)
        {
            case Scenario.BoxResizedInOneRow:
            case Scenario.BoxResizedInOneRowOfAPanelUnderARenderablelessRoot:
            case Scenario.CircularSizeInEveryRow:
                rows[50].A.Width = 33;
                break;
            case Scenario.TextEditedWhileAllLayoutWasSuspended:
                GraphicalUiElement.IsAllLayoutSuspended = true;
                rows[3].Text.Text = "two\nlines";
                GraphicalUiElement.IsAllLayoutSuspended = false;
                rows[50].A.Width = 33;
                break;
            case Scenario.FontChangedWhileAllLayoutWasSuspended:
                GraphicalUiElement.IsAllLayoutSuspended = true;
                rows[3].Text.FontScale = 3;
                rows[3].Text.FontSize = 40;
                GraphicalUiElement.IsAllLayoutSuspended = false;
                rows[50].A.Width = 33;
                break;
            case Scenario.GlobalFontScaleChanged:
                GraphicalUiElement.GlobalFontScale = 2;
                rows[50].B.Width = 33;
                break;
            case Scenario.CameraZoomChangedUnderScreenPixelSizes:
                SystemManagers.Default.Renderer.Camera.Zoom = 2;
                rows[50].B.Width = 33;
                break;
            case Scenario.PanelRotated:
                panel.Rotation = 30;
                rows[50].A.Width = 33;
                break;
            case Scenario.PanelFlipped:
                panel.FlipHorizontal = true;
                rows[50].A.Width = 33;
                break;
            case Scenario.SnapTurnedOnForThePanel:
                panel.SnapLayoutToWholePixels = true;
                rows[50].A.Width = 33.5f;
                break;
            case Scenario.SuspendedRowResumedUnderGlobalSuspension:
                rows[3].Container.SuspendLayout(recursive: true);
                rows[3].Text.Text = "two\nlines";
                GraphicalUiElement.IsAllLayoutSuspended = true;
                rows[3].Container.ResumeLayout(recursive: true);
                GraphicalUiElement.IsAllLayoutSuspended = false;
                rows[50].A.Width = 33;
                break;
            case Scenario.TextChangedOnItsRenderableThenRowUpdated:
                ((IText)rows[3].Text.RenderableComponent!).RawText = "two\nlines";
                rows[3].Container.UpdateLayout();
                break;
            case Scenario.BoxMovedToAnotherRow:
                rows[3].A.Parent = rows[60].Container;
                break;
            case Scenario.BoxRemoved:
                rows[3].Container.RemoveChild(rows[3].A);
                break;
            case Scenario.RowHiddenWhileAnotherRowChanged:
                rows[3].Container.Visible = false;
                rows[50].A.Width = 33;
                rows[3].Container.Visible = true;
                break;
            case Scenario.TextOverflowModeChanged:
                rows[3].Text.TextOverflowVerticalMode = TextOverflowVerticalMode.TruncateLine;
                rows[50].A.Width = 33;
                break;
            case Scenario.DirtyStateClearedOnASuspendedRow:
                rows[3].Container.SuspendLayout();
                rows[3].A.Width = 40;
                rows[3].Container.ClearDirtyLayoutState();
                rows[3].Container.ResumeLayout();
                rows[50].A.Width = 33;
                break;
            case Scenario.BoxMovedWhereItCannotBePlacedDirectly:
                for (int frame = 0; frame < 10; frame++)
                {
                    rows[50].A.X = 3 + frame;
                    rows[51].A.X = 4 + frame;
                }
                break;
            case Scenario.TextGrewToTwoLinesAndBack:
                rows[3].Text.Text = "0\n0";
                rows[3].Text.Text = "0";
                rows[50].A.Width = 33;
                break;
            case Scenario.BoxClonedIntoAnotherRow:
                rows[60].Container.AddChild(rows[3].A.Clone());
                rows[50].A.Width = 33;
                break;
            case Scenario.BoxClonedWhileAllLayoutWasSuspended:
                GraphicalUiElement.IsAllLayoutSuspended = true;
                rows[60].Container.AddChild(rows[3].A.Clone());
                GraphicalUiElement.IsAllLayoutSuspended = false;
                rows[50].A.Width = 33;
                break;
            case Scenario.CanvasResizedUnderAPanelSizedToTheCanvas:
                GraphicalUiElement.CanvasWidth = 400;
                panel.UpdateLayout();
                break;
            case Scenario.RowSuspendedWhileARowAboveItGrew:
                rows[3].Container.SuspendLayout();
                rows[2].A.Height = 30;
                break;
            case Scenario.PanelReversed:
                panel.ReversesChildren = true;
                rows[50].A.Width = 33;
                break;
            case Scenario.RowGrewInAReversedPanel:
                // The panel grows, so every reused row is mirrored across a taller panel.
                rows[50].A.Height = 30;
                break;
            case Scenario.EditsBatchedByGumServiceSuspendLayout:
                Gum.GumService.Default.SuspendLayout();
                rows[3].Text.Text = "two\nlines";
                rows[50].A.Width = 33;
                rows[70].B.Height = 25;
                Gum.GumService.Default.ResumeLayout();
                break;
            case Scenario.TrimmedFrameWithTheSameRegionAdvancedInOneRow:
            case Scenario.UntrimmedFrameWithTheSameRegionAdvancedInOneRow:
                rows[3].Sprite!.AnimateSelf(1.5);
                rows[50].A.Width = 33;
                break;
        }
    }

    private static string Run(Scenario scenario, bool reuse, out WorkCounters work)
    {
        bool reuseBefore = GraphicalUiElement.SkipRepeatedChildLayouts;
        float zoomBefore = SystemManagers.Default.Renderer.Camera.Zoom;
        float canvasWidthBefore = GraphicalUiElement.CanvasWidth;
        GraphicalUiElement.SkipRepeatedChildLayouts = reuse;
        List<Row> rows = new();
        ContainerRuntime panel = Panel(scenario, rows);
        try
        {
            GraphicalUiElement top = panel;
            if (scenario == Scenario.BoxResizedInOneRowOfAPanelUnderARenderablelessRoot)
            {
                GraphicalUiElement screen = new();
                // Stacking, so the panel's resize climbs to the screen, which lays the panel out again.
                screen.ChildrenLayout = ChildrenLayout.TopToBottomStack;
                panel.ElementGueContainingThis = screen;
                top = screen;
            }
            else if (scenario == Scenario.CameraZoomChangedUnderScreenPixelSizes)
            {
                // A screen pixel size reads the camera only through the managers it is drawn by.
                Gum.GumService.Default.Root.AddChild(panel);
            }
            top.UpdateLayout();
            top.UpdateLayout();

            work = WorkCounters.Measure(() => Edit(scenario, panel, rows));
            return Snapshot(panel);
        }
        finally
        {
            panel.Parent = null;
            GraphicalUiElement.SkipRepeatedChildLayouts = reuseBefore;
            GraphicalUiElement.IsAllLayoutSuspended = false;
            GraphicalUiElement.GlobalFontScale = 1;
            SystemManagers.Default.Renderer.Camera.Zoom = zoomBefore;
            GraphicalUiElement.CanvasWidth = canvasWidthBefore;
        }
    }

    [Theory]
    [InlineData(Scenario.BoxResizedInOneRow)]
    [InlineData(Scenario.BoxResizedInOneRowOfAPanelUnderARenderablelessRoot)]
    [InlineData(Scenario.TextEditedWhileAllLayoutWasSuspended)]
    [InlineData(Scenario.FontChangedWhileAllLayoutWasSuspended)]
    [InlineData(Scenario.GlobalFontScaleChanged)]
    [InlineData(Scenario.CameraZoomChangedUnderScreenPixelSizes)]
    [InlineData(Scenario.PanelRotated)]
    [InlineData(Scenario.PanelFlipped)]
    [InlineData(Scenario.SnapTurnedOnForThePanel)]
    [InlineData(Scenario.CircularSizeInEveryRow)]
    [InlineData(Scenario.SuspendedRowResumedUnderGlobalSuspension)]
    [InlineData(Scenario.TextChangedOnItsRenderableThenRowUpdated)]
    [InlineData(Scenario.BoxMovedToAnotherRow)]
    [InlineData(Scenario.BoxRemoved)]
    [InlineData(Scenario.RowHiddenWhileAnotherRowChanged)]
    [InlineData(Scenario.TextOverflowModeChanged)]
    [InlineData(Scenario.DirtyStateClearedOnASuspendedRow)]
    [InlineData(Scenario.BoxMovedWhereItCannotBePlacedDirectly)]
    [InlineData(Scenario.TextGrewToTwoLinesAndBack)]
    [InlineData(Scenario.BoxClonedIntoAnotherRow)]
    [InlineData(Scenario.BoxClonedWhileAllLayoutWasSuspended)]
    [InlineData(Scenario.CanvasResizedUnderAPanelSizedToTheCanvas)]
    [InlineData(Scenario.RowSuspendedWhileARowAboveItGrew)]
    [InlineData(Scenario.PanelReversed)]
    [InlineData(Scenario.RowGrewInAReversedPanel)]
    [InlineData(Scenario.EditsBatchedByGumServiceSuspendLayout)]
    [InlineData(Scenario.TrimmedFrameWithTheSameRegionAdvancedInOneRow)]
    [InlineData(Scenario.UntrimmedFrameWithTheSameRegionAdvancedInOneRow)]
    public void Edit_EndsWhereLayingEveryChildOutEnds(Scenario scenario)
    {
        string expected = Run(scenario, reuse: false, out _);

        string actual = Run(scenario, reuse: true, out _);

        actual.ShouldBe(expected);
    }

    [Fact]
    public void ResizingABoxInOneRow_PlacesTheOtherRowsInsteadOfLayingThemOut()
    {
        List<Row> rows = new();
        ContainerRuntime panel = Panel(Scenario.BoxResizedInOneRow, rows);
        Gum.GumService.Default.Root.AddChild(panel);
        panel.UpdateLayout();
        rows[50].A.Width = 25;

        WorkCounters work = WorkCounters.Measure(() => rows[50].A.Width = 30);

        work.UpdateLayoutCalls.ShouldBeLessThan(15);
        work.SubtreeReuses.ShouldBeGreaterThan(90);
    }

    [Fact]
    public void EditsBatchedByGumServiceSuspendLayout_PlaceTheRowsTheyDidNotChange()
    {
        List<Row> rows = new();
        ContainerRuntime panel = Panel(Scenario.BoxResizedInOneRow, rows);
        Gum.GumService.Default.Root.AddChild(panel);
        panel.UpdateLayout();
        panel.UpdateLayout();

        WorkCounters work = WorkCounters.Measure(() =>
        {
            Gum.GumService.Default.SuspendLayout();
            rows[20].A.Width = 30;
            rows[60].B.Height = 25;
            Gum.GumService.Default.ResumeLayout();
        });

        work.SubtreeReuses.ShouldBeGreaterThan(90);
        rows[60].Container.AbsoluteHeight.ShouldBeGreaterThanOrEqualTo(25);
        rows[61].Container.GetAbsoluteTop().ShouldBe(rows[60].Container.GetAbsoluteTop() + rows[60].Container.AbsoluteHeight + 2);
    }

    // Applying a state suspends and resumes everything under the element, whatever the state sets.
    [Theory]
    [InlineData("Label.Red", 40)]
    [InlineData("StackSpacing", 2f)]
    public void StateThatChangesNoLayout_KeepsEveryRowReusable(string variable, object value)
    {
        List<Row> rows = new();
        ContainerRuntime panel = Panel(Scenario.BoxResizedInOneRow, rows);
        rows[3].Text.Name = "Label";
        ContainerRuntime host = Box(800, 600);
        host.AddChild(panel);
        host.UpdateLayout();
        host.UpdateLayout();
        StateSave state = new();
        state.Variables.Add(new VariableSave { Name = variable, Value = value, SetsValue = true });

        panel.ApplyState(state);

        host.IsSubtreeLayoutClean.ShouldBeTrue();
        rows[3].Container.IsSubtreeLayoutClean.ShouldBeTrue();
        WorkCounters work = WorkCounters.Measure(() => rows[50].A.Width = 33);
        work.SubtreeReuses.ShouldBeGreaterThan(90);
        work.UpdateLayoutCalls.ShouldBeLessThan(15);
    }

    private sealed class AspectRatioRenderable : InvisibleRenderable, IAspectRatio
    {
        public float AspectRatio { get; set; } = 1;
    }

    // Gum writes a property it does not know straight to the renderable, and cannot tell what layout reads of it.
    [Fact]
    public void StateThatSetsAPropertyOfACustomRenderable_IsSeenByTheNextLayoutOfItsParent()
    {
        List<Row> rows = new();
        ContainerRuntime panel = Panel(Scenario.BoxResizedInOneRow, rows);
        GraphicalUiElement custom = new(new AspectRatioRenderable());
        custom.Name = "Custom";
        custom.WidthUnits = DimensionUnitType.Absolute;
        custom.Width = 60;
        custom.HeightUnits = DimensionUnitType.MaintainFileAspectRatio;
        custom.Height = 100;
        rows[3].Container.AddChild(custom);
        panel.UpdateLayout();
        panel.UpdateLayout();
        custom.AbsoluteHeight.ShouldBe(60);
        StateSave state = new();
        state.Variables.Add(new VariableSave { Name = "Custom.AspectRatio", Value = 2f, SetsValue = true });

        panel.ApplyState(state);
        rows[50].A.Width = 33;

        custom.AbsoluteHeight.ShouldBe(30);
    }

    [Fact]
    public void StateThatChangesOneRow_LaysOutThatRowAndKeepsTheOthersReusable()
    {
        List<Row> rows = new();
        ContainerRuntime panel = Panel(Scenario.BoxResizedInOneRow, rows);
        rows[3].A.Name = "Box";
        panel.UpdateLayout();
        panel.UpdateLayout();
        StateSave state = new();
        state.Variables.Add(new VariableSave { Name = "Box.Height", Value = 45f, SetsValue = true });

        WorkCounters work = WorkCounters.Measure(() => panel.ApplyState(state));

        rows[3].Container.AbsoluteHeight.ShouldBe(45);
        rows[4].Container.AbsoluteTop.ShouldBe(rows[3].Container.AbsoluteTop + 45 + 2);
        work.SubtreeReuses.ShouldBeGreaterThan(90);
    }

    [Fact]
    public void GrowingARowInAReversedPanel_PlacesTheOtherRowsMirroredAcrossTheNewHeight()
    {
        string expected = Run(Scenario.RowGrewInAReversedPanel, reuse: false, out _);

        string actual = Run(Scenario.RowGrewInAReversedPanel, reuse: true, out WorkCounters work);

        actual.ShouldBe(expected);
        work.SubtreeReuses.ShouldBeGreaterThan(90);
    }

    [Fact]
    public void ResizingABoxInOneRow_UnderARenderablelessRoot_ReusesTheRowsInsideThePanel()
    {
        Run(Scenario.BoxResizedInOneRowOfAPanelUnderARenderablelessRoot, reuse: true, out WorkCounters work);

        work.SubtreeReuses.ShouldBeGreaterThan(90);
        work.UpdateLayoutCalls.ShouldBeLessThan(20);
    }

    [Fact]
    public void ResizingABoxInOneRow_WithAHiddenBoxInEveryRow_PlacesTheOtherRows()
    {
        List<Row> rows = new();
        ContainerRuntime panel = Panel(Scenario.BoxResizedInOneRow, rows);
        foreach (Row row in rows)
        {
            ContainerRuntime hidden = Box(5, 5);
            hidden.Visible = false;
            row.Container.AddChild(hidden);
        }
        panel.UpdateLayout();
        panel.UpdateLayout();

        WorkCounters work = WorkCounters.Measure(() => rows[50].A.Width = 33);

        work.SubtreeReuses.ShouldBeGreaterThan(90);
        work.UpdateLayoutCalls.ShouldBeLessThan(20);
    }

    public enum Change
    {
        FontSizeSetWhileAllLayoutWasSuspended,
        FontLoaderCalledWhileAllLayoutWasSuspended,
        FontSizeSetWithoutResizingTheText,
        DirtyStateCleared,
        ResumedRecursivelyWhileAllLayoutWasSuspended,
        ResumedByItsRowAfterItSkippedTheRowsLayout,
        Hidden,
        RemovedFromItsRow,
        PutInAContainerWithoutARenderable,
    }

    // Changes that lay nothing out on their own, so only what they clear keeps a parent from placing the element.
    [Theory]
    [InlineData(Change.FontSizeSetWhileAllLayoutWasSuspended)]
    [InlineData(Change.FontLoaderCalledWhileAllLayoutWasSuspended)]
    [InlineData(Change.FontSizeSetWithoutResizingTheText)]
    [InlineData(Change.DirtyStateCleared)]
    [InlineData(Change.ResumedRecursivelyWhileAllLayoutWasSuspended)]
    [InlineData(Change.ResumedByItsRowAfterItSkippedTheRowsLayout)]
    [InlineData(Change.Hidden)]
    [InlineData(Change.RemovedFromItsRow)]
    [InlineData(Change.PutInAContainerWithoutARenderable)]
    public void Change_ClearsTheChangedElementAndItsRow(Change change)
    {
        List<Row> rows = new();
        ContainerRuntime panel = Panel(Scenario.BoxResizedInOneRow, rows);
        panel.UpdateLayout();
        GraphicalUiElement changed = change switch
        {
            Change.RemovedFromItsRow => rows[3].Container,
            Change.Hidden or Change.PutInAContainerWithoutARenderable => rows[3].A,
            _ => rows[3].Text,
        };
        changed.IsSubtreeLayoutClean.ShouldBeTrue();

        GraphicalUiElement.IsAllLayoutSuspended = true;
        try
        {
            switch (change)
            {
                case Change.FontSizeSetWhileAllLayoutWasSuspended:
                    rows[3].Text.FontSize = 40;
                    break;
                case Change.FontLoaderCalledWhileAllLayoutWasSuspended:
                    CustomSetPropertyOnRenderable.UpdateToFontValues((IText)rows[3].Text.RenderableComponent!, rows[3].Text);
                    break;
                case Change.FontSizeSetWithoutResizingTheText:
                    GraphicalUiElement.IsAllLayoutSuspended = false;
                    rows[3].Text.FontSize = 40;
                    break;
                case Change.DirtyStateCleared:
                    rows[3].Text.ClearDirtyLayoutState();
                    break;
                case Change.ResumedRecursivelyWhileAllLayoutWasSuspended:
                    GraphicalUiElement.IsAllLayoutSuspended = false;
                    rows[3].Container.SuspendLayout(recursive: true);
                    rows[3].Text.X += 1;
                    GraphicalUiElement.IsAllLayoutSuspended = true;
                    rows[3].Container.ResumeLayout(recursive: true);
                    break;
                case Change.ResumedByItsRowAfterItSkippedTheRowsLayout:
                    GraphicalUiElement.IsAllLayoutSuspended = false;
                    rows[3].Text.SuspendLayout();
                    rows[3].A.Width = 33;
                    // The text skipped its row's layout, not a change of its own, so only the resume clears it.
                    rows[3].Text.IsSubtreeLayoutClean.ShouldBeTrue();
                    GraphicalUiElement.IsAllLayoutSuspended = true;
                    rows[3].Container.ResumeLayout(recursive: true);
                    break;
                case Change.Hidden:
                    rows[3].A.Visible = false;
                    break;
                case Change.RemovedFromItsRow:
                    rows[3].Container.RemoveChild(rows[3].A);
                    break;
                case Change.PutInAContainerWithoutARenderable:
                    rows[3].A.ElementGueContainingThis = new GraphicalUiElement();
                    break;
            }
        }
        finally
        {
            GraphicalUiElement.IsAllLayoutSuspended = false;
        }

        changed.IsSubtreeLayoutClean.ShouldBeFalse();
        rows[3].Container.IsSubtreeLayoutClean.ShouldBeFalse();
        panel.IsSubtreeLayoutClean.ShouldBeFalse();
        rows[4].Container.IsSubtreeLayoutClean.ShouldBeTrue();
    }

    [Fact]
    public void Layout_LeavesARenderablelessRootUnclean_AndThePanelUnderItClean()
    {
        List<Row> rows = new();
        ContainerRuntime panel = Panel(Scenario.BoxResizedInOneRow, rows);
        GraphicalUiElement screen = new();
        panel.ElementGueContainingThis = screen;

        screen.UpdateLayout();
        screen.UpdateLayout();

        screen.IsSubtreeLayoutClean.ShouldBeFalse();
        panel.IsSubtreeLayoutClean.ShouldBeTrue();
        rows[0].Container.IsSubtreeLayoutClean.ShouldBeTrue();
    }

    // A row reading a laid-out value re-runs after each layout of its owner (#8890). An item a stacked sibling moves
    // down is only placed when its subtree is reused, which must still re-run that row, including a row the item
    // gains after its subtree was found converged.
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ItemsMovedByAStackedSiblingThatGrew_RowReadingTheItemsAbsoluteY_Reapplies(bool reuse, bool rowAddedAfterLayout)
    {
        bool reuseBefore = GraphicalUiElement.SkipRepeatedChildLayouts;
        GraphicalUiElement.SkipRepeatedChildLayouts = reuse;
        try
        {
            GumProjectSave project = VariableReferenceLiveReadTests.NewProject(true);
            ComponentSave item = VariableReferenceLiveReadTests.NewComponent(project, "Item", "Container", true,
                rowAddedAfterLayout ? null : "Width = AbsoluteY");
            VariableReferenceLiveReadTests.Store(item.DefaultState!, "Height", 20f);
            ContainerRuntime column = new();
            column.ChildrenLayout = ChildrenLayout.TopToBottomStack;
            column.WidthUnits = DimensionUnitType.RelativeToChildren;
            column.Width = 0;
            column.HeightUnits = DimensionUnitType.RelativeToChildren;
            column.Height = 0;
            ContainerRuntime grower = Box(10, 10);
            column.AddChild(grower);
            List<GraphicalUiElement> items = new();
            for (int i = 0; i < 3; i++)
            {
                GraphicalUiElement instance = item.ToGraphicalUiElement();
                column.AddChild(instance);
                items.Add(instance);
            }
            column.UpdateLayout();
            column.UpdateLayout();
            if (rowAddedAfterLayout)
            {
                items[2].IsSubtreeLayoutClean.ShouldBeTrue();
                VariableListSave<string> list = new() { Type = "string", Name = "Target.VariableReferences" };
                list.Value.Add("Width = AbsoluteY");
                item.DefaultState!.VariableLists.Add(list);
                // What the next outermost build does: it reads the graph and runs no row.
                for (int i = 0; i < items.Count; i++)
                {
                    items[i].TrackLiveLayoutReferences();
                }
            }
            else
            {
                items[2].GetGraphicalUiElementByName("Target")!.Width.ShouldBe(50f);
            }

            grower.Height = 40;

            items[0].AbsoluteY.ShouldBe(40f);
            for (int i = 0; i < items.Count; i++)
            {
                items[i].GetGraphicalUiElementByName("Target")!.Width.ShouldBe(items[i].AbsoluteY);
            }
        }
        finally
        {
            GraphicalUiElement.SkipRepeatedChildLayouts = reuseBefore;
            ElementSaveExtensions.CustomEvaluateExpression = null;
            ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    [Fact]
    public void ParentReference_FollowsStackPlacementAndReparentingWhileOtherRowsAreReused()
    {
        try
        {
            GumProjectSave project = VariableReferenceLiveReadTests.NewProject(false);
            ComponentSave item = VariableReferenceLiveReadTests.NewComponent(project, "Item", "Container", true,
                "Width = Parent.Width");
            item.DefaultState!.VariableLists[0].ValueAsIList.Add("Y = Parent.AbsoluteY");
            ContainerRuntime column = Box(200, 300);
            column.ChildrenLayout = ChildrenLayout.TopToBottomStack;
            ContainerRuntime sibling = Box(20, 10);
            ContainerRuntime first = Box(50, 30);
            ContainerRuntime second = Box(80, 30);
            column.AddChild(sibling);
            column.AddChild(first);
            column.AddChild(second);
            GraphicalUiElement instance = item.ToGraphicalUiElement();
            first.AddChild(instance);
            GraphicalUiElement target = instance.GetGraphicalUiElementByName("Target")!;
            column.UpdateLayout();
            column.UpdateLayout();

            target.Width.ShouldBe(50f);
            target.Y.ShouldBe(10f);
            first.Width = 65;
            target.Width.ShouldBe(65f);
            first.Y = 5;
            target.Y.ShouldBe(15f);
            sibling.Height = 40;
            target.Y.ShouldBe(45f);
            instance.Parent = second;
            target.Width.ShouldBe(80f);
            target.Y.ShouldBe(second.AbsoluteY);
            second.Width = 96;
            target.Width.ShouldBe(96f);
        }
        finally
        {
            ElementSaveExtensions.CustomEvaluateExpression = null;
            ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    [Fact]
    public void Clone_StartsUnclean()
    {
        List<Row> rows = new();
        ContainerRuntime panel = Panel(Scenario.BoxResizedInOneRow, rows);
        panel.UpdateLayout();
        rows[3].Container.IsSubtreeLayoutClean.ShouldBeTrue();

        GraphicalUiElement clone = rows[3].Container.Clone();

        clone.IsSubtreeLayoutClean.ShouldBeFalse();
    }

    [Fact]
    public void ReparentWhileSuspended_InvalidatesTheNewAncestorsEvenOnConsecutiveRequests()
    {
        ContainerRuntime root = Box(200, 100);
        ContainerRuntime parent = Box(40, 30);
        ContainerRuntime child = Box(10, 10);
        root.AddChild(parent);
        root.UpdateLayout();
        root.UpdateLayout();
        root.IsSubtreeLayoutClean.ShouldBeTrue();

        child.SuspendLayout();
        child.Width = 20;
        child.Parent = parent;

        root.IsSubtreeLayoutClean.ShouldBeFalse();
        child.ResumeLayout();
        child.AbsoluteWidth.ShouldBe(20);
    }

    [Fact]
    public void MovingBetweenScreens_KeepsThePreviousScreensDeferredInvalidation()
    {
        GraphicalUiElement oldScreen = new();
        GraphicalUiElement newScreen = new();
        ContainerRuntime panel = Box(200, 100);
        ContainerRuntime row = Box(40, 30);
        ContainerRuntime leaf = Box(10, 10);
        panel.ElementGueContainingThis = oldScreen;
        panel.AddChild(row);
        row.AddChild(leaf);
        oldScreen.UpdateLayout();
        oldScreen.UpdateLayout();

        oldScreen.SuspendLayout();
        ((IRenderableIpso)leaf.RenderableComponent!).Width = 73;
        oldScreen.UpdateLayout();
        panel.ElementGueContainingThis = newScreen;
        panel.UpdateLayout(GraphicalUiElement.ParentUpdateType.None, int.MaxValue / 2, gateClimbOnSizeChange: true);

        leaf.AbsoluteWidth.ShouldBe(10);
    }

    [Fact]
    public void Edit_ClearsTheEditedElementAndEveryAncestor_AndNotTheSiblings()
    {
        List<Row> rows = new();
        ContainerRuntime panel = Panel(Scenario.BoxResizedInOneRow, rows);
        panel.UpdateLayout();

        GraphicalUiElement.IsAllLayoutSuspended = true;
        try
        {
            rows[3].A.Width = 40;
        }
        finally
        {
            GraphicalUiElement.IsAllLayoutSuspended = false;
        }

        rows[3].A.IsSubtreeLayoutClean.ShouldBeFalse();
        rows[3].Container.IsSubtreeLayoutClean.ShouldBeFalse();
        panel.IsSubtreeLayoutClean.ShouldBeFalse();
        rows[3].B.IsSubtreeLayoutClean.ShouldBeTrue();
        rows[4].Container.IsSubtreeLayoutClean.ShouldBeTrue();
    }

    [Fact]
    public void SingleAxisLayout_LeavesTheElementUncleanUntilAFullLayout()
    {
        ContainerRuntime holder = Box(200, 200);
        ContainerRuntime box = Box(10, 10);
        holder.AddChild(box);
        holder.UpdateLayout();
        box.IsSubtreeLayoutClean.ShouldBeTrue();

        box.Width = 40;
        box.IsSubtreeLayoutClean.ShouldBeFalse();

        box.UpdateLayout();
        box.IsSubtreeLayoutClean.ShouldBeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DeferredLayout_ClearsDescendantsOnlyWhenTheLayoutRuns(bool hide)
    {
        ContainerRuntime root = Box(200, 200);
        ContainerRuntime row = Box(30, 20);
        ContainerRuntime leaf = Box(10, 10);
        root.AddChild(row);
        row.AddChild(leaf);
        root.UpdateLayout();
        root.UpdateLayout();
        if (hide)
        {
            root.Visible = false;
        }
        else
        {
            root.SuspendLayout();
        }

        // A raw renderable change is only corrected by a layout that reaches it.
        ((IRenderableIpso)leaf.RenderableComponent!).Width = 73;
        root.UpdateLayout(false, 2);
        root.UpdateLayout(false, 1);
        leaf.IsSubtreeLayoutClean.ShouldBeTrue();
        leaf.AbsoluteWidth.ShouldBe(73);

        if (hide)
        {
            root.Visible = true;
        }
        else
        {
            root.ResumeLayout();
        }
        leaf.AbsoluteWidth.ShouldBe(10);
    }

    [Fact]
    public void GloballyDeferredLayout_ParentVisitHonorsTheDeepestRequestBeforeReusingChildren()
    {
        ContainerRuntime panel = Box(300, 200);
        panel.ChildrenLayout = ChildrenLayout.TopToBottomStack;
        ContainerRuntime changedSibling = Box(20, 20);
        ContainerRuntime row = Box(40, 20);
        ContainerRuntime group = Box(30, 20);
        ContainerRuntime leaf = Box(10, 10);
        panel.AddChild(changedSibling);
        panel.AddChild(row);
        row.AddChild(group);
        group.AddChild(leaf);
        panel.UpdateLayout();
        panel.UpdateLayout();

        GraphicalUiElement.IsAllLayoutSuspended = true;
        try
        {
            ((IRenderableIpso)leaf.RenderableComponent!).Width = 73;
            row.UpdateLayout(false, 2);
            row.UpdateLayout(false, 1);
            leaf.IsSubtreeLayoutClean.ShouldBeTrue();
        }
        finally
        {
            GraphicalUiElement.IsAllLayoutSuspended = false;
        }

        // No ResumeLayout on the row: a sibling's edit visits it from above.
        changedSibling.Height = 25;
        row.AbsoluteTop.ShouldBe(25);
        leaf.AbsoluteWidth.ShouldBe(10);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NonRecursiveSuspension_LayoutInsideTheSuspendedSubtreeSeesRawChangesBeforeResume(bool gatedClimb)
    {
        ContainerRuntime root = Box(300, 200);
        ContainerRuntime row = Box(100, 40);
        row.ChildrenLayout = ChildrenLayout.TopToBottomStack;
        ContainerRuntime sibling = Box(20, 20);
        ContainerRuntime group = Box(30, 20);
        ContainerRuntime leaf = Box(10, 10);
        root.AddChild(row);
        row.AddChild(sibling);
        row.AddChild(group);
        group.AddChild(leaf);
        root.UpdateLayout();
        root.UpdateLayout();

        root.SuspendLayout();
        ((IRenderableIpso)leaf.RenderableComponent!).Width = 73;
        root.UpdateLayout();
        if (gatedClimb)
        {
            // Even a gated request from another tree's layout callback starts a layout here.
            ContainerRuntime trigger = Box(20, 20);
            trigger.SizeChanged += (_, _) => row.UpdateLayout(GraphicalUiElement.ParentUpdateType.None,
                int.MaxValue / 2, gateClimbOnSizeChange: true);
            trigger.Width = 25;
        }
        else
        {
            sibling.Height = 25;
            group.AbsoluteTop.ShouldBe(25);
        }
        leaf.AbsoluteWidth.ShouldBe(10);
        root.ResumeLayout();
    }

    [Fact]
    public void ShallowLayout_EveryFrame_LeavesAnElementWithChildrenUnclean()
    {
        List<Row> rows = new();
        ContainerRuntime panel = Panel(Scenario.BoxResizedInOneRow, rows);
        panel.UpdateLayout();

        for (int frame = 0; frame < 5; frame++)
        {
            rows[50].A.X = 3 + frame;

            rows[50].Container.IsSubtreeLayoutClean.ShouldBeFalse();
            panel.IsSubtreeLayoutClean.ShouldBeFalse();
            rows[49].Container.IsSubtreeLayoutClean.ShouldBeTrue();
        }
    }

    [Fact]
    public void TextOverflowModeChange_ClearsTheTextAndItsAncestors()
    {
        List<Row> rows = new();
        ContainerRuntime panel = Panel(Scenario.BoxResizedInOneRow, rows);
        panel.UpdateLayout();

        rows[3].Text.TextOverflowVerticalMode = TextOverflowVerticalMode.TruncateLine;

        rows[3].Text.IsSubtreeLayoutClean.ShouldBeFalse();
        panel.IsSubtreeLayoutClean.ShouldBeFalse();
    }

    [Fact]
    public void ChildUnderAHiddenAncestor_IsLeftWhereLayingEveryChildOutLeavesIt()
    {
        string expected = RunUnderAHiddenAncestor(reuse: false);

        string actual = RunUnderAHiddenAncestor(reuse: true);

        actual.ShouldBe(expected);
    }

    // A grid laid out while an ancestor is hidden leaves its children for when they are shown.
    private static string RunUnderAHiddenAncestor(bool reuse)
    {
        bool reuseBefore = GraphicalUiElement.SkipRepeatedChildLayouts;
        GraphicalUiElement.SkipRepeatedChildLayouts = reuse;
        try
        {
            ContainerRuntime hidden;
            ContainerRuntime leaf;
            GraphicalUiElement.IsAllLayoutSuspended = true;
            try
            {
                hidden = Box(200, 200);
                hidden.HeightUnits = DimensionUnitType.RelativeToChildren;
                hidden.Height = 0;
                hidden.Visible = false;
                ContainerRuntime grid = Box(60, 0);
                grid.ChildrenLayout = ChildrenLayout.AutoGridVertical;
                grid.HeightUnits = DimensionUnitType.RelativeToChildren;
                ContainerRuntime cell = Box(50, 50);
                cell.ChildrenLayout = ChildrenLayout.AutoGridHorizontal;
                cell.XUnits = GeneralUnitType.PixelsFromLarge;
                cell.X = 2;
                leaf = Box(5, 5);
                cell.AddChild(leaf);
                grid.AddChild(cell);
                hidden.AddChild(grid);
            }
            finally
            {
                GraphicalUiElement.IsAllLayoutSuspended = false;
            }
            hidden.UpdateLayout();

            leaf.Visible = false;
            string whileHidden = Snapshot(hidden);
            hidden.Visible = true;
            return whileHidden + "shown\n" + Snapshot(hidden);
        }
        finally
        {
            GraphicalUiElement.SkipRepeatedChildLayouts = reuseBefore;
        }
    }

    private static string Snapshot(GraphicalUiElement element)
    {
        StringBuilder builder = new();
        AppendSnapshot(element, "r", builder);
        return builder.ToString();
    }

    private static void AppendSnapshot(GraphicalUiElement element, string path, StringBuilder builder)
    {
        builder.Append(path)
            .Append(' ').Append(element.AbsoluteLeft.ToString("R", CultureInfo.InvariantCulture))
            .Append(',').Append(element.AbsoluteTop.ToString("R", CultureInfo.InvariantCulture))
            .Append(' ').Append(element.AbsoluteWidth.ToString("R", CultureInfo.InvariantCulture))
            .Append('x').Append(element.AbsoluteHeight.ToString("R", CultureInfo.InvariantCulture))
            .Append(" row ").Append(element.StackedRowOrColumnIndex.ToString(CultureInfo.InvariantCulture));
        if (element.StackedRowOrColumnDimensions != null)
        {
            builder.Append(" dims");
            foreach (float dimension in element.StackedRowOrColumnDimensions)
            {
                builder.Append(' ').Append(dimension.ToString("R", CultureInfo.InvariantCulture));
            }
        }
        builder.AppendLine();
        for (int i = 0; i < element.Children.Count; i++)
        {
            AppendSnapshot(element.Children[i], path + "." + i, builder);
        }
    }
}
