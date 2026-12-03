using Gum;
using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.Wireframe;
using Shouldly;
using SkiaGum.Renderables;
using SkiaSharp;

namespace SkiaGum.Tests.Renderables;

/// <summary>
/// A Forms <see cref="Image"/> with a <see cref="Image.FillAmount"/> below 1 draws only its filled part
/// through the real renderer, while keeping its full size.
/// </summary>
public class ImageFillDrawTests : IDisposable
{
    private readonly SKSurface _surface;
    private readonly SKFilterMode _savedFilter = global::RenderingLibrary.Graphics.Renderer.TextureFilter;

    public ImageFillDrawTests()
    {
        GraphicalUiElement.SetPropertyOnRenderable = CustomSetPropertyOnRenderable.SetPropertyOnRenderable;
        _surface = SKSurface.Create(new SKImageInfo(16, 8));
        GumService.Default.Initialize(_surface.Canvas, 16, 8);
        global::RenderingLibrary.Graphics.Renderer.TextureFilter = SKFilterMode.Nearest;
    }

    public void Dispose()
    {
        GumService.Default.Root.Children.Clear();
        _surface.Dispose();
        global::RenderingLibrary.Graphics.Renderer.TextureFilter = _savedFilter;
    }

    [Theory]
    [InlineData(ImageFillMode.LeftToRight, 2, 4, 13, 4)]
    [InlineData(ImageFillMode.RightToLeft, 13, 4, 2, 4)]
    [InlineData(ImageFillMode.TopToBottom, 8, 1, 8, 6)]
    [InlineData(ImageFillMode.BottomToTop, 8, 6, 8, 1)]
    public void Draw_HalfFilledImage_DrawsOnlyTheFilledHalf(ImageFillMode mode, int filledX, int filledY, int emptyX, int emptyY)
    {
        using SKBitmap red = new(4, 4);
        red.Erase(SKColors.Red);
        Image image = new();
        ((Sprite)image.Visual.RenderableComponent).Texture = red;
        image.Visual.Width = 16;
        image.Visual.Height = 8;
        image.Visual.WidthUnits = DimensionUnitType.Absolute;
        image.Visual.HeightUnits = DimensionUnitType.Absolute;
        image.FillMode = mode;
        image.FillAmount = .5f;
        GumService.Default.Root.Children.Add(image.Visual);

        GumService.Default.Draw();

        using SKImage snapshot = _surface.Snapshot();
        using SKBitmap drawn = SKBitmap.FromImage(snapshot);
        drawn.GetPixel(filledX, filledY).ShouldBe(SKColors.Red);
        drawn.GetPixel(emptyX, emptyY).Alpha.ShouldBe((byte)0);
        image.Visual.GetAbsoluteWidth().ShouldBe(16);
    }
}
