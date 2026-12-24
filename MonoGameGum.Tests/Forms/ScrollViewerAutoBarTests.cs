using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Forms.Controls;
using Gum.Forms.DefaultVisuals.V3;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using Xunit;

namespace MonoGameGum.Tests.Forms;

// Linked into the raylib and Skia test projects.
public class ScrollViewerAutoBarTests : BaseTestClass
{
    public enum Suspension
    {
        FlagThenRootLayout,
        AllLayout,
        InnerPanel,
        ClipContainer,
    }

    public enum PanelPlacement
    {
        Default,
        Rotated,
        CenterOrigin,
        RightOrigin,
    }

    // The content's height follows its width, so showing the bar makes the content short enough to fit and
    // hiding the bar makes it too tall again.
    [Theory]
    [InlineData(PanelPlacement.Default)]
    [InlineData(PanelPlacement.Rotated)]
    [InlineData(PanelPlacement.CenterOrigin)]
    [InlineData(PanelPlacement.RightOrigin)]
    public void VerticalScrollBar_ShouldStayVisible_WhenContentFitsOnlyBesideTheBar(PanelPlacement placement)
    {
        ScrollViewer viewer = CreateViewer(out ScrollViewerVisual visual);
        GraphicalUiElement clip = visual.ClipContainerInstance;
        Place(visual.InnerPanelInstance, placement);
        float widthWithoutBar = clip.AbsoluteWidth;
        float widthWithBar = widthWithoutBar - visual.VerticalScrollBarInstance.AbsoluteWidth;
        ContainerRuntime content = new()
        {
            Width = 0,
            WidthUnits = DimensionUnitType.RelativeToParent,
            Height = 100 * clip.AbsoluteHeight / ((widthWithoutBar + widthWithBar) / 2),
            HeightUnits = DimensionUnitType.PercentageOfOtherDimension,
        };

        viewer.AddChild(content);

        visual.VerticalScrollBarInstance.Visible.ShouldBeTrue();
        clip.AbsoluteWidth.ShouldBe(widthWithBar);
        content.AbsoluteHeight.ShouldBeLessThan(clip.AbsoluteHeight);

        for (int i = 0; i < 3; i++)
        {
            viewer.UpdateVerticalScrollBarValues();
            visual.VerticalScrollBarInstance.Visible.ShouldBeTrue("after update " + i);
        }

        visual.Width -= 1;
        visual.VerticalScrollBarInstance.Visible.ShouldBeTrue("after a resize");

        content.Height /= 2;
        visual.VerticalScrollBarInstance.Visible.ShouldBeFalse("the content now fits without the bar");
        clip.AbsoluteWidth.ShouldBe(widthWithoutBar - 1);
    }

    [Theory]
    [InlineData(PanelPlacement.Default)]
    [InlineData(PanelPlacement.Rotated)]
    [InlineData(PanelPlacement.CenterOrigin)]
    public void ListBoxScrollBar_ShouldStayVisible_WhenItemsFitOnlyBesideTheBar(PanelPlacement placement)
    {
        ListBoxVisual visual = new(tryCreateFormsObject: false);
        FailOnEndlessUpdate(visual.InnerPanelInstance);
        ListBox listBox = new(visual);
        GraphicalUiElement clip = visual.ClipContainerInstance;
        listBox.UpdateVerticalScrollBarValues();
        listBox.VerticalScrollBarVisibility = ScrollBarVisibility.Visible;
        float widthWithBar = clip.AbsoluteWidth;
        listBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        float widthWithoutBar = clip.AbsoluteWidth;
        widthWithBar.ShouldBeLessThan(widthWithoutBar);
        Place(visual.InnerPanelInstance, placement);

        listBox.Items.Add(new ContainerRuntime
        {
            Width = 0,
            WidthUnits = DimensionUnitType.RelativeToParent,
            Height = 100 * clip.AbsoluteHeight / ((widthWithoutBar + widthWithBar) / 2),
            HeightUnits = DimensionUnitType.PercentageOfOtherDimension,
        });

        visual.VerticalScrollBarInstance!.Visible.ShouldBeTrue();
        clip.AbsoluteWidth.ShouldBe(widthWithBar);

        visual.Width -= 1;
        visual.VerticalScrollBarInstance.Visible.ShouldBeTrue("after a resize");

        listBox.Items.Clear();
        visual.VerticalScrollBarInstance.Visible.ShouldBeFalse();
    }

    [Theory]
    [InlineData(PanelPlacement.Default)]
    [InlineData(PanelPlacement.Rotated)]
    public void HorizontalScrollBar_ShouldStayVisible_WhenContentFitsOnlyAboveTheBar(PanelPlacement placement)
    {
        ScrollViewer viewer = CreateViewer(out ScrollViewerVisual visual);
        GraphicalUiElement clip = visual.ClipContainerInstance;
        ContainerRuntime panel = visual.InnerPanelInstance;
        panel.Width = 0;
        panel.WidthUnits = DimensionUnitType.RelativeToChildren;
        panel.Height = 0;
        panel.HeightUnits = DimensionUnitType.RelativeToParent;
        Place(panel, placement);
        float heightWithoutBar = clip.AbsoluteHeight;
        float heightWithBar = heightWithoutBar - visual.HorizontalScrollBarInstance.AbsoluteHeight;
        ContainerRuntime content = new()
        {
            Height = 0,
            HeightUnits = DimensionUnitType.RelativeToParent,
            Width = 100 * clip.AbsoluteWidth / ((heightWithoutBar + heightWithBar) / 2),
            WidthUnits = DimensionUnitType.PercentageOfOtherDimension,
        };

        viewer.AddChild(content);

        visual.HorizontalScrollBarInstance.Visible.ShouldBeTrue();
        clip.AbsoluteHeight.ShouldBe(heightWithBar);

        visual.Height -= 1;
        visual.HorizontalScrollBarInstance.Visible.ShouldBeTrue("after a resize");

        content.Width /= 2;
        visual.HorizontalScrollBarInstance.Visible.ShouldBeFalse("the content now fits without the bar");
        clip.AbsoluteHeight.ShouldBe(heightWithoutBar - 1);
    }

    // 198 px beside the bar and 114 px without it, in the reported case.
    [Fact]
    public void VerticalScrollBar_ShouldHide_WhenWrappedTextFitsWithoutIt()
    {
        ScrollViewer viewer = CreateViewer(out ScrollViewerVisual visual);
        GraphicalUiElement clip = visual.ClipContainerInstance;
        float widthWithoutBar = clip.AbsoluteWidth;
        TextRuntime text = new() { Width = 0, WidthUnits = DimensionUnitType.RelativeToChildren };
        viewer.AddChild(text);
        string word = "aaaa";
        text.Text = word + " " + word;
        float twoWordsWidth = text.AbsoluteWidth;
        text.WidthUnits = DimensionUnitType.RelativeToParent;
        visual.Width += twoWordsWidth + 1 - widthWithoutBar;
        widthWithoutBar = clip.AbsoluteWidth;
        text.Text = word;
        float lineHeight = text.AbsoluteHeight;
        int lines = (int)(clip.AbsoluteHeight / lineHeight);
        string tooLong = string.Join(" ", Enumerable.Repeat(word, lines * 6));
        string fitsWithoutBar = string.Join(" ", Enumerable.Repeat(word, lines * 2 - 2));

        text.Text = tooLong;
        visual.VerticalScrollBarInstance.Visible.ShouldBeTrue();
        viewer.VerticalScrollBarValue = 20;
        text.Text = fitsWithoutBar;

        visual.VerticalScrollBarInstance.Visible.ShouldBeFalse();
        clip.AbsoluteWidth.ShouldBe(widthWithoutBar);
        text.AbsoluteHeight.ShouldBeLessThanOrEqualTo(clip.AbsoluteHeight);
        visual.InnerPanelInstance.Y.ShouldBe(0);
        viewer.VerticalScrollBarValue.ShouldBe(0);
    }

