using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Gum.DataTypes;
using Gum.Graphics.Animation;
using Gum.GueDeriving;
using Gum.Managers;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Rendering;

/// <summary>
/// A trimmed atlas frame (#8876) lays out at its original size and draws its packed pixels at the trim
/// offset inside the box, scaled with the box, mirrored by flips and turned with the box's rotation.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class SpriteTrimmedFrameRenderTests : BaseTestClass
{
    // The frame was 8x8 texels; its packed 4x2 red pixels sat 1 texel in and 3 down. At 200% of the
    // source the box is 16x16 and the packed pixels cover 8x4 pixels starting 2 in and 6 down.
    private static Color[] Render(GraphicsDevice graphicsDevice, bool flipHorizontal, float rotation,
        bool centerOrigin, float relativeX, float x, float y, params (int X, int Y)[] samples)
    {
        SystemManagers managers = SystemManagers.Default;
        using Texture2D texture = new(graphicsDevice, 4, 2);
        texture.SetData(Enumerable.Repeat(new Color(255, 0, 0, 255), 8).ToArray());

        AnimationChain chain = new() { Name = "c" };
        chain.Add(new AnimationFrame
        {
            FrameLength = 1f,
            Texture = texture,
            RightCoordinate = 1f,
            BottomCoordinate = 1f,
            FlipHorizontal = flipHorizontal,
            RelativeX = relativeX,
            OriginalWidth = 8,
            OriginalHeight = 8,
            TrimX = 1,
            TrimY = 3,
        });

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

        ContainerRuntime root = new();
        root.AddChild(sprite);
        root.AddToManagers(managers, null);
        root.UpdateLayout();

        try
        {
            sprite.GetAbsoluteWidth().ShouldBe(16);
            sprite.GetAbsoluteHeight().ShouldBe(16);
            return RenderAndSample(graphicsDevice, managers.Renderer, managers, samples);
        }
        finally
        {
            root.RemoveFromManagers();
        }
    }

    private static bool IsRed(Color color) => color.R > 200 && color.G < 50 && color.B < 50;

    [Fact]
    public void Render_TrimmedFrame_DrawsPackedPixelsAtTheScaledTrimOffset()
    {
        using MinimalGame game = new();
        game.RunOneFrame();

        // The box covers x 10..26, y 10..26; the packed pixels x 12..20, y 16..20.
        Color[] pixels = Render(game.GraphicsDevice, flipHorizontal: false, rotation: 0, centerOrigin: false,
            relativeX: 0, x: 10, y: 10, (13, 17), (19, 19), (11, 17), (21, 17), (15, 12), (15, 22));

        IsRed(pixels[0]).ShouldBeTrue();
        IsRed(pixels[1]).ShouldBeTrue();
        pixels[2].ShouldBe(Color.Black);
        pixels[3].ShouldBe(Color.Black);
        pixels[4].ShouldBe(Color.Black);
        pixels[5].ShouldBe(Color.Black);
    }

    [Fact]
    public void Render_TrimmedFrameFlippedHorizontally_MirrorsTheOffsetWithinTheFrame()
    {
        using MinimalGame game = new();
        game.RunOneFrame();

        // Mirrored, the packed pixels sit 8 - 1 - 4 = 3 texels in: x 16..24.
        Color[] pixels = Render(game.GraphicsDevice, flipHorizontal: true, rotation: 0, centerOrigin: false,
            relativeX: 0, x: 10, y: 10, (13, 17), (23, 17));

        pixels[0].ShouldBe(Color.Black);
        IsRed(pixels[1]).ShouldBeTrue();
    }

    [Fact]
    public void Render_TrimmedFrameWithRelativeX_AddsTheFrameOffset()
    {
        using MinimalGame game = new();
        game.RunOneFrame();

        // RelativeX 6 moves the packed pixels from x 12..20 to x 18..26.
        Color[] pixels = Render(game.GraphicsDevice, flipHorizontal: false, rotation: 0, centerOrigin: false,
            relativeX: 6, x: 10, y: 10, (13, 17), (25, 17), (30, 17));

        pixels[0].ShouldBe(Color.Black);
        IsRed(pixels[1]).ShouldBeTrue();
        pixels[2].ShouldBe(Color.Black);
    }

    [Fact]
    public void Render_TrimmedFrameRotatedAboutItsCenter_TurnsWithTheBox()
    {
        using MinimalGame game = new();
        game.RunOneFrame();

        // The box is centered on (40, 40). Turned 90 degrees counter-clockwise, a point (lx, ly) of the
        // box lands at (40 + ly - 8, 40 - (lx - 8)), so the packed pixels (lx 2..10, ly 6..10) cover
        // x 38..42, y 38..46.
        Color[] pixels = Render(game.GraphicsDevice, flipHorizontal: false, rotation: 90, centerOrigin: true,
            relativeX: 0, x: 40, y: 40, (40, 44), (40, 34), (34, 42));

        IsRed(pixels[0]).ShouldBeTrue();
        pixels[1].ShouldBe(Color.Black);
        pixels[2].ShouldBe(Color.Black);
    }

    private static Color[] RenderAndSample(GraphicsDevice gd, Renderer renderer, SystemManagers managers,
        (int X, int Y)[] samples)
    {
        const int w = 128;
        const int h = 128;
        using RenderTarget2D capture = new(gd, w, h, false, SurfaceFormat.Color, DepthFormat.None, 0,
            RenderTargetUsage.PreserveContents);

        for (int i = 0; i < 2; i++)
        {
            gd.SetRenderTarget(capture);
            gd.Clear(Color.Black);
            renderer.Draw(managers);
        }
        gd.SetRenderTarget(null);

        Color[] data = new Color[w * h];
        capture.GetData(data);
        return samples.Select(sample => data[(sample.Y * w) + sample.X]).ToArray();
    }

    private sealed class MinimalGame : SharedGameLease
    {
        public Gum.GumService GumService { get; } = new Gum.GumService();

        protected override void OnInitialize() => GumService.Initialize(Game, Gum.Forms.DefaultVisualsVersion.V3);

        protected override void OnDispose()
        {
            if (GumService.IsInitialized)
            {
                GumService.Uninitialize();
            }
        }
    }
}
