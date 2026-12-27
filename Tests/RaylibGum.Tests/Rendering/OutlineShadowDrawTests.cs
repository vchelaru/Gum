using Gum.GueDeriving;
using Gum.Wireframe;
using Raylib_cs;
using RaylibGum.Tests.Helpers;
using Shouldly;

namespace RaylibGum.Tests.Rendering;

/// <summary>
/// The dropshadow of a raylib Rectangle or Circle without a fill is the shadow of its outline, as on
/// MonoGame and Skia (#9959). Moved clear of the shape, a shadow without blur is the shape's own pixels.
/// </summary>
public class OutlineShadowDrawTests : BaseTestClass
{
    private const int CanvasSize = 200;
    private const int ShadowOffset = 100;

    private static readonly Color Backdrop = new((byte)0, (byte)0, (byte)0, (byte)255);
    private static readonly Color Red = new((byte)255, (byte)0, (byte)0, (byte)255);

    public enum ShapeKind { Rectangle, RoundedRectangle, Circle }

    [Theory]
    [InlineData(ShapeKind.Rectangle, 5, false)]
    [InlineData(ShapeKind.Rectangle, 15, false)]
    [InlineData(ShapeKind.Rectangle, 5, true)]
    [InlineData(ShapeKind.RoundedRectangle, 5, false)]
    [InlineData(ShapeKind.RoundedRectangle, 15, false)]
    [InlineData(ShapeKind.RoundedRectangle, 5, true)]
    [InlineData(ShapeKind.Circle, 5, false)]
    [InlineData(ShapeKind.Circle, 15, false)]
    [InlineData(ShapeKind.Circle, 5, true)]
    public void HardShadow_OfAnOutline_DrawsTheOutlinesPixels(ShapeKind kind, float strokeWidth, bool isDashed)
    {
        PixelGrid pixels = Draw(kind, strokeWidth, isDashed, isFilled: false, blur: 0, shadowAlpha: 255);

        for (int y = 0; y < CanvasSize; y++)
        {
            for (int x = 0; x < ShadowOffset; x++)
            {
                byte shadow = pixels[x + ShadowOffset, y].R;
                shadow.ShouldBe(pixels[x, y].G, $"({x},{y})");
            }
        }
    }

    [Theory]
    [InlineData(ShapeKind.Rectangle)]
    [InlineData(ShapeKind.RoundedRectangle)]
    [InlineData(ShapeKind.Circle)]
    public void HardShadow_OfAnOutlineTurned90Degrees_IsHollow(ShapeKind kind)
    {
        // Turned counterclockwise about (20, 180), the shape covers 40 or 60 across and 60 up, and its shadow
        // is 100 above it.
        PixelGrid pixels = Draw(kind, strokeWidth: 5, isDashed: false, isFilled: false, blur: 0, shadowAlpha: 255,
            y: 180, rotation: 90);
        int middleX = kind == ShapeKind.Circle ? 50 : 40;

        pixels.ShouldMatchPixel(middleX, 50, Backdrop);
        pixels.ShouldMatchPixel(middleX, 22, Red);
        pixels.ShouldMatchPixel(middleX, 77, Red);
        pixels.ShouldMatchPixel(22, 50, Red);
    }

    [Theory]
    [InlineData(ShapeKind.Rectangle)]
    [InlineData(ShapeKind.RoundedRectangle)]
    [InlineData(ShapeKind.Circle)]
    public void HardShadow_OfAFilledShapeWithAnOutline_IsFilled(ShapeKind kind)
    {
        PixelGrid pixels = Draw(kind, strokeWidth: 5, isDashed: false, isFilled: true, blur: 0, shadowAlpha: 255);

        pixels.ShouldMatchPixel(150, kind == ShapeKind.Circle ? 50 : 40, Red);
    }

    [Fact]
    public void HardShadow_TranslucentOfAnOutlineThickerThanHalfTheHeight_IsOneShade()
    {
        PixelGrid pixels = Draw(ShapeKind.Rectangle, strokeWidth: 30, isDashed: false, isFilled: false, blur: 0, shadowAlpha: 128);

        for (int y = 21; y < 59; y++)
        {
            ((float)pixels[150, y].R).ShouldBe(128, 2, $"y {y}");
        }
    }

    // The gaps of a dashed outline are open in its blurred shadow too.
    [Theory]
    [InlineData(ShapeKind.Rectangle)]
    [InlineData(ShapeKind.RoundedRectangle)]
    [InlineData(ShapeKind.Circle)]
    public void BlurredShadow_OfADashedOutline_IsDashed(ShapeKind kind)
    {
        PixelGrid solid = Draw(kind, strokeWidth: 5, isDashed: false, isFilled: false, blur: 3, shadowAlpha: 255);
        PixelGrid dashed = Draw(kind, strokeWidth: 5, isDashed: true, isFilled: false, blur: 3, shadowAlpha: 255);

        double ratio = SumOfShadow(dashed) / SumOfShadow(solid);

        // Dashes of 10 with gaps of 8.
        ratio.ShouldBe(10 / 18.0, 0.1);
    }

    private static double SumOfShadow(PixelGrid pixels)
    {
        double sum = 0;
        for (int y = 0; y < CanvasSize; y++)
        {
            for (int x = ShadowOffset; x < CanvasSize; x++)
            {
                sum += pixels[x, y].R;
            }
        }
        return sum;
    }

    // The shape is 60 wide with its top-left at (20, y).
    private static PixelGrid Draw(ShapeKind kind, float strokeWidth, bool isDashed, bool isFilled, float blur,
        int shadowAlpha, float y = 20, float rotation = 0)
    {
        Color shadowColor = new Color((byte)255, (byte)0, (byte)0, (byte)shadowAlpha);
        Color green = new Color((byte)0, (byte)255, (byte)0, (byte)255);
        return RaylibPixelHarness.Render(CanvasSize, CanvasSize, Backdrop, container =>
        {
            GraphicalUiElement shape = kind == ShapeKind.Circle
                ? new CircleRuntime
                {
                    Width = 60, Height = 60, IsFilled = isFilled, FillColor = green, StrokeColor = green,
                    StrokeWidth = strokeWidth, StrokeDashLength = isDashed ? 10 : 0, StrokeGapLength = isDashed ? 8 : 0,
                    HasDropshadow = true, DropshadowColor = shadowColor, DropshadowBlur = blur, DropshadowOffsetX = ShadowOffset,
                    DropshadowOffsetY = 0,
                }
                : new RectangleRuntime
                {
                    Width = 60, Height = 40, CornerRadius = kind == ShapeKind.RoundedRectangle ? 10 : 0,
                    IsFilled = isFilled, FillColor = green, StrokeColor = green,
                    StrokeWidth = strokeWidth, StrokeDashLength = isDashed ? 10 : 0, StrokeGapLength = isDashed ? 8 : 0,
                    HasDropshadow = true, DropshadowColor = shadowColor, DropshadowBlur = blur, DropshadowOffsetX = ShadowOffset,
                    DropshadowOffsetY = 0,
                };
            shape.X = 20;
            shape.Y = y;
            shape.Rotation = rotation;
            container.AddChild(shape);
        });
    }
}