    [Theory]
    [InlineData(typeof(ScrollViewer))]
    [InlineData(typeof(ItemsControl))]
    [InlineData(typeof(ListBox))]
    public void VerticalScrollBar_ShouldHide_WhenWrappedRowsFitWithoutIt(Type controlType)
    {
        ScrollViewer control = (ScrollViewer)Activator.CreateInstance(controlType)!;
        GraphicalUiElement bar = control.VerticalScrollBar!.Visual;
        GraphicalUiElement clip = control.ClipContainer;
        ContainerRuntime boxes = CreateWrappingBoxes(clip.AbsoluteWidth / 2, 10);
        if (control is ItemsControl itemsControl)
        {
            itemsControl.Items.Add(boxes);
        }
        else
        {
            control.AddChild(boxes);
        }
        int fits = 2 * (int)(clip.AbsoluteHeight / 10);

        SetBoxCount(boxes, fits + 1);
        bar.Visible.ShouldBeTrue();
        SetBoxCount(boxes, fits);
        bar.Visible.ShouldBeFalse();
        SetBoxCount(boxes, fits + 1);
        bar.Visible.ShouldBeTrue("the content no longer fits without the bar");
    }

    // #9739: a hot reload can replace the panel and the bar the viewer decides from.
    [Theory]
    [InlineData(typeof(ScrollViewer))]
    [InlineData(typeof(ListBox))]
    public void VerticalScrollBar_ShouldHide_WhenWrappedRowsFitWithoutIt_AfterAReloadReplacedPanelAndBar(Type controlType)
    {
        ScrollViewer control = (ScrollViewer)Activator.CreateInstance(controlType)!;
        GraphicalUiElement clip = control.ClipContainer;
        ContainerRuntime boxes = CreateWrappingBoxes(clip.AbsoluteWidth / 2, 10);
        if (control is ListBox listBox)
        {
            listBox.Items.Add(boxes);
        }
        else
        {
            control.AddChild(boxes);
        }
        GraphicalUiElement oldPanel = control.InnerPanel;
        GraphicalUiElement oldBar = control.VerticalScrollBar!.Visual;
        ContainerRuntime newPanel = CopyContainer(oldPanel);
        ScrollBarVisual newBar = new();
        Replace(oldPanel, newPanel);
        Replace(oldBar, newBar);

        control.RefreshNamedChildrenAfterReload();

        control.InnerPanel.ShouldBe(newPanel);
        control.VerticalScrollBar!.Visual.ShouldBe(newBar);
        boxes.Parent.ShouldBe(newPanel);
        int fits = 2 * (int)(clip.AbsoluteHeight / 10);
        SetBoxCount(boxes, fits + 1);
        newBar.Visible.ShouldBeTrue();
        SetBoxCount(boxes, fits);
        newBar.Visible.ShouldBeFalse();
        SetBoxCount(boxes, fits + 1);
        newBar.Visible.ShouldBeTrue("the content no longer fits without the bar");
    }

    // #9739: the viewer must also hear layout resuming on a panel and a clip that a hot reload put there.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void VerticalScrollBar_ShouldHide_WhenAReplacedPanelOrClipWasSuspendedForAnEditOfTheSameSize(bool isPanelSuspended)
    {
        ScrollViewer viewer = CreateViewer(out ScrollViewerVisual visual);
        GraphicalUiElement oldPanel = viewer.InnerPanel;
        GraphicalUiElement oldClip = viewer.ClipContainer;
        ContainerRuntime newPanel = CopyContainer(oldPanel);
        ContainerRuntime newClip = CopyContainer(oldClip);
        Replace(oldPanel, newPanel);
        newPanel.Parent = newClip;
        Replace(oldClip, newClip);
        viewer.RefreshNamedChildrenAfterReload();
        viewer.InnerPanel.ShouldBe(newPanel);
        viewer.ClipContainer.ShouldBe(newClip);

        float halfWidth = newClip.AbsoluteWidth / 2;
        ContainerRuntime boxes = CreateWrappingBoxes(halfWidth + 10, 10);
        viewer.AddChild(boxes);
        SetBoxCount(boxes, (int)(newClip.AbsoluteHeight / 10) + 1);
        visual.VerticalScrollBarInstance.Visible.ShouldBeTrue();

        GraphicalUiElement suspended = isPanelSuspended ? newPanel : newClip;
        suspended.SuspendLayout();
        foreach (GraphicalUiElement box in boxes.Children)
        {
            box.Width = halfWidth;
        }
        suspended.ResumeLayout();

        visual.VerticalScrollBarInstance.Visible.ShouldBeFalse();
    }

    private static ContainerRuntime CopyContainer(GraphicalUiElement original) => new()
    {
        X = original.X,
        XUnits = original.XUnits,
        XOrigin = original.XOrigin,
        Y = original.Y,
        YUnits = original.YUnits,
        YOrigin = original.YOrigin,
        Width = original.Width,
        WidthUnits = original.WidthUnits,
        Height = original.Height,
        HeightUnits = original.HeightUnits,
        ChildrenLayout = original.ChildrenLayout,
    };

    private static void Replace(GraphicalUiElement old, GraphicalUiElement replacement)
    {
        GraphicalUiElement parent = (GraphicalUiElement)old.Parent!;
        int index = parent.Children.IndexOf(old);
        replacement.Name = old.Name;
        parent.Children.RemoveAt(index);
        parent.Children.Insert(index, replacement);
    }

    [Fact]
    public void HorizontalScrollBar_ShouldHide_WhenWrappedColumnsFitWithoutIt()
    {
        ScrollViewer viewer = CreateViewer(out ScrollViewerVisual visual);
        GraphicalUiElement clip = visual.ClipContainerInstance;
        ContainerRuntime panel = visual.InnerPanelInstance;
        panel.Width = 0;
        panel.WidthUnits = DimensionUnitType.RelativeToChildren;
        panel.Height = 0;
        panel.HeightUnits = DimensionUnitType.RelativeToParent;
        ContainerRuntime boxes = new()
        {
            Width = 0,
            WidthUnits = DimensionUnitType.RelativeToChildren,
            Height = 0,
            HeightUnits = DimensionUnitType.RelativeToParent,
            ChildrenLayout = ChildrenLayout.TopToBottomStack,
            WrapsChildren = true,
        };
        viewer.AddChild(boxes);
        int fits = 2 * (int)(clip.AbsoluteWidth / 10);
        float boxHeight = clip.AbsoluteHeight / 2;
        for (int i = 0; i < fits + 1; i++)
        {
            boxes.AddChild(new ContainerRuntime { Width = 10, Height = boxHeight });
        }
        visual.HorizontalScrollBarInstance.Visible.ShouldBeTrue();
        viewer.HorizontalScrollBarValue = 5;

        boxes.Children.RemoveAt(0);

        visual.HorizontalScrollBarInstance.Visible.ShouldBeFalse();
        visual.VerticalScrollBarInstance.Visible.ShouldBeFalse();
        panel.X.ShouldBe(0);
    }

    [Fact]
    public void ScrollBars_ShouldBothHide_WhenEachIsNeededOnlyBecauseOfTheOther()
    {
        ScrollViewer viewer = CreateViewer(out ScrollViewerVisual visual);
        GraphicalUiElement clip = visual.ClipContainerInstance;
        visual.InnerPanelInstance.Width = 0;
        visual.InnerPanelInstance.WidthUnits = DimensionUnitType.RelativeToChildren;
        ContainerRuntime content = new() { Width = clip.AbsoluteWidth + 50, Height = clip.AbsoluteHeight + 50 };
        viewer.AddChild(content);
        visual.VerticalScrollBarInstance.Visible.ShouldBeTrue();
        visual.HorizontalScrollBarInstance.Visible.ShouldBeTrue();

        // Each step leaves the content too large for the space beside the other bar.
        content.Width -= 51;
        visual.HorizontalScrollBarInstance.Visible.ShouldBeTrue("the vertical bar still takes width");
        content.Height -= 51;

        visual.VerticalScrollBarInstance.Visible.ShouldBeFalse();
        visual.HorizontalScrollBarInstance.Visible.ShouldBeFalse();
    }

    // The panel keeps its height beside the bar, so it raises no size event.
    [Fact]
    public void VerticalScrollBar_ShouldHide_WhenAnEditChangesOnlyTheHeightWithoutTheBar()
    {
        ScrollViewer viewer = CreateViewer(out ScrollViewerVisual visual);
        GraphicalUiElement clip = visual.ClipContainerInstance;
        ContainerRuntime boxes = CreateWrappingBoxes(clip.AbsoluteWidth, 10);
        viewer.AddChild(boxes);
        int count = (int)(clip.AbsoluteHeight / 10) + 2;
        SetBoxCount(boxes, count);
        visual.VerticalScrollBarInstance.Visible.ShouldBeTrue();
        float panelHeight = visual.InnerPanelInstance.AbsoluteHeight;

        for (int i = 0; i < 4; i++)
        {
            visual.VerticalScrollBarInstance.Visible.ShouldBeTrue();
            visual.InnerPanelInstance.AbsoluteHeight.ShouldBe(panelHeight);
            boxes.Children[i].Width = visual.ClipContainerInstance.AbsoluteWidth / 2 + 2;
        }

        visual.VerticalScrollBarInstance.Visible.ShouldBeFalse();
    }

