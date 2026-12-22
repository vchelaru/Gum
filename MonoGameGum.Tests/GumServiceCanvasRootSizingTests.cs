using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Wireframe;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests;

/// <summary>
/// Root, PopupRoot and ModalRoot follow a canvas size change as soon as it is made, not at the next
/// Update, so a frame drawn between the change and Update uses the new size (#9445).
/// </summary>
public class GumServiceCanvasRootSizingTests : BaseTestClass
{
    [Fact]
    public void CanvasWidthAndHeight_Set_ResizesRootPopupRootAndModalRootImmediately()
    {
        Gum.GumService gum = Gum.GumService.Default;
        gum.Root.UpdateLayout();

        gum.CanvasWidth = 960;
        gum.CanvasHeight = 540;

        gum.Root.AbsoluteWidth.ShouldBe(960);
        gum.Root.AbsoluteHeight.ShouldBe(540);
        gum.PopupRoot.AbsoluteWidth.ShouldBe(960);
        gum.PopupRoot.AbsoluteHeight.ShouldBe(540);
        gum.ModalRoot.AbsoluteWidth.ShouldBe(960);
        gum.ModalRoot.AbsoluteHeight.ShouldBe(540);
    }

    [Fact]
    public void CanvasWidth_Set_LaysOutChildAnchoredToRootBottomRight()
    {
        Gum.GumService gum = Gum.GumService.Default;
        RectangleRuntime corner = new RectangleRuntime
        {
            Width = 40,
            Height = 40,
            XUnits = Gum.Converters.GeneralUnitType.PixelsFromLarge,
            XOrigin = RenderingLibrary.Graphics.HorizontalAlignment.Right,
            YUnits = Gum.Converters.GeneralUnitType.PixelsFromLarge,
            YOrigin = RenderingLibrary.Graphics.VerticalAlignment.Bottom,
        };
        gum.Root.Children.Add(corner);
        try
        {
            gum.CanvasWidth = 960;
            gum.CanvasHeight = 540;

            corner.AbsoluteRight.ShouldBe(960);
            corner.AbsoluteBottom.ShouldBe(540);
        }
        finally
        {
            gum.Root.Children.Remove(corner);
        }
    }

    [Fact]
    public void CanvasWidth_Set_ResizesAdditionalPopupRootPairs()
    {
        ContainerRuntime popupRoot = new ContainerRuntime();
        ContainerRuntime modalRoot = new ContainerRuntime();
        FrameworkElement.AdditionalPopupRootPairs.Add((popupRoot, modalRoot));
        try
        {
            Gum.GumService.Default.CanvasWidth = 960;
            Gum.GumService.Default.CanvasHeight = 540;

            popupRoot.AbsoluteWidth.ShouldBe(960);
            modalRoot.AbsoluteHeight.ShouldBe(540);
        }
        finally
        {
            FrameworkElement.AdditionalPopupRootPairs.Remove((popupRoot, modalRoot));
        }
    }
}
