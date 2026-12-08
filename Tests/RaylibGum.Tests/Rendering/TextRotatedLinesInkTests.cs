using Gum.DataTypes;
using Raylib_cs;
using RenderingLibrary.Graphics;
using Shouldly;
using static RaylibGum.Tests.Rendering.TextInkRender;

namespace RaylibGum.Tests.Rendering;

/// <summary>
/// #8998: rotated multi-line Text draws like the unrotated Text turned as a whole about its top-left, with the
/// same line spacing and per-line alignment. The unrotated render is the reference: each test turns its ink a
/// whole quarter about the origin and compares it pixel for pixel with the rotated render.
/// </summary>
public class TextRotatedLinesInkTests : BaseTestClass
{
    const string Lines = "ab\nabcdef\nW\nabc";

    // Each rotation's origin keeps the turned block on the canvas.
    static (float X, float Y) OriginFor(float rotation) => rotation switch
    {
        90 => (20, 220),
        180 => (220, 220),
        270 => (220, 20),
        _ => (20, 20),
    };

    static Color[] RenderLines(float rotation, HorizontalAlignment horizontalAlignment, float lineHeightMultiplier)
    {
        (float x, float y) = OriginFor(rotation);
        return Render(Lines, x, y, text =>
        {
            text.WidthUnits = DimensionUnitType.Absolute;
            text.Width = 150;
            text.HorizontalAlignment = horizontalAlignment;
            text.LineHeightMultiplier = lineHeightMultiplier;
            text.Rotation = rotation;
        });
    }

    static bool IsInk(Color pixel) => pixel.A > 128;

    [Theory]
    [InlineData(90, HorizontalAlignment.Center, 1f)]
    [InlineData(90, HorizontalAlignment.Left, 1.9f)]
    [InlineData(90, HorizontalAlignment.Right, 1f)]
    [InlineData(90, HorizontalAlignment.Center, 1.9f)]
    [InlineData(180, HorizontalAlignment.Center, 1f)]
    [InlineData(180, HorizontalAlignment.Right, 1.9f)]
    [InlineData(270, HorizontalAlignment.Center, 1.9f)]
    [InlineData(270, HorizontalAlignment.Left, 1f)]
    public void Draw_QuarterTurnedLines_MatchTheUnrotatedInkTurnedAboutTheOrigin(float rotation,
        HorizontalAlignment horizontalAlignment, float lineHeightMultiplier)
    {
        Color[] unrotated = RenderLines(0, horizontalAlignment, lineHeightMultiplier);
        Color[] rotated = RenderLines(rotation, horizontalAlignment, lineHeightMultiplier);

        (float fromX, float fromY) = OriginFor(0);
        (float toX, float toY) = OriginFor(rotation);
        double radians = rotation * Math.PI / 180;
        int cos = (int)Math.Round(Math.Cos(radians));
        int sin = (int)Math.Round(Math.Sin(radians));

        bool[] expected = new bool[CanvasWidth * CanvasHeight];
        int inkCount = 0;
        for (int i = 0; i < unrotated.Length; i++)
        {
            if (!IsInk(unrotated[i]))
            {
                continue;
            }
            inkCount++;
            // The pixel's center turned counterclockwise (screen Y points down) about the origin.
            float dx = i % CanvasWidth + 0.5f - fromX;
            float dy = i / CanvasWidth + 0.5f - fromY;
            int x = (int)MathF.Floor(toX + dx * cos + dy * sin);
            int y = (int)MathF.Floor(toY - dx * sin + dy * cos);
            (x >= 0 && x < CanvasWidth && y >= 0 && y < CanvasHeight).ShouldBeTrue("because the turned text fits the canvas");
            expected[y * CanvasWidth + x] = true;
        }
        inkCount.ShouldBeGreaterThan(0);

        int mismatches = 0;
        for (int i = 0; i < rotated.Length; i++)
        {
            if (IsInk(rotated[i]) != expected[i])
            {
                mismatches++;
            }
        }
        // A handful of filtered edge pixels may land either side of the threshold; a misplaced line or glyph
        // differs by far more.
        mismatches.ShouldBeLessThanOrEqualTo(inkCount / 50);
    }
}