    [Fact]
    public void ScrollPosition_ShouldBeKept_WhenTheBarIsStillNeeded()
    {
        ScrollViewer viewer = CreateViewer(out ScrollViewerVisual visual);
        GraphicalUiElement clip = visual.ClipContainerInstance;
        ContainerRuntime boxes = CreateWrappingBoxes(clip.AbsoluteWidth / 2, 10);
        viewer.AddChild(boxes);
        int fits = 2 * (int)(clip.AbsoluteHeight / 10);
        SetBoxCount(boxes, fits + 4);
        viewer.ScrollToBottom();
        double value = viewer.VerticalScrollBarValue;
        value.ShouldBeGreaterThan(50);

        boxes.AddChild(new ContainerRuntime { Width = clip.AbsoluteWidth / 2, Height = 10 });

        visual.VerticalScrollBarInstance.Visible.ShouldBeTrue();
        viewer.VerticalScrollBarValue.ShouldBe(value);
        visual.InnerPanelInstance.Y.ShouldBe(-(float)value);
    }

    // Shorter words, still one to a line beside the bar and as wide as before because the first word is the same,
    // but two to a line without it. The text measures the same, so no layout runs at all.
    [Fact]
    public void VerticalScrollBar_ShouldHide_WhenNewTextWrapsToTheSameSizeBesideTheBar()
    {
        ScrollViewer viewer = CreateViewer(out ScrollViewerVisual visual);
        GraphicalUiElement clip = visual.ClipContainerInstance;
        string longWord = new('a', 12);
        string shortWord = new('a', 11);
        TextRuntime text = new() { Text = shortWord + " " + shortWord, Width = 0, WidthUnits = DimensionUnitType.RelativeToChildren };
        viewer.AddChild(text);
        visual.Width += text.AbsoluteWidth + 1 - clip.AbsoluteWidth;
        text.WidthUnits = DimensionUnitType.RelativeToParent;
        int lines = (int)(clip.AbsoluteHeight / text.AbsoluteHeight) + 2;
        text.Text = string.Join(" ", Enumerable.Repeat(longWord, lines));
        visual.VerticalScrollBarInstance.Visible.ShouldBeTrue();
        int panelSizeChanges = 0;
        float panelHeight = visual.InnerPanelInstance.AbsoluteHeight;
        visual.InnerPanelInstance.SizeChanged += (_, _) =>
        {
            if (panelSizeChanges++ == 0)
            {
                visual.VerticalScrollBarInstance.Visible.ShouldBeFalse("the first size change comes from hiding the bar");
            }
        };

        text.Text = longWord + " " + string.Join(" ", Enumerable.Repeat(shortWord, lines - 1));

        visual.VerticalScrollBarInstance.Visible.ShouldBeFalse();
        text.AbsoluteHeight.ShouldBeLessThan(panelHeight);
    }

    // Showing the bar raises events before the clip container has made room for it.
    [Fact]
    public void ClipContainer_ShouldMakeRoomForTheBar_WhenVisibilityChangesFromHiddenToAuto()
    {
        ScrollViewer viewer = CreateViewer(out ScrollViewerVisual visual);
        viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
        visual.Width = 166;
        visual.Height = 126;
        float widthWithoutBar = visual.ClipContainerInstance.AbsoluteWidth;
        ContainerRuntime row = new()
        {
            Width = 0,
            WidthUnits = DimensionUnitType.RelativeToParent,
            Height = 0,
            HeightUnits = DimensionUnitType.RelativeToChildren,
            ChildrenLayout = ChildrenLayout.LeftToRightStack,
        };
        for (int i = 1; i <= 2; i++)
        {
            row.AddChild(new TextRuntime
            {
                Width = i,
                WidthUnits = DimensionUnitType.Ratio,
                Text = "aa aaaaaaaa aaaaa aa aaaaaa a aa a aaaaaaa",
            });
        }
        viewer.AddChild(row);

        viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;

        bool isVisible = visual.VerticalScrollBarInstance.Visible;
        visual.ClipContainerInstance.AbsoluteWidth.ShouldBe(
            isVisible ? widthWithoutBar - visual.VerticalScrollBarInstance.AbsoluteWidth : widthWithoutBar);
        isVisible.ShouldBe(visual.InnerPanelInstance.AbsoluteHeight > visual.ClipContainerInstance.AbsoluteHeight);
    }

    [Fact]
    public void VerticalScrollBar_ShouldHide_WhenOverlappingRowsFitWithoutIt()
    {
        ScrollViewer viewer = CreateViewer(out ScrollViewerVisual visual);
        float clipHeight = visual.ClipContainerInstance.AbsoluteHeight;
        // Each row overlaps half of the one before it, so their heights add up to twice what they take.
        visual.InnerPanelInstance.StackSpacing = -10;
        int rowCount = (int)(clipHeight / 10) - 3;
        for (int i = 0; i < rowCount; i++)
        {
            viewer.AddChild(new ContainerRuntime { Width = 10, Height = 20 });
        }
        ContainerRuntime boxes = CreateWrappingBoxes(visual.ClipContainerInstance.AbsoluteWidth / 2, 10);
        viewer.AddChild(boxes);
        int fits = 2 * (int)((clipHeight - rowCount * 10) / 10);
        SetBoxCount(boxes, fits + 1);
        visual.VerticalScrollBarInstance.Visible.ShouldBeTrue();

        SetBoxCount(boxes, fits);

        visual.VerticalScrollBarInstance.Visible.ShouldBeFalse();
    }

    [Fact]
    public void ScrollBars_ShouldBeRight_AfterAHandlerThrowsWhileMeasuringWithoutTheBar()
    {
        ContainerRuntime root = new() { Width = 500, Height = 500 };
        ScrollViewer throwing = CreateViewer(out ScrollViewerVisual throwingVisual);
        ScrollViewer other = CreateViewer(out ScrollViewerVisual otherVisual);
        root.AddChild(throwingVisual);
        root.AddChild(otherVisual);
        GraphicalUiElement clip = throwingVisual.ClipContainerInstance;
        int fits = 2 * (int)(clip.AbsoluteHeight / 10);
        ContainerRuntime needed = CreateWrappingBoxes(clip.AbsoluteWidth / 2, 10);
        ContainerRuntime fitting = CreateWrappingBoxes(clip.AbsoluteWidth / 2, 10);
        throwing.AddChild(needed);
        other.AddChild(fitting);
        SetBoxCount(needed, fits + 2);
        SetBoxCount(fitting, fits + 1);
        float widthWithBar = clip.AbsoluteWidth;
        bool hasThrown = false;
        clip.SizeChanged += (_, _) =>
        {
            if (!hasThrown && clip.AbsoluteWidth > widthWithBar)
            {
                hasThrown = true;
                throw new InvalidOperationException("from the handler");
            }
        };

        root.SuspendLayout(recursive: true);
        needed.Children.RemoveAt(0);
        fitting.Children.RemoveAt(0);
        Should.Throw<InvalidOperationException>(() => root.ResumeLayout(recursive: true)).Message.ShouldBe("from the handler");
        // The exception ended the resume early, so the rest of it is done here.
        root.ResumeLayout(recursive: true);

        throwingVisual.VerticalScrollBarInstance.Visible.ShouldBeTrue();
        clip.AbsoluteWidth.ShouldBe(widthWithBar);
        otherVisual.VerticalScrollBarInstance.Visible.ShouldBeFalse();
    }

    // One check throwing does not keep the ones queued with it from running.
    [Fact]
    public void ContentWatches_ShouldAllRun_WhenOneThrows()
    {
        ContainerRuntime outer = new();
        ContainerRuntime inner = new() { HeightUnits = DimensionUnitType.RelativeToChildren, WidthUnits = DimensionUnitType.RelativeToChildren };
        ContainerRuntime content = new();
        outer.AddChild(inner);
        inner.AddChild(content);
        int innerChecks = 0;
        outer.WatchContent(() => throw new InvalidOperationException("from the check"));
        inner.WatchContent(() => innerChecks++);

        Should.Throw<InvalidOperationException>(() => content.Width += 1);

        innerChecks.ShouldBe(1);
    }

