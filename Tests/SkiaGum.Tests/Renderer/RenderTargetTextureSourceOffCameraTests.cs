using Gum;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary;
using Shouldly;
using SkiaSharp;

namespace SkiaGum.Tests.Renderer;

/// <summary>
/// A Sprite reading a render-target container through <c>RenderTargetTextureSource</c> shows the whole
/// container even when the container is partly or fully off camera (#8987).
/// </summary>
public class RenderTargetTextureSourceOffCameraTests
{
    public RenderTargetTextureSourceOffCameraTests()
    {
        GraphicalUiElement.SetPropertyOnRenderable = CustomSetPropertyOnRenderable.SetPropertyOnRenderable;
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-32f)]
    [InlineData(-200f)]
    public void Draw_SpriteReadingSource_ShowsWholeSource_WhereverTheSourceIs(float sourceX)
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(128, 64));
        GumService.Default.Initialize(surface.Canvas, 128, 64);

        ContainerRuntime source = CreateRedGreenRenderTarget();
        source.X = sourceX;
        GumService.Default.Root.Children.Add(source);
        GumService.Default.Root.Children.Add(CreateSpriteReading(source, x: 64));

        GumService.Default.Draw();

        using SKBitmap bitmap = SKBitmap.FromImage(surface.Snapshot());
        bitmap.GetPixel(74, 32).ShouldBe(SKColors.Red);
        bitmap.GetPixel(118, 32).ShouldBe(SKColors.Lime);
    }

    [Fact]
    public void Draw_SpriteReadingSource_ShowsWholeSource_WhenCameraScrolledPastIt()
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(128, 64));
        GumService.Default.Initialize(surface.Canvas, 128, 64);

        // The camera moves right instead of the container moving left.
        ContainerRuntime source = CreateRedGreenRenderTarget();
        source.X = 0;
        GumService.Default.Root.Children.Add(source);
        GumService.Default.Root.Children.Add(CreateSpriteReading(source, x: 96));
        SystemManagers.Default.Renderer.Camera.X = 32;

        GumService.Default.Draw();

        using SKBitmap bitmap = SKBitmap.FromImage(surface.Snapshot());
        bitmap.GetPixel(74, 32).ShouldBe(SKColors.Red);
        bitmap.GetPixel(118, 32).ShouldBe(SKColors.Lime);
    }

    [Fact]
    public void Draw_SpriteReadingSourcePartlyOffCamera_ShowsNestedRenderTargetWhole()
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(128, 64));
        GumService.Default.Initialize(surface.Canvas, 128, 64);

        ContainerRuntime outer = new()
        {
            X = -32,
            Y = 0,
            Width = 64,
            Height = 64,
            IsRenderTarget = true,
        };
        ContainerRuntime inner = CreateRedGreenRenderTarget();
        outer.Children.Add(inner);
        GumService.Default.Root.Children.Add(outer);
        GumService.Default.Root.Children.Add(CreateSpriteReading(outer, x: 64));

        GumService.Default.Draw();

        using SKBitmap bitmap = SKBitmap.FromImage(surface.Snapshot());
        bitmap.GetPixel(74, 32).ShouldBe(SKColors.Red);
        bitmap.GetPixel(118, 32).ShouldBe(SKColors.Lime);
    }

    private static ContainerRuntime CreateRedGreenRenderTarget()
    {
        ContainerRuntime container = new()
        {
            Y = 0,
            Width = 64,
            Height = 64,
            IsRenderTarget = true,
        };
        container.Children.Add(new RectangleRuntime
        {
            X = 0,
            Width = 32,
            Height = 64,
            IsFilled = true,
            FillColor = SKColors.Red,
        });
        container.Children.Add(new RectangleRuntime
        {
            X = 32,
            Width = 32,
            Height = 64,
            IsFilled = true,
            FillColor = SKColors.Lime,
        });
        return container;
    }

    private static SpriteRuntime CreateSpriteReading(ContainerRuntime source, float x) => new()
    {
        X = x,
        Y = 0,
        Width = 64,
        Height = 64,
        WidthUnits = DimensionUnitType.Absolute,
        HeightUnits = DimensionUnitType.Absolute,
        RenderTargetTextureSource = source,
    };
}
