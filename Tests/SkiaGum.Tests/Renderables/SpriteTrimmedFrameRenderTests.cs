using Gum;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Graphics.Animation;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using SkiaSharp;

namespace SkiaGum.Tests.Renderables;

/// <summary>
/// A trimmed atlas frame (#8876) lays out at its original size and draws its packed pixels at the trim
/// offset inside the box, as on MonoGame.
/// </summary>
public class SpriteTrimmedFrameRenderTests
{
    public SpriteTrimmedFrameRenderTests()
    {
        GraphicalUiElement.SetPropertyOnRenderable = CustomSetPropertyOnRenderable.SetPropertyOnRenderable;
    }

    // The frame was 8x8 texels; its packed 4x2 red pixels sat 1 texel in and 3 down. At 200% of the
    // source the box is 16x16 and the packed pixels cover 8x4 pixels starting 2 in and 6 down.
    private static SKBitmap Render(bool flipHorizontal, float rotation, bool centerOrigin, float x, float y)
    {
        using SKBitmap texture = new(4, 2);
        using SKCanvas fill = new(texture);
        fill.Clear(SKColors.Red);

        AnimationChain chain = new() { Name = "c" };
        chain.Add(new AnimationFrame
        {
            FrameLength = 1f,
            Texture = texture,
            RightCoordinate = 1f,
            BottomCoordinate = 1f,
            FlipHorizontal = flipHorizontal,
            OriginalWidth = 8,
            OriginalHeight = 8,
            TrimX = 1,
            TrimY = 3,
        });

        using SKSurface surface = SKSurface.Create(new SKImageInfo(64, 64));
        GumService.Default.Initialize(surface.Canvas, 64, 64);

        SpriteRuntime sprite = new()
        {
            X = x,
            Y = y,
            WidthUnits = DimensionUnitType.PercentageOfSourceFile,
            HeightUnits = DimensionUnitType.PercentageOfSourceFile,
            Width = 200,
            Height = 200,
            Rotation = rotation,
        };
        if (centerOrigin)
        {
            sprite.XOrigin = HorizontalAlignment.Center;
            sprite.YOrigin = VerticalAlignment.Center;
        }
        sprite.AnimationChains = new AnimationChainList { chain };
        sprite.CurrentChainName = "c";
        GumService.Default.Root.Children.Add(sprite);
        GumService.Default.Root.UpdateLayout();

        sprite.GetAbsoluteWidth().ShouldBe(16);
        sprite.GetAbsoluteHeight().ShouldBe(16);

        GumService.Default.Draw();

        using SKImage image = surface.Snapshot();
        return SKBitmap.FromImage(image);
    }

    [Fact]
    public void Render_TrimmedFrame_DrawsPackedPixelsAtTheScaledTrimOffset()
    {
        using SKBitmap pixels = Render(flipHorizontal: false, rotation: 0, centerOrigin: false, x: 10, y: 10);

        // The box covers x 10..26, y 10..26; the packed pixels x 12..20, y 16..20.
        pixels.GetPixel(13, 17).ShouldBe(SKColors.Red);
        pixels.GetPixel(19, 19).ShouldBe(SKColors.Red);
        pixels.GetPixel(11, 17).Alpha.ShouldBe((byte)0);
        pixels.GetPixel(21, 17).Alpha.ShouldBe((byte)0);
        pixels.GetPixel(15, 12).Alpha.ShouldBe((byte)0);
    }

    [Fact]
    public void Render_TrimmedFrameFlippedHorizontally_MirrorsTheOffsetWithinTheFrame()
    {
        using SKBitmap pixels = Render(flipHorizontal: true, rotation: 0, centerOrigin: false, x: 10, y: 10);

        // Mirrored, the packed pixels sit 8 - 1 - 4 = 3 texels in: x 16..24.
        pixels.GetPixel(13, 17).Alpha.ShouldBe((byte)0);
        pixels.GetPixel(23, 17).ShouldBe(SKColors.Red);
    }

    [Fact]
    public void Render_TrimmedFrameRotatedAboutItsCenter_TurnsWithTheBox()
    {
        using SKBitmap pixels = Render(flipHorizontal: false, rotation: 90, centerOrigin: true, x: 32, y: 32);

        // Turned 90 degrees counter-clockwise about (32, 32), a point (lx, ly) of the box lands at
        // (32 + ly - 8, 32 - (lx - 8)), so the packed pixels (lx 2..10, ly 6..10) cover x 30..34, y 30..38.
        pixels.GetPixel(32, 36).ShouldBe(SKColors.Red);
        pixels.GetPixel(32, 27).Alpha.ShouldBe((byte)0);
        pixels.GetPixel(26, 34).Alpha.ShouldBe((byte)0);
    }
}