    [Fact]
    public void VerticalScrollBar_ShouldRaiseVisibleChangedOnlyWhenItEndsUpDifferent()
    {
        ScrollViewer viewer = CreateViewer(out ScrollViewerVisual visual);
        ContainerRuntime boxes = CreateWrappingBoxes(visual.ClipContainerInstance.AbsoluteWidth / 2, 10);
        viewer.AddChild(boxes);
        int fits = 2 * (int)(visual.ClipContainerInstance.AbsoluteHeight / 10);
        SetBoxCount(boxes, fits + 2);
        viewer.VerticalScrollBar!.IsFocused = true;
        List<bool> changes = new();
        int clipChanges = 0;
        visual.VerticalScrollBarInstance.VisibleChanged += (_, _) => changes.Add(visual.VerticalScrollBarInstance.Visible);
        visual.ClipContainerInstance.SizeChanged += (_, _) => clipChanges++;

        SetBoxCount(boxes, fits + 1);
        clipChanges.ShouldBe(2, "the content was measured without the bar");
        changes.ShouldBeEmpty();
        viewer.VerticalScrollBar.IsFocused.ShouldBeTrue();

        SetBoxCount(boxes, fits);
        changes.ShouldBe(new[] { false });
        viewer.VerticalScrollBar.IsFocused.ShouldBeFalse();
    }

    // Both are taller than the viewer at any width the bar could leave, which their own sizes show.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AutoScrollBar_ShouldAddNoLayouts_WhenWrappedContentIsClearlyTallerAtFullWidth(bool isText)
    {
        ScrollViewer viewer = CreateViewer(out ScrollViewerVisual visual);
        visual.Width = 300;
        float viewerHeight = visual.Height;
        TextRuntime text = new() { Width = 0, WidthUnits = DimensionUnitType.RelativeToParent };
        ContainerRuntime boxes = CreateWrappingBoxes(30, 10);
        viewer.AddChild(isText ? text : boxes);
        text.Text = "bbbbb";
        while (visual.InnerPanelInstance.AbsoluteHeight < viewerHeight * 1.5f)
        {
            Append();
        }
        int clipChanges = 0;
        visual.ClipContainerInstance.SizeChanged += (_, _) => clipChanges++;

        for (int i = 0; i < 20; i++)
        {
            Append();
        }

        clipChanges.ShouldBe(0);

        void Append()
        {
            if (isText)
            {
                text.Text += " bbbbb";
            }
            else
            {
                boxes.AddChild(new ContainerRuntime { Width = 30, Height = 10 });
            }
        }
    }

    [Fact]
    public void RemovedVisual_ShouldNotThrow_WhenItsContentChangesOrItIsShown()
    {
        ScrollViewer viewer = CreateViewer(out ScrollViewerVisual visual);
        ContainerRuntime content = new() { Height = 1000 };
        viewer.AddChild(content);

        viewer.Visual = null!;

        Should.NotThrow(() =>
        {
            visual.Visible = false;
            content.Height = 10;
            visual.Visible = true;
        });
    }

    [Fact]
    public void HorizontalScrollBar_ShouldStillRaiseVisibleChanged_AfterAVerticalHandlerThrowsWhenBothHide()
    {
        ScrollViewer viewer = CreateViewer(out ScrollViewerVisual visual, isSizedToWidestChild: true);
        float clipWidth = visual.ClipContainerInstance.AbsoluteWidth;
        float clipHeight = visual.ClipContainerInstance.AbsoluteHeight;
        ContainerRuntime content = new() { Width = clipWidth + 50, Height = clipHeight + 50 };
        viewer.AddChild(content);
        // Too wide only beside the vertical bar, so both bars stay until the height fits.
        content.Width = clipWidth - 1;
        visual.HorizontalScrollBarInstance.Visible.ShouldBeTrue();
        bool hasThrown = false;
        visual.VerticalScrollBarInstance.VisibleChanged += (_, _) =>
        {
            if (!hasThrown)
            {
                hasThrown = true;
                throw new InvalidOperationException("from the handler");
            }
        };
        int horizontalChanges = 0;
        visual.HorizontalScrollBarInstance.VisibleChanged += (_, _) => horizontalChanges++;

        Should.Throw<InvalidOperationException>(() => content.Height = clipHeight - 1);
        horizontalChanges.ShouldBe(1);

        viewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Visible;
        horizontalChanges.ShouldBe(2);
    }

    [Fact]
    public void ClipContainer_ShouldMakeRoomForTheBar_WhenAVisibleChangedHandlerAddsContentAndThrows()
    {
        ScrollViewer viewer = CreateViewer(out ScrollViewerVisual visual);
        ContainerRuntime boxes = CreateWrappingBoxes(visual.ClipContainerInstance.AbsoluteWidth / 2, 10);
        viewer.AddChild(boxes);
        float widthWithoutBar = visual.ClipContainerInstance.AbsoluteWidth;
        int fits = 2 * (int)(visual.ClipContainerInstance.AbsoluteHeight / 10);
        SetBoxCount(boxes, fits + 1);
        visual.VerticalScrollBarInstance.VisibleChanged += (_, _) =>
        {
            SetBoxCount(boxes, fits + 1);
            throw new InvalidOperationException("from the handler");
        };

        Should.Throw<InvalidOperationException>(() => SetBoxCount(boxes, fits));

        visual.VerticalScrollBarInstance.Visible.ShouldBeTrue();
        visual.ClipContainerInstance.AbsoluteWidth.ShouldBeLessThan(widthWithoutBar);
    }

    // The clip container is resized only when the bar first shows, so no layout ran just to measure without it.
    [Theory]
    [InlineData(197)]
    [InlineData(200)]
    [InlineData(203)]
    [InlineData(210)]
    public void TypingOneWrappedText_ShouldNeverLayOutWithoutTheBar(float viewerHeight)
    {
        ScrollViewer viewer = CreateViewer(out ScrollViewerVisual visual);
        visual.Width = 300;
        visual.Height = viewerHeight;
        TextRuntime text = new() { Width = 0, WidthUnits = DimensionUnitType.RelativeToParent };
        viewer.AddChild(text);
        int clipChanges = 0;
        visual.ClipContainerInstance.SizeChanged += (_, _) => clipChanges++;
        StringBuilder typed = new();

        for (int i = 0; i < 400; i++)
        {
            typed.Append(i % 6 == 5 ? ' ' : 'b');
            text.Text = typed.ToString();
        }

        visual.VerticalScrollBarInstance.Visible.ShouldBeTrue();
        clipChanges.ShouldBe(1);
    }

    // Each box overlaps the one before it, so a line holds more boxes than their widths suggest.
    [Fact]
    public void VerticalScrollBar_ShouldHide_WhenWrappedBoxesWithNegativeXFitWithoutIt()
    {
        ScrollViewer viewer = CreateViewer(out ScrollViewerVisual visual);
        ContainerRuntime boxes = CreateWrappingBoxes(33, 10);
        viewer.AddChild(boxes);
        for (int i = 0; i < 47; i++)
        {
            boxes.AddChild(new ContainerRuntime { Width = 33, Height = 10, X = -13 });
        }
        viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
        float heightWithoutBar = visual.InnerPanelInstance.AbsoluteHeight;
        float clipInset = visual.Height - visual.ClipContainerInstance.AbsoluteHeight;
        viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        visual.Height = heightWithoutBar + clipInset - 20;
        visual.VerticalScrollBarInstance.Visible.ShouldBeTrue();

        visual.Height = heightWithoutBar + clipInset;

        visual.VerticalScrollBarInstance.Visible.ShouldBeFalse();
    }

    // The clip container is narrower while the bar is always shown, which says nothing about its size without the bar.
    [Theory]
    [InlineData(ScrollBarVisibility.Visible)]
    [InlineData(ScrollBarVisibility.Hidden)]
    public void VerticalScrollBar_ShouldHide_WhenSetToAutoAndContentFitsOnlyWithoutIt(ScrollBarVisibility before)
    {
        ScrollViewer viewer = CreateViewer(out ScrollViewerVisual visual);
        float boxWidth = visual.ClipContainerInstance.AbsoluteWidth / 2;
        int fits = 2 * (int)(visual.ClipContainerInstance.AbsoluteHeight / 10);
        viewer.VerticalScrollBarVisibility = before;
        ContainerRuntime boxes = CreateWrappingBoxes(boxWidth, 10);
        viewer.AddChild(boxes);
        SetBoxCount(boxes, fits);

        viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        visual.VerticalScrollBarInstance.Visible.ShouldBeFalse();

        SetBoxCount(boxes, fits + 1);
        visual.VerticalScrollBarInstance.Visible.ShouldBeTrue();
        SetBoxCount(boxes, fits);
        visual.VerticalScrollBarInstance.Visible.ShouldBeFalse();
    }

