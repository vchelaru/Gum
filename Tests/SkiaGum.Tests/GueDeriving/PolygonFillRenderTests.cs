using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Wireframe;
using Shouldly;
using SkiaSharp;
using NumericsVector2 = System.Numerics.Vector2;

namespace SkiaGum.Tests.GueDeriving;

/// <summary>
/// A filled <see cref="PolygonRuntime"/> paints its inside with <see cref="SkiaShapeRuntime.FillColor"/> under
/// the outline, which keeps <see cref="PolygonRuntime.Color"/>, the same as MonoGame (#8598).
/// </summary>
public class PolygonFillRenderTests : BaseTestClass
{
    private const int CaptureSize = 160;

    private static readonly SKColor Backdrop = new SKColor(70, 70, 90, 255);
    private static readonly SKColor Fill = new SKColor(255, 0, 0, 255);
    private static readonly SKColor Outline = new SKColor(0, 255, 0, 255);

    // An L: a 60x20 arm along the top and a 20x60 arm down the left, with the notch at the bottom right.
    private static readonly NumericsVector2[] LShape =
    {
        new(0, 0), new(60, 0), new(60, 20), new(20, 20), new(20, 60), new(0, 60), new(0, 0),
    };

    public PolygonFillRenderTests()
    {
        GraphicalUiElement.SetPropertyOnRenderable = CustomSetPropertyOnRenderable.SetPropertyOnRenderable;
    }

    [Fact]
    public void FilledPolygon_PaintsItsInsideButNotItsNotch_AndKeepsTheOutline()
    {
        using SKBitmap bitmap = Render(polygon => polygon.IsFilled = true);

        bitmap.GetPixel(80, 50).ShouldBe(Fill);
        bitmap.GetPixel(50, 80).ShouldBe(Fill);
        bitmap.GetPixel(80, 80).ShouldBe(Backdrop);
        bitmap.GetPixel(70, 40).ShouldBe(Outline);
    }

    [Fact]
    public void OutlineOnlyPolygon_LeavesItsInsideEmpty()
    {
        using SKBitmap bitmap = Render(_ => { });

        bitmap.GetPixel(80, 50).ShouldBe(Backdrop);
        bitmap.GetPixel(70, 40).ShouldBe(Outline);
    }

    [Fact]
    public void ReplacedPointList_IsDrawnByTheOutlineToo()
    {
        // A 60x60 square in place of the L: its right edge runs down x = 100, through the L's notch.
        using SKBitmap bitmap = Render(polygon =>
        {
            polygon.IsFilled = true;
            polygon.Points = new List<SKPoint> { new(0, 0), new(60, 0), new(60, 60), new(0, 60), new(0, 0) };
        });

        bitmap.GetPixel(80, 80).ShouldBe(Fill);
        bitmap.GetPixel(100, 80).ShouldBe(Outline);
    }

    [Fact]
    public void ClonedFilledPolygon_DrawsItsOwnFillAndOutline()
    {
        using SKBitmap bitmap = Render(polygon => polygon.IsFilled = true, drawClone: true);

        bitmap.GetPixel(80, 50).ShouldBe(Fill);
        bitmap.GetPixel(80, 80).ShouldBe(Backdrop);
        bitmap.GetPixel(70, 40).ShouldBe(Outline);
    }

    private static SKBitmap Render(Action<PolygonRuntime> configure, bool drawClone = false)
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(CaptureSize, CaptureSize));
        Gum.GumService.Default.Initialize(surface.Canvas, CaptureSize, CaptureSize);

        RectangleRuntime background = new()
        {
            Width = CaptureSize,
            Height = CaptureSize,
            IsFilled = true,
            FillColor = Backdrop,
            StrokeWidth = 0,
        };
        Gum.GumService.Default.Root.Children.Add(background);

        PolygonRuntime polygon = new();
        polygon.SetPoints(LShape);
        polygon.Color = Outline;
        polygon.FillColor = Fill;
        polygon.StrokeWidth = 4;
        polygon.StrokeWidthUnits = DimensionUnitType.Absolute;
        configure(polygon);
        polygon.X = 40;
        polygon.Y = 40;
        Gum.GumService.Default.Root.Children.Add(drawClone ? (PolygonRuntime)polygon.Clone() : polygon);

        Gum.GumService.Default.Draw();

        using SKImage image = surface.Snapshot();
        return SKBitmap.FromImage(image);
    }
}
