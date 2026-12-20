using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Renderables;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Rendering;

/// <summary>
/// Issue #9402: a shape with no managers (created in code, drawn only through GumBatch) resolves a
/// ScreenPixel stroke against the zoom of the renderer drawing it, the same as a shape under Root.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class GumBatchScreenPixelStrokeTests : BaseTestClass
{
    public enum ShapeKind { Circle, Rectangle, Polygon }

    [Theory]
    [InlineData(ShapeKind.Circle, false)]
    [InlineData(ShapeKind.Circle, true)]
    [InlineData(ShapeKind.Rectangle, false)]
    [InlineData(ShapeKind.Rectangle, true)]
    [InlineData(ShapeKind.Polygon, false)]
    public void GumBatchDraw_ShapeWithoutManagers_DividesScreenPixelStrokeByTheDrawingRenderersZoom(ShapeKind kind, bool nestedInContainer)
    {
        using ShapeGameLease game = new();
        Camera camera = SystemManagers.Default.Renderer.Camera;
        float savedZoom = camera.Zoom;
        try
        {
            GraphicalUiElement shape;
            System.Func<float> readStrokeWidth;
            switch (kind)
            {
                case ShapeKind.Circle:
                    CircleRuntime circle = new() { IsFilled = false, StrokeWidth = 4, StrokeWidthUnits = DimensionUnitType.ScreenPixel, IsAntialiased = false };
                    readStrokeWidth = () => circle.RenderableComponent.ShouldBeOfType<Circle>().Children[0].ShouldBeOfType<Circle>().StrokeWidth;
                    shape = circle;
                    break;
                case ShapeKind.Rectangle:
                    RectangleRuntime rectangle = new() { IsFilled = false, StrokeWidth = 4, StrokeWidthUnits = DimensionUnitType.ScreenPixel, IsAntialiased = false };
                    readStrokeWidth = () => rectangle.RenderableComponent.ShouldBeOfType<RoundedRectangle>().Children[0].ShouldBeOfType<RoundedRectangle>().StrokeWidth;
                    shape = rectangle;
                    break;
                default:
                    PolygonRuntime polygon = new() { StrokeWidth = 4, StrokeWidthUnits = DimensionUnitType.ScreenPixel };
                    polygon.SetPoints(new[] { new System.Numerics.Vector2(0, 0), new System.Numerics.Vector2(40, 0), new System.Numerics.Vector2(40, 40) });
                    readStrokeWidth = () => polygon.OutlinePolygon.LinePixelWidth;
                    shape = polygon;
                    break;
            }

            GraphicalUiElement root = shape;
            if (nestedInContainer)
            {
                root = new ContainerRuntime();
                root.AddChild(shape);
            }
            shape.EffectiveManagers.ShouldBeNull();
            camera.Zoom = 2;

            GumBatch batch = new(SystemManagers.Default);
            batch.Begin();
            batch.Draw(root);
            batch.End();

            readStrokeWidth().ShouldBe(2f);
        }
        finally
        {
            camera.Zoom = savedZoom;
        }
    }
}
