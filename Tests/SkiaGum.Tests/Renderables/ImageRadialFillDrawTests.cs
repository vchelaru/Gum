using Gum;
using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Wireframe;
using Shouldly;
using SkiaGum.Renderables;
using SkiaSharp;

namespace SkiaGum.Tests.Renderables;

/// <summary>
/// Issue #7060: a Forms <see cref="Image"/> with <see cref="ImageFillMode.Radial"/> draws only the wedge
/// swept clockwise from the top. The image is 100x100 at (20, 20), so its center is (70, 70).
/// </summary>
public class ImageRadialFillDrawTests : IDisposable
{
    private const int Size = 160;
    private readonly SKSurface _surface;
    private readonly SKFilterMode _savedFilter = global::RenderingLibrary.Graphics.Renderer.TextureFilter;

    public ImageRadialFillDrawTests()
    {
        GraphicalUiElement.SetPropertyOnRenderable = CustomSetPropertyOnRenderable.SetPropertyOnRenderable;
        _surface = SKSurface.Create(new SKImageInfo(Size, Size));
        GumService.Default.Initialize(_surface.Canvas, Size, Size);
        global::RenderingLibrary.Graphics.Renderer.TextureFilter = SKFilterMode.Nearest;
    }

    public void Dispose()
    {
        GumService.Default.Root.Children.Clear();
        _surface.Dispose();
        global::RenderingLibrary.Graphics.Renderer.TextureFilter = _savedFilter;
    }

    [Theory]
    [InlineData(0f, false, false, false, false)]
    [InlineData(.25f, true, false, false, false)]
    [InlineData(.5f, true, true, false, false)]
    [InlineData(1f, true, true, true, true)]
    public void Draw_Radial_DrawsTheSweptQuarters(float fillAmount, bool topRight, bool bottomRight, bool bottomLeft, bool topLeft)
    {
        using SKBitmap drawn = Draw(fillAmount, isParentFlipped: false);

        IsDrawn(drawn, 95, 45).ShouldBe(topRight);
        IsDrawn(drawn, 95, 95).ShouldBe(bottomRight);
        IsDrawn(drawn, 45, 95).ShouldBe(bottomLeft);
        IsDrawn(drawn, 45, 45).ShouldBe(topLeft);
    }

    [Fact]
    public void Draw_RadialAtAnEighth_CutsTheQuarterAlongTheHand()
    {
        using SKBitmap drawn = Draw(.125f, isParentFlipped: false);

        // 14 degrees clockwise from the top: swept. 77 degrees: not yet.
        IsDrawn(drawn, 80, 30).ShouldBeTrue();
        IsDrawn(drawn, 115, 60).ShouldBeFalse();
    }

    [Fact]
    public void Draw_RadialUnderFlippedParent_ShowsTheSameTexelsAsTheUnfilledImage()
    {
        using SKBitmap whole = Draw(1, isParentFlipped: true);
        using SKBitmap half = Draw(.5f, isParentFlipped: true);

        half.GetPixel(110, 70).ShouldBe(whole.GetPixel(110, 70));
        IsDrawn(half, 110, 70).ShouldBeTrue();
        IsDrawn(half, 45, 70).ShouldBeFalse();
    }

    private static bool IsDrawn(SKBitmap bitmap, int x, int y) => bitmap.GetPixel(x, y).Alpha > 128;

    private SKBitmap Draw(float fillAmount, bool isParentFlipped)
    {
        GumService.Default.Root.Children.Clear();
        _surface.Canvas.Clear(SKColors.Transparent);

        // Left half red, right half blue.
        using SKBitmap texture = new(4, 4);
        texture.Erase(SKColors.Blue);
        for (int y = 0; y < 4; y++)
        {
            texture.SetPixel(0, y, SKColors.Red);
            texture.SetPixel(1, y, SKColors.Red);
        }

        ContainerRuntime parent = new()
        {
            X = 20,
            Y = 20,
            Width = 100,
            Height = 100,
            FlipHorizontal = isParentFlipped,
        };
        GumService.Default.Root.Children.Add(parent);

        Image image = new();
        ((Sprite)image.Visual.RenderableComponent!).Texture = texture;
        image.Visual.Width = 100;
        image.Visual.Height = 100;
        image.Visual.WidthUnits = DimensionUnitType.Absolute;
        image.Visual.HeightUnits = DimensionUnitType.Absolute;
        image.FillMode = ImageFillMode.Radial;
        image.FillAmount = fillAmount;
        parent.Children.Add(image.Visual);

        GumService.Default.Draw();

        using SKImage snapshot = _surface.Snapshot();
        return SKBitmap.FromImage(snapshot);
    }
}