    [Theory]
    [InlineData(ScrollBarVisibility.Auto)]
    [InlineData(ScrollBarVisibility.Hidden)]
    public void VerticalScrollBar_ShouldHide_WhenTheHorizontalBarIsNoLongerAlwaysShown(ScrollBarVisibility after)
    {
        ScrollViewer viewer = CreateViewer(out ScrollViewerVisual visual);
        viewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Visible;
        viewer.AddChild(new ContainerRuntime { Width = 10, Height = visual.ClipContainerInstance.AbsoluteHeight + 5 });
        visual.VerticalScrollBarInstance.Visible.ShouldBeTrue();

        viewer.HorizontalScrollBarVisibility = after;

        visual.VerticalScrollBarInstance.Visible.ShouldBeFalse();
        visual.HorizontalScrollBarInstance.Visible.ShouldBeFalse();
    }

    [Theory]
    [InlineData(ScrollBarVisibility.Visible, ScrollBarVisibility.Auto)]
    [InlineData(ScrollBarVisibility.Visible, ScrollBarVisibility.Hidden)]
    [InlineData(ScrollBarVisibility.Auto, ScrollBarVisibility.Hidden)]
    public void HorizontalScrollBar_ShouldHide_WhenTheVerticalBarIsNoLongerShown(ScrollBarVisibility before, ScrollBarVisibility after)
    {
        ScrollViewer viewer = CreateViewer(out ScrollViewerVisual visual, isSizedToWidestChild: true);
        float clipWidth = visual.ClipContainerInstance.AbsoluteWidth;
        float clipHeight = visual.ClipContainerInstance.AbsoluteHeight;
        viewer.VerticalScrollBarVisibility = before;
        bool isTall = before == ScrollBarVisibility.Auto;
        viewer.AddChild(new ContainerRuntime { Width = clipWidth - 1, Height = isTall ? clipHeight + 50 : 10 });
        visual.HorizontalScrollBarInstance.Visible.ShouldBeTrue();

        viewer.VerticalScrollBarVisibility = after;

        visual.HorizontalScrollBarInstance.Visible.ShouldBeFalse();
        visual.VerticalScrollBarInstance.Visible.ShouldBeFalse();
    }

    // The layouts an outer viewer tries do not each settle the viewers inside it, so nesting adds to the cost.
    [Fact]
    public void NestedViewers_ShouldNotMultiplyLayouts_WhenOneIsEdited()
    {
        const int levels = 3;
        int mostLayouts = 0;
        for (int seed = 0; seed < 12; seed++)
        {
            Random random = new(seed);
            List<ScrollViewerVisual> visuals = new();
            List<ContainerRuntime> boxes = new();
            for (int i = 0; i < levels; i++)
            {
                ScrollViewer viewer = CreateViewer(out ScrollViewerVisual visual);
                visual.Height = 100 + 20 * (levels - i);
                visual.Width = 260;
                if (i > 0)
                {
                    visual.Width = 0;
                    visual.WidthUnits = DimensionUnitType.RelativeToParent;
                    visuals[i - 1].InnerPanelInstance.AddChild(visual);
                }
                ContainerRuntime content = CreateWrappingBoxes(40, 10);
                SetBoxCount(content, 8);
                viewer.AddChild(content);
                visuals.Add(visual);
                boxes.Add(content);
            }

            for (int step = 0; step < 15; step++)
            {
                ContainerRuntime edited = boxes[random.Next(levels)];
                int start = GraphicalUiElement.UpdateLayoutCallCount;
                if (random.Next(5) == 0)
                {
                    visuals[0].Width = random.Next(180, 300);
                }
                else if (random.Next(2) == 0 && edited.Children.Count > 1)
                {
                    edited.Children.RemoveAt(0);
                }
                else
                {
                    SetBoxCount(edited, edited.Children.Count + 4);
                }
                mostLayouts = System.Math.Max(mostLayouts, GraphicalUiElement.UpdateLayoutCallCount - start);
            }
        }

        mostLayouts.ShouldBeLessThan(1000);
    }

