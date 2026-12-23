using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.Forms.DefaultVisuals.V3;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.Runtime.CompilerServices;
using Xunit;

namespace MonoGameGum.Tests.Forms;

// Linked into the raylib and Skia test projects.
public class ScrollViewerAutoBarTests : BaseTestClass
{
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

    private static ScrollViewer CreateViewer(out ScrollViewerVisual visual)
    {
        visual = new ScrollViewerVisual(tryCreateFormsObject: false);
        FailOnEndlessUpdate(visual.InnerPanelInstance);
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
