using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Gum.GueDeriving;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Rendering;

/// <summary>
/// A render-target container read by a visible <see cref="Sprite.RenderTargetTextureSource"/> bakes its
/// whole bounds even when it is partly or fully off camera, so the sprite shows the whole image instead of
/// the on-screen part stretched over it (#8987). A container nobody reads keeps the camera clamp.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class RenderTargetTextureSourceOffCameraTests : BaseTestClass
{
    [Theory]
    [InlineData(0f)]
    [InlineData(-32f)]
    [InlineData(-200f)]
    public void SpriteReadingSource_ShowsWholeSource_WhereverTheSourceIs(float sourceX)
    {
        using MinimalGame game = new();
        game.RunOneFrame();

        GraphicsDevice gd = game.GraphicsDevice;
        SystemManagers managers = SystemManagers.Default;
        Renderer renderer = managers.Renderer;

        ContainerRuntime source = CreateRedGreenRenderTarget();
        source.X = sourceX;
        source.AddToManagers(managers, null);
        source.UpdateLayout();

        SpriteRuntime sprite = CreateSpriteReading(source, x: 64);
        sprite.AddToManagers(managers, null);
        sprite.UpdateLayout();

        Color[] pixels = Capture(gd, renderer, managers);

        // The sprite covers 64..128. Its left half samples the red half of the source, its right half the green.
        AssertRed(PixelAt(pixels, 74, 32));
        AssertGreen(PixelAt(pixels, 118, 32));
    }

    [Fact]
    public void UnreferencedSourcePartlyOffCamera_BakesOnlyTheOnCameraPart()
    {
        using MinimalGame game = new();
        game.RunOneFrame();

        GraphicsDevice gd = game.GraphicsDevice;
        SystemManagers managers = SystemManagers.Default;
        Renderer renderer = managers.Renderer;

        ContainerRuntime source = CreateRedGreenRenderTarget();
        source.X = -32;
        source.AddToManagers(managers, null);
        source.UpdateLayout();

        Color[] pixels = Capture(gd, renderer, managers);

        renderer.TryGetBakedRenderTargetFor((IRenderableIpso)source.RenderableComponent!)!.Width.ShouldBe(32);
        // The on-camera half is the green one, drawn at the camera's left edge.
        AssertGreen(PixelAt(pixels, 10, 32));
    }

    [Fact]
    public void ReferencedSourcePartlyOffCamera_BakesWholeBounds_AndDrawsItselfInPlace()
    {
        using MinimalGame game = new();
        game.RunOneFrame();

        GraphicsDevice gd = game.GraphicsDevice;
        SystemManagers managers = SystemManagers.Default;
        Renderer renderer = managers.Renderer;

        ContainerRuntime source = CreateRedGreenRenderTarget();
        source.X = -32;
        source.AddToManagers(managers, null);
        source.UpdateLayout();

        SpriteRuntime sprite = CreateSpriteReading(source, x: 64);
        sprite.AddToManagers(managers, null);
        sprite.UpdateLayout();

        Color[] pixels = Capture(gd, renderer, managers);

        renderer.TryGetBakedRenderTargetFor((IRenderableIpso)source.RenderableComponent!)!.Width.ShouldBe(64);
        // The container's own draw still puts its green half at 0..32 (its red half is off camera).
        AssertGreen(PixelAt(pixels, 10, 32));
        PixelAt(pixels, 40, 32).G.ShouldBeLessThan((byte)50);
    }

    [Fact]
    public void ReferencedSourceOverTextureSizeLimit_KeepsCameraClamp()
    {
        using MinimalGame game = new();
        game.RunOneFrame();

        GraphicsDevice gd = game.GraphicsDevice;
        SystemManagers managers = SystemManagers.Default;
        Renderer renderer = managers.Renderer;

        // Wider than any profile's guaranteed texture size, so a whole-bounds target is never attempted.
        ContainerRuntime source = CreateRedGreenRenderTarget();
        source.X = -32;
        source.Width = 9000;
        source.AddToManagers(managers, null);
        source.UpdateLayout();

        SpriteRuntime sprite = CreateSpriteReading(source, x: 64);
        sprite.AddToManagers(managers, null);
        sprite.UpdateLayout();

        Capture(gd, renderer, managers);

        renderer.TryGetBakedRenderTargetFor((IRenderableIpso)source.RenderableComponent!)!.Width
            .ShouldBeLessThanOrEqualTo(9000 - 32);
    }

    [Fact]
    public void RenderTargetNestedInReferencedSource_BakesWholeBoundsToo()
    {
        using MinimalGame game = new();
        game.RunOneFrame();

        GraphicsDevice gd = game.GraphicsDevice;
        SystemManagers managers = SystemManagers.Default;
        Renderer renderer = managers.Renderer;

        ContainerRuntime outer = new();
        outer.X = -32;
        outer.Y = 0;
        outer.Width = 64;
        outer.Height = 64;
        outer.IsRenderTarget = true;
        ContainerRuntime inner = CreateRedGreenRenderTarget();
        outer.AddChild(inner);
        outer.AddToManagers(managers, null);
        outer.UpdateLayout();

        SpriteRuntime sprite = CreateSpriteReading(outer, x: 64);
        sprite.AddToManagers(managers, null);
        sprite.UpdateLayout();

        Color[] pixels = Capture(gd, renderer, managers);

        AssertRed(PixelAt(pixels, 74, 32));
        AssertGreen(PixelAt(pixels, 118, 32));
    }

    [Fact]
    public void RenderTargetNestedInReferencedSourceOverSizeLimit_KeepsCameraClampToo()
    {
        using MinimalGame game = new();
        game.RunOneFrame();

        GraphicsDevice gd = game.GraphicsDevice;
        SystemManagers managers = SystemManagers.Default;
        Renderer renderer = managers.Renderer;

        // The referenced outer is over every profile's texture limit, so it bakes clamped; the small inner one,
        // drawn inside that clamped bake, must bake clamped as well.
        ContainerRuntime outer = new();
        outer.X = -1000;
        outer.Y = 0;
        outer.Width = 9000;
        outer.Height = 64;
        outer.IsRenderTarget = true;
        ContainerRuntime inner = CreateRedGreenRenderTarget();
        inner.X = 968;
        outer.AddChild(inner);
        outer.AddToManagers(managers, null);
        outer.UpdateLayout();

        SpriteRuntime sprite = CreateSpriteReading(outer, x: 64);
        sprite.AddToManagers(managers, null);
        sprite.UpdateLayout();

        Capture(gd, renderer, managers);

        renderer.TryGetBakedRenderTargetFor(inner)!.Width.ShouldBe(32);
    }

    [Fact]
    public void ReferenceHiddenNextFrame_ReturnsToCameraClamp_AndDrawsInPlace()
    {
        using MinimalGame game = new();
        game.RunOneFrame();

        GraphicsDevice gd = game.GraphicsDevice;
        SystemManagers managers = SystemManagers.Default;
        Renderer renderer = managers.Renderer;

        ContainerRuntime source = CreateRedGreenRenderTarget();
        source.X = -32;
        source.AddToManagers(managers, null);
        source.UpdateLayout();
        SpriteRuntime sprite = CreateSpriteReading(source, x: 64);
        sprite.AddToManagers(managers, null);
        sprite.UpdateLayout();

        Capture(gd, renderer, managers);
        sprite.Visible = false;
        Color[] pixels = Capture(gd, renderer, managers);

        renderer.TryGetBakedRenderTargetFor((IRenderableIpso)source.RenderableComponent!)!.Width.ShouldBe(32);
        AssertGreen(PixelAt(pixels, 10, 32));
        PixelAt(pixels, 40, 32).G.ShouldBeLessThan((byte)50);
        PixelAt(pixels, 100, 32).R.ShouldBeLessThan((byte)50);
    }

    [Theory]
    [InlineData(2f, 0f)]
    [InlineData(1f, 32f)]
    [InlineData(2f, 16f)]
    public void ReferencedSourcePartlyOffCamera_WithZoomOrScroll_SpriteShowsWholeSource_ContainerDrawsInPlace(
        float zoom, float cameraLeft)
    {
        using MinimalGame game = new();
        game.RunOneFrame();

        GraphicsDevice gd = game.GraphicsDevice;
        SystemManagers managers = SystemManagers.Default;
        Renderer renderer = managers.Renderer;
        Camera camera = renderer.Camera;
        float oldZoom = camera.Zoom;
        float oldX = camera.X;
        float oldY = camera.Y;
        try
        {
            camera.Zoom = zoom;
            // The source's left 16 world units are off camera; the sprite sits at the camera's right edge.
            ContainerRuntime source = CreateRedGreenRenderTarget();
            source.X = cameraLeft - 16;
            source.AddToManagers(managers, null);
            source.UpdateLayout();
            float viewWidth = CaptureSize / zoom;
            SpriteRuntime sprite = CreateSpriteReading(source, x: cameraLeft + viewWidth - 32);
            sprite.Width = 32;
            sprite.Height = 32;
            sprite.AddToManagers(managers, null);
            sprite.UpdateLayout();

            Color[] pixels = Capture(gd, renderer, managers, cameraLeft);

            int spriteLeftPx = (int)((viewWidth - 32) * zoom);
            int spriteWidthPx = (int)(32 * zoom);
            // 0.4 across is red in the whole image but green in a clamped one (red is a third of the visible part).
            AssertRed(PixelAt(pixels, spriteLeftPx + spriteWidthPx * 4 / 10, 8));
            AssertGreen(PixelAt(pixels, spriteLeftPx + spriteWidthPx * 9 / 10, 8));
            // The container itself: its visible red part is the first 16 world units of the camera.
            AssertRed(PixelAt(pixels, (int)(8 * zoom), 8));
            AssertGreen(PixelAt(pixels, (int)(24 * zoom), 8));
        }
        finally
        {
            camera.Zoom = oldZoom;
            camera.X = oldX;
            camera.Y = oldY;
        }
    }

    [Fact]
    public void ManualReferencedSourcePartlyOffCamera_SpriteShowsWholeSource_ContainerDrawsInPlace()
    {
        using MinimalGame game = new();
        game.RunOneFrame();

        GraphicsDevice gd = game.GraphicsDevice;
        SystemManagers managers = SystemManagers.Default;
        Renderer renderer = managers.Renderer;

        ContainerRuntime source = CreateRedGreenRenderTarget();
        source.RenderTargetRefreshMode = RenderTargetRefreshMode.Manual;
        source.X = -32;
        source.AddToManagers(managers, null);
        source.UpdateLayout();
        SpriteRuntime sprite = CreateSpriteReading(source, x: 64);
        sprite.AddToManagers(managers, null);
        sprite.UpdateLayout();

        Color[] pixels = Capture(gd, renderer, managers);

        AssertRed(PixelAt(pixels, 74, 32));
        AssertGreen(PixelAt(pixels, 118, 32));
        AssertGreen(PixelAt(pixels, 10, 32));
        PixelAt(pixels, 40, 32).G.ShouldBeLessThan((byte)50);
    }

    private static double _hostTime;

    private static ContainerRuntime CreateRedGreenRenderTarget()
    {
        ContainerRuntime container = new();
        container.X = 0;
        container.Y = 0;
        container.Width = 64;
        container.Height = 64;
        container.IsRenderTarget = true;

#pragma warning disable CS0618
        ColoredRectangleRuntime red = new();
        ColoredRectangleRuntime green = new();
#pragma warning restore CS0618
        red.X = 0;
        red.Width = 32;
        red.Height = 64;
        red.Color = Color.Red;
        container.AddChild(red);
        green.X = 32;
        green.Width = 32;
        green.Height = 64;
        green.Color = new Color(0, 255, 0);
        container.AddChild(green);
        return container;
    }

    private static SpriteRuntime CreateSpriteReading(ContainerRuntime source, float x)
    {
        SpriteRuntime sprite = new();
        sprite.X = x;
        sprite.Y = 0;
        sprite.WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        sprite.HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        sprite.Width = 64;
        sprite.Height = 64;
        sprite.RenderTargetTextureSource = source;
        return sprite;
    }

    private static void AssertRed(Color color)
    {
        color.R.ShouldBeGreaterThan((byte)150, $"expected red, got {color}");
        color.G.ShouldBeLessThan((byte)80, $"expected red, got {color}");
    }

    private static void AssertGreen(Color color)
    {
        color.G.ShouldBeGreaterThan((byte)150, $"expected green, got {color}");
        color.R.ShouldBeLessThan((byte)80, $"expected green, got {color}");
    }

    private static Color PixelAt(Color[] pixels, int x, int y) => pixels[y * CaptureSize + x];

    private const int CaptureSize = 128;

    // Draws twice into a 128x128 capture: the first draw sets SpriteRenderer.CurrentZoom, which the bake's
    // pixel snap reads (see NestedRenderTargetTextureSourceTests).
    private static Color[] Capture(GraphicsDevice gd, Renderer renderer, SystemManagers managers) =>
        Capture(gd, renderer, managers, cameraLeft: null);

    // With cameraLeft the camera's left edge is set before each draw (Draw sizes the camera from the viewport).
    private static Color[] Capture(GraphicsDevice gd, Renderer renderer, SystemManagers managers, float? cameraLeft)
    {
        using RenderTarget2D capture = new(gd, CaptureSize, CaptureSize, false, SurfaceFormat.Color, DepthFormat.None, 0,
            RenderTargetUsage.PreserveContents);

        gd.SetRenderTarget(capture);
        for (int i = 0; i < 2; i++)
        {
            gd.Clear(Color.Black);
            _hostTime += 1.0;
            managers.Activity(_hostTime);
            if (cameraLeft != null)
            {
                renderer.Camera.AbsoluteLeft = cameraLeft.Value;
                renderer.Camera.AbsoluteTop = 0;
            }
            renderer.Draw(managers);
        }
        gd.SetRenderTarget(null);

        Color[] pixels = new Color[CaptureSize * CaptureSize];
        capture.GetData(pixels);
        return pixels;
    }

    private sealed class MinimalGame : SharedGameLease
    {
        public GumService GumService { get; } = new GumService();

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
