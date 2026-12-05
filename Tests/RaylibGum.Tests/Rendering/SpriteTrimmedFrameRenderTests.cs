using RaylibGum.Tests.Helpers;
using Gum.DataTypes;
using Gum.Graphics.Animation;
using Gum.GueDeriving;
using Raylib_cs;
using RenderingLibrary.Graphics;
using Shouldly;
using static Raylib_cs.Raylib;

namespace RaylibGum.Tests.Rendering;

/// <summary>
/// A trimmed atlas frame (#8876) lays out at its original size and draws its packed pixels at the trim
/// offset inside the box, as on MonoGame. Renders into an <see cref="ContainerRuntime.IsRenderTarget"/>
/// container so the baked texture can be sampled, like <see cref="SpriteAnimationOffsetTests"/>.
/// </summary>
public class SpriteTrimmedFrameRenderTests : BaseTestClass
{
    private static readonly Color PureRed = new((byte)255, (byte)0, (byte)0, (byte)255);

    // The frame was 8x8 texels; its packed 4x2 red pixels sat 1 texel in and 3 down. At 200% of the
    // source the box is 16x16 and the packed pixels cover 8x4 pixels starting 2 in and 6 down.
    private static RenderTexture2D Render(bool flipHorizontal, float rotation, bool centerOrigin, float x, float y)
    {
        Image image = GenImageColor(4, 2, PureRed);
        Texture2D texture = LoadTextureFromImage(image);
        UnloadImage(image);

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

        ContainerRuntime container = new();
        container.Width = 64;
        container.Height = 64;
        container.IsRenderTarget = true;

        SpriteRuntime sprite = new();
        sprite.X = x;
        sprite.Y = y;
        if (centerOrigin)
        {
            sprite.XOrigin = HorizontalAlignment.Center;
            sprite.YOrigin = VerticalAlignment.Center;
        }
        sprite.WidthUnits = DimensionUnitType.PercentageOfSourceFile;
        sprite.HeightUnits = DimensionUnitType.PercentageOfSourceFile;
        sprite.Width = 200;
        sprite.Height = 200;
        sprite.Rotation = rotation;
        sprite.AnimationChains = new AnimationChainList { chain };
        sprite.CurrentChainName = "c";
        container.Children.Add(sprite);

        Gum.GumService.Default.Root.Children.Add(container);
        Gum.GumService.Default.Root.UpdateLayout();

        sprite.GetAbsoluteWidth().ShouldBe(16);
        sprite.GetAbsoluteHeight().ShouldBe(16);

        BeginDrawing();
        Gum.GumService.Default.Draw();
        EndDrawing();

        return Renderer.Self.TryGetBakedRenderTargetFor(container)!.Value;
    }

    [Fact]
    public void Render_TrimmedFrame_DrawsPackedPixelsAtTheScaledTrimOffset()
    {
        RenderTexture2D target = Render(flipHorizontal: false, rotation: 0, centerOrigin: false, x: 10, y: 10);

        // The box covers x 10..26, y 10..26; the packed pixels x 12..20, y 16..20.
        RaylibPixelHarness.ReadPixel(target, 13, 17).R.ShouldBe((byte)255);
        RaylibPixelHarness.ReadPixel(target, 19, 19).R.ShouldBe((byte)255);
        RaylibPixelHarness.ReadPixel(target, 11, 17).A.ShouldBe((byte)0);
        RaylibPixelHarness.ReadPixel(target, 21, 17).A.ShouldBe((byte)0);
        RaylibPixelHarness.ReadPixel(target, 15, 12).A.ShouldBe((byte)0);
    }

    [Fact]
    public void Render_TrimmedFrameFlippedHorizontally_MirrorsTheOffsetWithinTheFrame()
    {
        RenderTexture2D target = Render(flipHorizontal: true, rotation: 0, centerOrigin: false, x: 10, y: 10);

        // Mirrored, the packed pixels sit 8 - 1 - 4 = 3 texels in: x 16..24.
        RaylibPixelHarness.ReadPixel(target, 13, 17).A.ShouldBe((byte)0);
        RaylibPixelHarness.ReadPixel(target, 23, 17).R.ShouldBe((byte)255);
    }

    [Fact]
    public void Render_TrimmedFrameRotatedAboutItsCenter_TurnsWithTheBox()
    {
        RenderTexture2D target = Render(flipHorizontal: false, rotation: 90, centerOrigin: true, x: 32, y: 32);

        // Turned 90 degrees counter-clockwise about (32, 32), a point (lx, ly) of the box lands at
        // (32 + ly - 8, 32 - (lx - 8)), so the packed pixels (lx 2..10, ly 6..10) cover x 30..34, y 30..38.
        RaylibPixelHarness.ReadPixel(target, 32, 36).R.ShouldBe((byte)255);
        RaylibPixelHarness.ReadPixel(target, 32, 27).A.ShouldBe((byte)0);
        RaylibPixelHarness.ReadPixel(target, 26, 34).A.ShouldBe((byte)0);
    }
}
