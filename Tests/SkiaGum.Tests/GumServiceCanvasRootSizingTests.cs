using Gum;
using Gum.Wireframe;
using Shouldly;
using SkiaSharp;

namespace SkiaGum.Tests;

/// <summary>
/// Root, PopupRoot and ModalRoot follow a canvas size change as soon as it is made, not at the next
/// Update, so a frame drawn between the change and Update uses the new size (#9445).
/// </summary>
public class GumServiceCanvasRootSizingTests : BaseTestClass
{
    [Fact]
    public void CanvasWidthAndHeight_SetAfterUpdate_ResizesRootPopupRootAndModalRootImmediately()
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));
        GumService.Default.Initialize(surface.Canvas, 200, 100);
        GumService.Default.Update(0);

        GumService.Default.CanvasWidth = 320;
        GumService.Default.CanvasHeight = 240;

        AssertRootsSized(320, 240);
    }

    [Fact]
    public void HandleResize_AfterUpdate_ResizesRootPopupRootAndModalRootImmediately()
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));
        GumService.Default.Initialize(surface.Canvas, 200, 100);
        GumService.Default.Update(0);

        GumService.Default.HandleResize(640, 480);

        AssertRootsSized(640, 480);
    }

    private static void AssertRootsSized(float width, float height)
    {
        foreach (InteractiveGue root in new[] { GumService.Default.Root, GumService.Default.PopupRoot, GumService.Default.ModalRoot })
        {
            root.AbsoluteWidth.ShouldBe(width, root.Name);
            root.AbsoluteHeight.ShouldBe(height, root.Name);
        }
    }
}
