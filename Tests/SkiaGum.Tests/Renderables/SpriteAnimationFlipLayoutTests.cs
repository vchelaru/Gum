using Gum;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Graphics.Animation;
using Gum.Wireframe;
using RenderingLibrary;
using Shouldly;
using SkiaSharp;

namespace SkiaGum.Tests.Renderables;

/// <summary>
/// A frame's flips change only how the Skia sprite draws, never the source size layout reads, as on
/// MonoGame and raylib (#8905).
/// </summary>
public class SpriteAnimationFlipLayoutTests
{
    public SpriteAnimationFlipLayoutTests()
    {
        GraphicalUiElement.SetPropertyOnRenderable = CustomSetPropertyOnRenderable.SetPropertyOnRenderable;
    }

    // An 8x4 texture: the left half red, the right half green.
    private static SKBitmap CreateHalvesTexture()
    {
        SKBitmap texture = new(8, 4);
        for (int y = 0; y < 4; y++)
        {
            for (int x = 0; x < 8; x++)
            {
                texture.SetPixel(x, y, x < 4 ? SKColors.Red : SKColors.Lime);
            }
        }
        return texture;
    }

    private static SpriteRuntime CreateSprite(SKBitmap texture, bool flipHorizontal, bool flipVertical, bool flipDiagonal = false)
    {
        AnimationChain chain = new() { Name = "c" };
        chain.Add(new AnimationFrame
        {
            FrameLength = 1f,
            Texture = texture,
            RightCoordinate = 1f,
            BottomCoordinate = 1f,
            FlipHorizontal = flipHorizontal,
            FlipVertical = flipVertical,
            FlipDiagonal = flipDiagonal,
        });

        SpriteRuntime sprite = new()
        {
            X = 10,
            Y = 10,
            Width = 100,
            Height = 100,
            WidthUnits = DimensionUnitType.PercentageOfSourceFile,
            HeightUnits = DimensionUnitType.PercentageOfSourceFile,
        };
        sprite.AnimationChains = new AnimationChainList { chain };
        sprite.CurrentChainName = "c";
        sprite.Animate = true;
        sprite.AnimateSelf(0.0);
        return sprite;
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public void Layout_FlippedFrame_PercentageOfSourceFile_UsesPositiveSourceSize(bool flipHorizontal, bool flipVertical, bool flipDiagonal)
    {
        using SKBitmap texture = CreateHalvesTexture();
        SpriteRuntime sprite = CreateSprite(texture, flipHorizontal, flipVertical, flipDiagonal);

        sprite.UpdateLayout();

        sprite.GetAbsoluteWidth().ShouldBe(8);
        sprite.GetAbsoluteHeight().ShouldBe(4);
    }

    [Fact]
    public void Layout_FlippedFrame_MaintainFileAspectRatio_UsesPositiveSourceSize()
    {
        using SKBitmap texture = CreateHalvesTexture();
        SpriteRuntime sprite = CreateSprite(texture, flipHorizontal: true, flipVertical: false);
        sprite.WidthUnits = DimensionUnitType.Absolute;
        sprite.Width = 16;
        sprite.HeightUnits = DimensionUnitType.MaintainFileAspectRatio;

        sprite.UpdateLayout();

        sprite.GetAbsoluteHeight().ShouldBe(8);
    }

    [Fact]
    public void Layout_FlippedFrame_PercentageOfOtherDimension_UsesPositiveSourceSize()
    {
        using SKBitmap texture = CreateHalvesTexture();
        SpriteRuntime sprite = CreateSprite(texture, flipHorizontal: true, flipVertical: false);
        sprite.HeightUnits = DimensionUnitType.PercentageOfOtherDimension;

        sprite.UpdateLayout();

        sprite.GetAbsoluteHeight().ShouldBe(8);
    }

    [Fact]
    public void ApplyAnimationFrame_FlippedFrame_SetsRenderableFlipsAndPositiveSourceRectangle()
    {
        using SKBitmap texture = CreateHalvesTexture();
        SpriteRuntime sprite = CreateSprite(texture, flipHorizontal: true, flipVertical: true);
        SkiaGum.Renderables.Sprite renderable = (SkiaGum.Renderables.Sprite)sprite.RenderableComponent;

        renderable.FlipHorizontal.ShouldBeTrue();
        renderable.FlipVertical.ShouldBeTrue();
        renderable.SourceRectangle.ShouldBe(new System.Drawing.Rectangle(0, 0, 8, 4));
    }

    [Fact]
    public void Render_FlippedFrame_PercentageOfSourceFile_DrawsMirroredInsidePositiveBounds()
    {
        using SKBitmap texture = CreateHalvesTexture();
        using SKSurface surface = SKSurface.Create(new SKImageInfo(64, 64));
        GumService.Default.Initialize(surface.Canvas, 64, 64);

        SpriteRuntime sprite = CreateSprite(texture, flipHorizontal: true, flipVertical: false);
        sprite.Width = 400;
        sprite.Height = 400;
        GumService.Default.Root.Children.Add(sprite);

        GumService.Default.Draw();

        using SKImage image = surface.Snapshot();
        using SKBitmap pixels = SKBitmap.FromImage(image);

        // The sprite covers x 10..42, y 10..26; flipped, green is on the left and red on the right.
        pixels.GetPixel(15, 18).ShouldBe(SKColors.Lime);
        pixels.GetPixel(37, 18).ShouldBe(SKColors.Red);
        pixels.GetPixel(5, 18).Alpha.ShouldBe((byte)0);
        pixels.GetPixel(47, 18).Alpha.ShouldBe((byte)0);
    }
}