    [Fact]
    public void OuterClipContainer_ShouldKeepItsSize_WhenOnlyAFixedSizeInnerViewersContentChanges()
    {
        ScrollViewer outer = CreateViewer(out ScrollViewerVisual outerVisual);
        ScrollViewer inner = CreateViewer(out ScrollViewerVisual innerVisual);
        innerVisual.Height = 50;
        ContainerRuntime outerBoxes = CreateWrappingBoxes(outerVisual.ClipContainerInstance.AbsoluteWidth / 2, 10);
        outer.AddChild(outerBoxes);
        outer.AddChild(inner);
        int fits = 2 * (int)((outerVisual.ClipContainerInstance.AbsoluteHeight - 50) / 10);
        SetBoxCount(outerBoxes, fits + 1);
        outerVisual.VerticalScrollBarInstance.Visible.ShouldBeTrue();
        ContainerRuntime content = new() { Width = 10, Height = 10 };
        inner.AddChild(content);
        int clipChanges = 0;
        outerVisual.ClipContainerInstance.SizeChanged += (_, _) => clipChanges++;

        content.Height = 100;
        innerVisual.VerticalScrollBarInstance.Visible.ShouldBeTrue();
        content.Height = 10;
        innerVisual.VerticalScrollBarInstance.Visible.ShouldBeFalse();

        clipChanges.ShouldBe(0);
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    public void Viewers_ShouldStopSettling_WhenTheirHandlersKeepEditingEachOther(int count, bool isNested)
    {
        ContainerRuntime root = new() { Width = 900, Height = 900 };
        List<ScrollViewerVisual> visuals = new();
        List<ContainerRuntime> boxes = new();
        for (int i = 0; i < count; i++)
        {
            ScrollViewer viewer = CreateViewer(out ScrollViewerVisual visual);
            visual.Height = 80 + 60 * (count - i);
            bool hasInner = isNested && i < count - 1;
            if (isNested && i > 0)
            {
                visual.Width = 0;
                visual.WidthUnits = DimensionUnitType.RelativeToParent;
                visuals[i - 1].InnerPanelInstance.AddChild(visual);
            }
            else
            {
                root.AddChild(visual);
            }
            float left = visual.ClipContainerInstance.AbsoluteHeight - (hasInner ? visual.Height - 60 : 0);
            ContainerRuntime content = CreateWrappingBoxes(visual.ClipContainerInstance.AbsoluteWidth / 2, 10);
            viewer.AddChild(content);
            // One box over fitting, so each viewer has to try without its bar to know.
            SetBoxCount(content, 2 * (int)(left / 10) + (i == 0 ? 2 : 1));
            visuals.Add(visual);
            boxes.Add(content);
        }
        int handlerCalls = 0;
        bool isEditing = true;
        for (int i = 0; i < count; i++)
        {
            ContainerRuntime next = boxes[(i + 1) % count];
            visuals[i].ClipContainerInstance.SizeChanged += (_, _) =>
            {
                handlerCalls++;
                // Ends a runaway before it overflows the stack, so the test fails instead of the test run.
                if (isEditing && handlerCalls < 200)
                {
                    GraphicalUiElement box = next.Children[0];
                    box.Height = box.Height == 10 ? 9 : 10;
                }
            };
        }

        boxes[0].Children.RemoveAt(0);

        handlerCalls.ShouldBeInRange(1, 50);
        isEditing = false;
        for (int i = 0; i < count; i++)
        {
            boxes[i].Children[0].Height = 11;
            boxes[i].Children[0].Height = 10;
        }
        for (int i = 0; i < count; i++)
        {
            bool fitsWithoutTheBar = FitsWithoutTheBar(visuals[i], boxes[i], isNested && i < count - 1 ? visuals[i + 1].AbsoluteHeight : 0);
            visuals[i].VerticalScrollBarInstance.Visible.ShouldBe(!fitsWithoutTheBar);
        }
    }

    private static bool FitsWithoutTheBar(ScrollViewerVisual visual, ContainerRuntime boxes, float innerHeight) =>
        (boxes.Children.Count + 1) / 2 * 10 + innerHeight <= visual.ClipContainerInstance.AbsoluteHeight;

    // Stands for any visual whose bar states change something in the content, such as a themed button's hidden focus
    // indicator. The change comes after the last layout, so its check stays queued.
    [Fact]
    public void Viewer_ShouldStopSettling_WhenEveryBarStateMarksItsContentAsChanged()
    {
        ScrollViewer viewer = CreateViewer(out ScrollViewerVisual visual);
        ContainerRuntime boxes = CreateWrappingBoxes(visual.ClipContainerInstance.AbsoluteWidth / 2, 10);
        viewer.AddChild(boxes);
        int fits = 2 * (int)(visual.ClipContainerInstance.AbsoluteHeight / 10);
        SetBoxCount(boxes, fits + 2);
        int passes = 0;
        foreach (StateSave state in visual.Categories[ScrollViewer.ScrollBarVisibilityCategoryName].States)
        {
            Action applyBarState = state.Apply!;
            bool isWithoutBars = state.Name == "NoScrollBar";
            state.Apply = () =>
            {
                applyBarState();
                passes += isWithoutBars ? 1 : 0;
                // Ends a runaway, so the test fails instead of hanging.
                if (passes < 200)
                {
                    boxes.MarkLayoutInputChanged();
                }
            };
        }

        boxes.Children.RemoveAt(0);

        passes.ShouldBeInRange(1, 3);
        visual.VerticalScrollBarInstance.Visible.ShouldBeTrue();
        boxes.Children.RemoveAt(0);
        visual.VerticalScrollBarInstance.Visible.ShouldBeFalse();
    }

    [Fact]
    public void ContentCheck_ShouldRunAFewTimes_WhenEachRunChangesTheContent()
    {
        ContainerRuntime panel = new();
        ContainerRuntime content = new();
        panel.AddChild(content);
        int checks = 0;
        panel.WatchContent(() =>
        {
            checks++;
            if (checks < 200)
            {
                content.Width += 1;
            }
        });

        content.Height += 1;
        checks.ShouldBe(3);

        content.Height += 1;
        checks.ShouldBe(6);
    }

    // The inner viewer is 76 tall beside the outer bar and 70 without it, since it loses its own bar too.
    [Fact]
    public void VerticalScrollBar_ShouldHide_WhenAContentSizedInnerViewerGetsShorterWithoutIt()
    {
        ScrollViewer outer = CreateViewer(out ScrollViewerVisual outerVisual);
        outerVisual.Height = 200;
        ScrollViewer inner = CreateViewer(out ScrollViewerVisual innerVisual);
        innerVisual.Width = 0;
        innerVisual.WidthUnits = DimensionUnitType.RelativeToParent;
        innerVisual.Height = 0;
        innerVisual.HeightUnits = DimensionUnitType.RelativeToChildren;
        innerVisual.ScrollAndClipContainer.HeightUnits = DimensionUnitType.RelativeToChildren;
        innerVisual.ClipContainerContainer.HeightUnits = DimensionUnitType.RelativeToChildren;
        innerVisual.ClipContainerContainer.Height = 4;
        innerVisual.ClipContainerInstance.HeightUnits = DimensionUnitType.RelativeToChildren;
        innerVisual.ClipContainerInstance.Height = 0;
        innerVisual.ClipContainerInstance.MaxHeight = 76;
        ContainerRuntime boxes = CreateWrappingBoxes(70, 10);
        inner.AddChild(boxes);
        SetBoxCount(boxes, 14);
        ContainerRuntime extra = new() { Width = 10, Height = 150 };
        outer.AddChild(extra);
        outer.AddChild(inner);
        outerVisual.VerticalScrollBarInstance.Visible.ShouldBeTrue();
        innerVisual.VerticalScrollBarInstance.Visible.ShouldBeTrue();

        extra.Height = 122;

        outerVisual.VerticalScrollBarInstance.Visible.ShouldBeFalse();
        innerVisual.VerticalScrollBarInstance.Visible.ShouldBeFalse();
    }

    [Fact]
    public void InnerViewer_ShouldBeSkipped_WhenItsVisualIsTakenAwayWhileTheOuterOneSettles()
    {
        ScrollViewer outer = CreateViewer(out ScrollViewerVisual outerVisual);
        ScrollViewer inner = CreateViewer(out ScrollViewerVisual innerVisual);
        innerVisual.Width = 0;
        innerVisual.WidthUnits = DimensionUnitType.RelativeToParent;
        innerVisual.Height = 60;
        inner.AddChild(new ContainerRuntime { Width = 10, Height = 100 });
        ContainerRuntime boxes = CreateWrappingBoxes(outerVisual.ClipContainerInstance.AbsoluteWidth / 2, 10);
        outer.AddChild(boxes);
        outer.AddChild(inner);
        int fits = 2 * (int)((outerVisual.ClipContainerInstance.AbsoluteHeight - 60) / 10);
        SetBoxCount(boxes, fits + 2);
        int clipChanges = 0;
        outerVisual.ClipContainerInstance.SizeChanged += (_, _) =>
        {
            clipChanges++;
            if (clipChanges == 1)
            {
                inner.Visual = null!;
            }
        };

        Should.NotThrow(() => boxes.Children.RemoveAt(0));

        clipChanges.ShouldBeGreaterThan(0);
        outerVisual.VerticalScrollBarInstance.Visible.ShouldBeTrue();
    }

    // The last thing the loading thread does marks the content without a layout to run the check.
    [Fact]
    public void Viewer_ShouldHideTheBar_WhenItWasBuiltOnAnotherThread()
    {
        ScrollViewerVisual visual = null!;
        ContainerRuntime rows = null!;
        // Loads the viewer's fonts here: raylib creates their textures with OpenGL, which crashes the process on a
        // thread that has no OpenGL context.
        CreateViewer(out _);
        RunOnAnotherThread(() =>
        {
            ScrollViewer viewer = CreateViewer(out visual);
            rows = CreateWrappingBoxes(visual.ClipContainerInstance.AbsoluteWidth / 2, 10);
            viewer.AddChild(rows);
            rows.MarkLayoutInputChanged();
        });
        int fits = 2 * (int)(visual.ClipContainerInstance.AbsoluteHeight / 10);

        SetBoxCount(rows, fits + 1);
        visual.VerticalScrollBarInstance.Visible.ShouldBeTrue();
        SetBoxCount(rows, fits);

        visual.VerticalScrollBarInstance.Visible.ShouldBeFalse();
    }

    [Fact]
    public void ContentCheck_ShouldNotRunOnTheLoadingThread_AfterTheContentWasHandedOver()
    {
        ContainerRuntime panel = new();
        ContainerRuntime content = new();
        panel.AddChild(content);
        int checks = 0;
        panel.WatchContent(() => checks++);

        RunOnAnotherThread(() =>
        {
            content.MarkLayoutInputChanged();
            // Stands for the next thing this pool thread loads.
            new ContainerRuntime().UpdateLayout();
        });

        checks.ShouldBe(0);
        content.Height += 1;
        checks.ShouldBe(1);
    }

    [Fact]
    public void ContentCheck_ShouldRunWithTheNextLayout_WhenTheChangeHadNone()
    {
        ContainerRuntime root = new();
        ContainerRuntime panel = new();
        ContainerRuntime content = new();
        root.AddChild(panel);
        panel.AddChild(content);
        int checks = 0;
        panel.WatchContent(() => checks++);
        content.MarkLayoutInputChanged();
        checks.ShouldBe(0);

        root.UpdateLayout();

        checks.ShouldBe(1);
    }

    private static void RunOnAnotherThread(Action action)
    {
        Exception? exception = null;
        Thread thread = new(() =>
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                exception = e;
            }
        });
        thread.Start();
        thread.Join();
        exception.ShouldBeNull();
    }

    [Fact]
    public void Clone_ShouldNotRunTheSourcesContentCheck()
    {
        ContainerRuntime source = new();
        int checks = 0;
        source.WatchContent(() => checks++);
        GraphicalUiElement clone = source.Clone();
        ContainerRuntime content = new();
        clone.AddChild(content);
        checks = 0;

        content.Height += 1;

        checks.ShouldBe(0);
    }

    [Fact]
    public void ClonedVisual_ShouldSettleItsOwnBar_WhenItGetsItsOwnControl()
    {
        ContainerRuntime root = new() { Width = 120, Height = 100, ChildrenLayout = ChildrenLayout.LeftToRightStack };
        ContainerRuntime clip = new()
        {
            Name = "ClipContainerInstance",
            Width = 1,
            WidthUnits = DimensionUnitType.Ratio,
            Height = 0,
            HeightUnits = DimensionUnitType.RelativeToParent,
        };
        ContainerRuntime panel = new()
        {
            Name = "InnerPanelInstance",
            Width = 0,
            WidthUnits = DimensionUnitType.RelativeToParent,
            Height = 0,
            HeightUnits = DimensionUnitType.RelativeToChildren,
            ChildrenLayout = ChildrenLayout.TopToBottomStack,
        };
        (ContainerRuntime SourceBoxes, GraphicalUiElement SourceBar) = Assemble(root, clip, panel);
        SetBoxCount(SourceBoxes, 21);
        SourceBar.Visible.ShouldBeTrue();
        (ContainerRuntime CloneBoxes, GraphicalUiElement CloneBar) =
            Assemble((ContainerRuntime)root.Clone(), (ContainerRuntime)clip.Clone(), (ContainerRuntime)panel.Clone());

        SetBoxCount(CloneBoxes, 21);
        CloneBar.Visible.ShouldBeTrue();
        SetBoxCount(CloneBoxes, 20);

        CloneBar.Visible.ShouldBeFalse();
        SourceBar.Visible.ShouldBeTrue();

        static (ContainerRuntime Boxes, GraphicalUiElement Bar) Assemble(
            ContainerRuntime root, ContainerRuntime clip, ContainerRuntime panel)
        {
            ScrollBarVisual bar = new() { Name = "VerticalScrollBarInstance", Width = 20, Height = 100 };
            root.AddChild(clip);
            clip.AddChild(panel);
            root.AddChild(bar);
            ScrollViewer viewer = new(root);
            ContainerRuntime boxes = CreateWrappingBoxes(60, 10);
            viewer.AddChild(boxes);
            return (boxes, bar);
        }
    }

    // Each viewer's layouts change the other's size or content.
    [Fact]
    public void NestedViewers_ShouldBothHideTheirBars_WhenContentFitsWithoutThem()
    {
        ScrollViewer outer = CreateViewer(out ScrollViewerVisual outerVisual);
        ScrollViewer inner = CreateViewer(out ScrollViewerVisual innerVisual);
        innerVisual.Width = 0;
        innerVisual.WidthUnits = DimensionUnitType.RelativeToParent;
        innerVisual.Height = 60;
        outer.AddChild(inner);
        ContainerRuntime outerBoxes = CreateWrappingBoxes(outerVisual.ClipContainerInstance.AbsoluteWidth / 2, 10);
        outer.AddChild(outerBoxes);
        ContainerRuntime innerBoxes = CreateWrappingBoxes(innerVisual.ClipContainerInstance.AbsoluteWidth / 2, 10);
        inner.AddChild(innerBoxes);
        int outerFits = 2 * (int)((outerVisual.ClipContainerInstance.AbsoluteHeight - 60) / 10);
        int innerFits = 2 * (int)(innerVisual.ClipContainerInstance.AbsoluteHeight / 10);
        SetBoxCount(outerBoxes, outerFits + 1);
        SetBoxCount(innerBoxes, innerFits + 1);
        outerVisual.VerticalScrollBarInstance.Visible.ShouldBeTrue();
        innerVisual.VerticalScrollBarInstance.Visible.ShouldBeTrue();

        SetBoxCount(innerBoxes, innerFits);
        SetBoxCount(outerBoxes, outerFits);

        outerVisual.VerticalScrollBarInstance.Visible.ShouldBeFalse();
        innerVisual.VerticalScrollBarInstance.Visible.ShouldBeFalse();
    }

    // Neither edit changes the content's size beside the bar.
    [Theory]
    [InlineData(Suspension.FlagThenRootLayout, false)]
    [InlineData(Suspension.FlagThenRootLayout, true)]
    [InlineData(Suspension.AllLayout, true)]
    [InlineData(Suspension.InnerPanel, false)]
    [InlineData(Suspension.InnerPanel, true)]
    [InlineData(Suspension.ClipContainer, false)]
    [InlineData(Suspension.ClipContainer, true)]
    public void VerticalScrollBar_ShouldHide_WhenLayoutWasSuspendedForAnEditOfTheSameSize(Suspension suspension, bool isText)
    {
        ContainerRuntime root = new() { Width = 1000, Height = 1000 };
        ScrollViewer viewer = CreateViewer(out ScrollViewerVisual visual);
        root.AddChild(visual);
        GraphicalUiElement clip = visual.ClipContainerInstance;
        Action edit;
        if (isText)
        {
            string longWord = new('a', 12);
            string shortWord = new('a', 11);
            TextRuntime text = new() { Text = shortWord + " " + shortWord, Width = 0, WidthUnits = DimensionUnitType.RelativeToChildren };
            viewer.AddChild(text);
            visual.Width += text.AbsoluteWidth + 1 - clip.AbsoluteWidth;
            text.WidthUnits = DimensionUnitType.RelativeToParent;
            int lines = (int)(clip.AbsoluteHeight / text.AbsoluteHeight) + 2;
            text.Text = string.Join(" ", Enumerable.Repeat(longWord, lines));
            edit = () => text.Text = longWord + " " + string.Join(" ", Enumerable.Repeat(shortWord, lines - 1));
        }
        else
        {
            float halfWidth = clip.AbsoluteWidth / 2;
            ContainerRuntime boxes = CreateWrappingBoxes(halfWidth + 10, 10);
            viewer.AddChild(boxes);
            SetBoxCount(boxes, (int)(clip.AbsoluteHeight / 10) + 1);
            edit = () =>
            {
                foreach (GraphicalUiElement box in boxes.Children)
                {
                    box.Width = halfWidth;
                }
            };
        }
        visual.VerticalScrollBarInstance.Visible.ShouldBeTrue();

        switch (suspension)
        {
            case Suspension.FlagThenRootLayout:
                GraphicalUiElement.IsAllLayoutSuspended = true;
                edit();
                GraphicalUiElement.IsAllLayoutSuspended = false;
                root.UpdateLayout();
                break;
            case Suspension.AllLayout:
                // What GumService.SuspendLayout and ResumeLayout do; the Skia service has neither.
                GraphicalUiElement.SuspendAllLayout();
                edit();
                GraphicalUiElement.ResumeAllLayout();
                break;
            case Suspension.InnerPanel:
                visual.InnerPanelInstance.SuspendLayout();
                edit();
                visual.InnerPanelInstance.ResumeLayout();
                break;
            case Suspension.ClipContainer:
                clip.SuspendLayout();
                edit();
                clip.ResumeLayout();
                break;
        }

        visual.VerticalScrollBarInstance.Visible.ShouldBeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void VerticalScrollBar_ShouldHideOnceLaidOut_WhenEditedWhileHiddenOrSuspended(bool isSuspended)
    {
        ScrollViewer viewer = CreateViewer(out ScrollViewerVisual visual);
        GraphicalUiElement clip = visual.ClipContainerInstance;
        ContainerRuntime boxes = CreateWrappingBoxes(clip.AbsoluteWidth / 2, 10);
        viewer.AddChild(boxes);
        int fits = 2 * (int)(clip.AbsoluteHeight / 10);
        SetBoxCount(boxes, fits + 1);

        if (isSuspended)
        {
            visual.SuspendLayout(recursive: true);
        }
        else
        {
            visual.Visible = false;
        }
        boxes.Children.RemoveAt(0);
        if (isSuspended)
        {
            visual.ResumeLayout(recursive: true);
        }
        else
        {
            visual.Visible = true;
        }

        visual.VerticalScrollBarInstance.Visible.ShouldBeFalse();
    }

    // The same edit in a viewer whose bar is always Visible is the cost without deciding anything.
    [Fact]
    public void AutoScrollBar_ShouldAddNoLayouts_WhenContentClearlyOverflowsOrNothingChanged()
    {
        (int Edit, int Repeat, int Scroll) always = Measure(ScrollBarVisibility.Visible, count: 100, height: 10);
        Measure(ScrollBarVisibility.Auto, count: 100, height: 10).ShouldBe(always);

        // In doubt: the wrapped content overflows, but could wrap to fewer lines without the bar.
        (int Edit, int Repeat, int Scroll) doubtful = Measure(ScrollBarVisibility.Auto, count: 1, height: null);
        (int Edit, int Repeat, int Scroll) doubtfulAlways = Measure(ScrollBarVisibility.Visible, count: 1, height: null);
        doubtful.Repeat.ShouldBe(doubtfulAlways.Repeat);
        doubtful.Scroll.ShouldBe(doubtfulAlways.Scroll);
        // Hiding the bar and showing it again lays out the 20 or so boxes a few times.
        (doubtful.Edit - doubtfulAlways.Edit).ShouldBeInRange(1, 150);

        static (int Edit, int Repeat, int Scroll) Measure(ScrollBarVisibility visibility, int count, float? height)
        {
            ScrollViewer viewer = CreateViewer(out ScrollViewerVisual visual);
            viewer.VerticalScrollBarVisibility = visibility;
            float boxWidth = visual.ClipContainerInstance.AbsoluteWidth / 2;
            if (visibility == ScrollBarVisibility.Visible)
            {
                boxWidth += visual.VerticalScrollBarInstance.AbsoluteWidth / 2;
            }
            ContainerRuntime boxes = CreateWrappingBoxes(boxWidth, 10);
            viewer.AddChild(boxes);
            if (height == null)
            {
                SetBoxCount(boxes, 2 * (int)(visual.ClipContainerInstance.AbsoluteHeight / 10) + 1);
            }
            else
            {
                for (int i = 0; i < count; i++)
                {
                    viewer.AddChild(new ContainerRuntime { Width = 10, Height = height.Value });
                }
            }
            visual.VerticalScrollBarInstance.Visible.ShouldBeTrue();
            // The rows added before the bar showed are laid out once more by the first edit after it.
            boxes.AddChild(new ContainerRuntime { Width = boxWidth, Height = 10 });
            int start = GraphicalUiElement.UpdateLayoutCallCount;
            boxes.Children.RemoveAt(0);
            int edited = GraphicalUiElement.UpdateLayoutCallCount;
            viewer.UpdateVerticalScrollBarValues();
            int repeated = GraphicalUiElement.UpdateLayoutCallCount;
            viewer.VerticalScrollBarValue = 15;
            int scrolled = GraphicalUiElement.UpdateLayoutCallCount;
            return (edited - start, repeated - edited, scrolled - repeated);
        }
    }

    [Fact]
    public void ScrollBars_ShouldMatchAFreshViewer_AfterRandomEdits()
    {
        for (int seed = 0; seed < 8; seed++)
        {
            Random random = new(seed);
            bool isWide = seed % 3 == 2;
            ScrollViewer viewer = CreateViewer(out ScrollViewerVisual visual, isWide);
            ContainerRuntime panel = visual.InnerPanelInstance;
            StringBuilder log = new($"seed {seed}");
            for (int step = 0; step < 40; step++)
            {
                int index = random.Next(System.Math.Max(1, panel.Children.Count));
                GraphicalUiElement? child = index < panel.Children.Count ? panel.Children[index] : null;
                int edit = random.Next(9);
                log.Append(", ").Append(edit);
                switch (edit)
                {
                    case 0:
                    case 1:
                        if (panel.Children.Count < 6)
                        {
                            viewer.AddChild(CreateRandomContent(random, isWide));
                        }
                        break;
                    case 2:
                        child?.Parent!.Children.Remove(child);
                        break;
                    case 3:
                        visual.Width = random.Next(90, 180);
                        break;
                    case 4:
                        visual.Height = random.Next(80, 200);
                        break;
                    case 5:
                    case 6:
                        if (child is TextRuntime text)
                        {
                            text.Text = RandomText(random);
                        }
                        else if (child != null)
                        {
                            child.Height = random.Next(5, 120);
                        }
                        break;
                    case 7:
                        viewer.VerticalScrollBarValue = random.Next(100);
                        viewer.HorizontalScrollBarValue = random.Next(100);
                        break;
                    case 8:
                        if (child != null)
                        {
                            child.Visible = !child.Visible;
                        }
                        break;
                }

                ScrollViewer fresh = CreateViewer(out ScrollViewerVisual freshVisual, isWide);
                freshVisual.Width = visual.Width;
                freshVisual.Height = visual.Height;
                foreach (GraphicalUiElement source in panel.Children)
                {
                    GraphicalUiElement copy = source is TextRuntime sourceText
                        ? new TextRuntime { Text = sourceText.Text }
                        : new ContainerRuntime();
                    copy.WidthUnits = source.WidthUnits;
                    copy.Width = source.Width;
                    copy.HeightUnits = source.HeightUnits;
                    copy.Height = source.Height;
                    copy.Visible = source.Visible;
                    fresh.AddChild(copy);
                }
                Describe(visual).ShouldBe(Describe(freshVisual), log.ToString());
            }
        }

        static string Describe(ScrollViewerVisual visual) =>
            $"vertical {visual.VerticalScrollBarInstance.Visible}, horizontal {visual.HorizontalScrollBarInstance.Visible}, " +
            $"clip {visual.ClipContainerInstance.AbsoluteWidth}x{visual.ClipContainerInstance.AbsoluteHeight}, " +
            $"panel {visual.InnerPanelInstance.AbsoluteWidth}x{visual.InnerPanelInstance.AbsoluteHeight}";
    }

    private static GraphicalUiElement CreateRandomContent(Random random, bool isWide)
    {
        if (!isWide && random.Next(3) > 0)
        {
            return new TextRuntime
            {
                Width = 0,
                WidthUnits = DimensionUnitType.RelativeToParent,
                Text = RandomText(random),
            };
        }
        return new ContainerRuntime
        {
            Width = isWide ? random.Next(20, 180) : 20,
            Height = random.Next(5, 120),
        };
    }

    private static string RandomText(Random random) =>
        string.Join(" ", Enumerable.Range(0, random.Next(1, 14)).Select(_ => new string('a', random.Next(1, 9))));

    private static ContainerRuntime CreateWrappingBoxes(float boxWidth, float boxHeight)
    {
        ContainerRuntime boxes = new()
        {
            Width = 0,
            WidthUnits = DimensionUnitType.RelativeToParent,
            Height = 0,
            HeightUnits = DimensionUnitType.RelativeToChildren,
            ChildrenLayout = ChildrenLayout.LeftToRightStack,
            WrapsChildren = true,
        };
        boxes.AddChild(new ContainerRuntime { Width = boxWidth, Height = boxHeight });
        return boxes;
    }

    private static void SetBoxCount(ContainerRuntime boxes, int count)
    {
        while (boxes.Children.Count > count)
        {
            boxes.Children.RemoveAt(boxes.Children.Count - 1);
        }
        while (boxes.Children.Count < count)
        {
            boxes.AddChild(new ContainerRuntime { Width = boxes.Children[0].Width, Height = boxes.Children[0].Height });
        }
    }

    private static ScrollViewer CreateViewer(out ScrollViewerVisual visual, bool isSizedToWidestChild = false)
    {
        visual = new ScrollViewerVisual(tryCreateFormsObject: false);
        FailOnEndlessUpdate(visual.InnerPanelInstance);
        if (isSizedToWidestChild)
        {
            visual.InnerPanelInstance.WidthUnits = DimensionUnitType.RelativeToChildren;
        }
        ScrollViewer viewer = new(visual);
        viewer.UpdateVerticalScrollBarValues();
        visual.VerticalScrollBarInstance.Visible.ShouldBeFalse();
        visual.HorizontalScrollBarInstance.Visible.ShouldBeFalse();
        return viewer;
    }

    // Called before the control subscribes, so an endless update fails the test instead of killing the test host.
    private static void FailOnEndlessUpdate(GraphicalUiElement panel) =>
        panel.PositionChanged += static (_, _) => RuntimeHelpers.EnsureSufficientExecutionStack();

    private static void Place(GraphicalUiElement panel, PanelPlacement placement)
    {
        switch (placement)
        {
            case PanelPlacement.Rotated:
                panel.Rotation = 180;
                break;
            case PanelPlacement.CenterOrigin:
                panel.XOrigin = HorizontalAlignment.Center;
                break;
            case PanelPlacement.RightOrigin:
                panel.XOrigin = HorizontalAlignment.Right;
                break;
        }
    }
}
