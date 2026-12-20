using Gum;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using SkiaGum.Renderables;
using SkiaSharp;

namespace SkiaGum.Tests.Renderer;

/// <summary>
/// Issue #9404: a Skia shape with no managers (created in code, drawn only through GumBatch) resolves
/// ScreenPixel units against the zoom of the renderer drawing it, the same as a shape under Root.
/// </summary>
public class GumBatchScreenPixelStrokeTests
{
    public enum ShapeKind { Circle, Rectangle, RoundedRectangle }

    public GumBatchScreenPixelStrokeTests()
    {
        GraphicalUiElement.SetPropertyOnRenderable = CustomSetPropertyOnRenderable.SetPropertyOnRenderable;
    }

    [Theory]
    [InlineData(ShapeKind.Circle, false)]
    [InlineData(ShapeKind.Circle, true)]
    [InlineData(ShapeKind.Rectangle, false)]
    [InlineData(ShapeKind.Rectangle, true)]
    [InlineData(ShapeKind.RoundedRectangle, false)]
    public void GumBatchDraw_ShapeWithoutManagers_DividesScreenPixelStrokeByTheDrawingRenderersZoom(ShapeKind kind, bool nestedInContainer)
    {
        using SKSurface surface = CreateInitializedSurface(64);
        GraphicalUiElement shape = kind switch
        {
            ShapeKind.Circle => new CircleRuntime(),
            ShapeKind.Rectangle => new RectangleRuntime(),
            _ => new RoundedRectangleRuntime(),
        };
        SkiaShapeRuntime shapeRuntime = (SkiaShapeRuntime)shape;
        shapeRuntime.StrokeWidth = 4;
        shapeRuntime.StrokeWidthUnits = DimensionUnitType.ScreenPixel;

        GraphicalUiElement root = shape;
        if (nestedInContainer)
        {
            root = new ContainerRuntime();
            root.AddChild(shape);
        }
        shape.EffectiveManagers.ShouldBeNull();
        SystemManagers.Default.Renderer.Camera.Zoom = 2;

        DrawWithGumBatch(root);

        RenderableShapeBase fillSlot = (RenderableShapeBase)shape.RenderableComponent;
        RenderableShapeBase strokeSlot = (RenderableShapeBase)fillSlot.Children[0];
        strokeSlot.StrokeWidth.ShouldBe(2f);
    }

    [Theory]
    [InlineData(ShapeKind.Rectangle)]
    [InlineData(ShapeKind.RoundedRectangle)]
    public void GumBatchDraw_ShapeWithoutManagers_DividesScreenPixelCornerRadiusByTheDrawingRenderersZoom(ShapeKind kind)
    {
        using SKSurface surface = CreateInitializedSurface(64);
        RoundedRectangle fillSlot;
        GraphicalUiElement shape;
        if (kind == ShapeKind.Rectangle)
        {
            RectangleRuntime rectangle = new() { CornerRadius = 8, CornerRadiusUnits = DimensionUnitType.ScreenPixel };
            shape = rectangle;
        }
        else
        {
            RoundedRectangleRuntime rounded = new() { CornerRadius = 8, CornerRadiusUnits = DimensionUnitType.ScreenPixel };
            shape = rounded;
        }
        fillSlot = (RoundedRectangle)shape.RenderableComponent;
        SystemManagers.Default.Renderer.Camera.Zoom = 2;

        DrawWithGumBatch(shape);

        fillSlot.CornerRadius.ShouldBe(4f);
    }

    private static void DrawWithGumBatch(GraphicalUiElement root)
    {
        GumBatch gumBatch = new();
        gumBatch.Begin();
        gumBatch.Draw(root);
        gumBatch.End();
    }

    private static SKSurface CreateInitializedSurface(int size)
    {
        SKSurface surface = SKSurface.Create(new SKImageInfo(size, size));
        GumService.Default.Initialize(surface.Canvas, size, size);
        return surface;
    }
}
