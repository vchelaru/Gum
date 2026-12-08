using Gum.DataTypes;
using Gum.GueDeriving;
using Raylib_cs;
using RenderingLibrary.Graphics;
using Shouldly;
using static RaylibGum.Tests.Rendering.TextInkRender;

namespace RaylibGum.Tests.Rendering;

/// <summary>
/// #8998: rotated multi-line Text draws like the unrotated Text turned as a whole about its top-left, with the
/// same line spacing and per-line alignment. The unrotated render is the reference: each test samples it at
/// every rotated pixel's center turned back about the origin and compares the ink.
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
        45 => (30, 150),
        _ => (20, 20),
    };

    static Color[] RenderLines(float rotation, HorizontalAlignment horizontalAlignment, float lineHeightMultiplier,
        Action<TextRuntime>? configure = null)
    {
        (float x, float y) = OriginFor(rotation);
        return Render(Lines, x, y, text =>
        {
            text.WidthUnits = DimensionUnitType.Absolute;
            text.Width = 150;
            text.HorizontalAlignment = horizontalAlignment;
            text.LineHeightMultiplier = lineHeightMultiplier;
            text.Rotation = rotation;
            configure?.Invoke(text);
        });
    }

    // The alpha by which the rotated render differs from the unrotated render turned by rotation, over the
    // unrotated render's total alpha: 0 for an exact match, about 2 when no ink lines up.
    static double TurnedDifference(Color[] unrotated, Color[] rotated, float rotation)
    {
        (float fromX, float fromY) = OriginFor(0);
        (float toX, float toY) = OriginFor(rotation);
        double radians = rotation * Math.PI / 180;
        double cos = Math.Cos(radians);
        double sin = Math.Sin(radians);

        long inkTotal = 0;
        foreach (Color pixel in unrotated)
        {
            inkTotal += pixel.A;
        }
        inkTotal.ShouldBeGreaterThan(0);

        long difference = 0;
        for (int i = 0; i < rotated.Length; i++)
        {
            // Turn the rotated pixel's center back clockwise (screen Y points down) and read the reference there.
            double dx = i % CanvasWidth + 0.5 - toX;
            double dy = i / CanvasWidth + 0.5 - toY;
            int x = (int)Math.Floor(fromX + dx * cos - dy * sin);
            int y = (int)Math.Floor(fromY + dx * sin + dy * cos);
            int reference = x >= 0 && x < CanvasWidth && y >= 0 && y < CanvasHeight ? unrotated[y * CanvasWidth + x].A : 0;
            difference += Math.Abs(rotated[i].A - reference);
        }
        return difference / (double)inkTotal;
    }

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

        // A quarter turn maps pixels onto pixels; only filtered edges may differ.
        TurnedDifference(unrotated, rotated, rotation).ShouldBeLessThan(0.05);
    }

    [Theory]
    [InlineData(HorizontalAlignment.Center, 1f)]
    [InlineData(HorizontalAlignment.Right, 1.9f)]
    public void Draw_Lines45_MatchTheUnrotatedInkTurnedAboutTheOrigin(HorizontalAlignment horizontalAlignment, float lineHeightMultiplier)
    {
        Color[] unrotated = RenderLines(0, horizontalAlignment, lineHeightMultiplier);
        Color[] rotated = RenderLines(45, horizontalAlignment, lineHeightMultiplier);

        // Off the pixel grid the glyph edges resample, so the match is loose; a misplaced line or glyph is not.
        TurnedDifference(unrotated, rotated, 45).ShouldBeLessThan(0.5);
    }

    [Theory]
    [InlineData(90f)]
    [InlineData(45f)]
    public void Draw_RotatedDropshadow_TurnsWithTheText(float rotation)
    {
        Action<TextRuntime> shadow = text =>
        {
            text.HasDropshadow = true;
            text.DropshadowOffsetX = 3;
            text.DropshadowOffsetY = 5;
        };
        Color[] unrotated = RenderLines(0, HorizontalAlignment.Center, 1, shadow);
        Color[] rotated = RenderLines(rotation, HorizontalAlignment.Center, 1, shadow);

        TurnedDifference(unrotated, rotated, rotation).ShouldBeLessThan(rotation == 45 ? 0.5 : 0.05);
    }

    [Theory]
    [InlineData(90f)]
    [InlineData(45f)]
    public void Draw_RotatedOutline_TurnsWithTheText(float rotation)
    {
        Action<TextRuntime> outline = text => text.OutlineThickness = 2;
        Color[] unrotated = RenderLines(0, HorizontalAlignment.Center, 1.9f, outline);
        Color[] rotated = RenderLines(rotation, HorizontalAlignment.Center, 1.9f, outline);

        TurnedDifference(unrotated, rotated, rotation).ShouldBeLessThan(rotation == 45 ? 0.5 : 0.05);
    }
}
