using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using SkiaSharp;

namespace SkiaGum.Tests.Renderables;

/// <summary>
/// #8998: rotated multi-line Text draws like the unrotated Text turned as a whole about its top-left, with the
/// same line spacing and per-line alignment. The unrotated render is the reference: each test samples it at
/// every rotated pixel's center turned back about the origin and compares the ink. Both renders come from the
/// same rasterizer in the same run, so no checked-in image is involved.
/// </summary>
public class TextRotatedLinesInkTests
{
    const int CanvasSize = 240;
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

    static byte[] RenderAlpha(float rotation, HorizontalAlignment horizontalAlignment, float lineHeightMultiplier,
        Action<Text>? configure = null)
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(CanvasSize, CanvasSize));
        surface.Canvas.Clear(SKColors.Transparent);
        SystemManagers managers = new SystemManagers();
        managers.Canvas = surface.Canvas;

        (float x, float y) = OriginFor(rotation);
        Text sut = new Text();
        sut.RawText = Lines;
        sut.FontSize = 20;
        sut.X = x;
        sut.Y = y;
        sut.Width = 150;
        sut.Height = 100;
        sut.HorizontalAlignment = horizontalAlignment;
        sut.LineHeightMultiplier = lineHeightMultiplier;
        sut.Rotation = rotation;
        configure?.Invoke(sut);
        sut.Render(managers);

        using SKImage image = surface.Snapshot();
        using SKBitmap bitmap = SKBitmap.FromImage(image);
        byte[] alpha = new byte[CanvasSize * CanvasSize];
        for (int i = 0; i < alpha.Length; i++)
        {
            alpha[i] = bitmap.GetPixel(i % CanvasSize, i / CanvasSize).Alpha;
        }
        return alpha;
    }

    // The alpha by which the rotated render differs from the unrotated render turned by rotation, over the
    // unrotated render's total alpha: 0 for an exact match, about 2 when no ink lines up.
    static double TurnedDifference(byte[] unrotated, byte[] rotated, float rotation)
    {
        (float fromX, float fromY) = OriginFor(0);
        (float toX, float toY) = OriginFor(rotation);
        double radians = rotation * Math.PI / 180;
        double cos = Math.Cos(radians);
        double sin = Math.Sin(radians);

        long inkTotal = 0;
        foreach (byte value in unrotated)
        {
            inkTotal += value;
        }
        inkTotal.ShouldBeGreaterThan(0);

        long difference = 0;
        for (int i = 0; i < rotated.Length; i++)
        {
            // Turn the rotated pixel's center back clockwise (screen Y points down) and read the reference there.
            double dx = i % CanvasSize + 0.5 - toX;
            double dy = i / CanvasSize + 0.5 - toY;
            int x = (int)Math.Floor(fromX + dx * cos - dy * sin);
            int y = (int)Math.Floor(fromY + dx * sin + dy * cos);
            int reference = x >= 0 && x < CanvasSize && y >= 0 && y < CanvasSize ? unrotated[y * CanvasSize + x] : 0;
            difference += Math.Abs(rotated[i] - reference);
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
    public void Render_QuarterTurnedLines_MatchTheUnrotatedInkTurnedAboutTheOrigin(float rotation,
        HorizontalAlignment horizontalAlignment, float lineHeightMultiplier)
    {
        byte[] unrotated = RenderAlpha(0, horizontalAlignment, lineHeightMultiplier);
        byte[] rotated = RenderAlpha(rotation, horizontalAlignment, lineHeightMultiplier);

        // Glyph edges antialias a little differently once turned; a misplaced line or glyph differs by far more.
        TurnedDifference(unrotated, rotated, rotation).ShouldBeLessThan(0.1);
    }

    [Theory]
    [InlineData(HorizontalAlignment.Center, 1f)]
    [InlineData(HorizontalAlignment.Right, 1.9f)]
    public void Render_Lines45_MatchTheUnrotatedInkTurnedAboutTheOrigin(HorizontalAlignment horizontalAlignment, float lineHeightMultiplier)
    {
        byte[] unrotated = RenderAlpha(0, horizontalAlignment, lineHeightMultiplier);
        byte[] rotated = RenderAlpha(45, horizontalAlignment, lineHeightMultiplier);

        // Off the pixel grid every antialiased edge resamples, so the match is loose; a misplaced line is not.
        TurnedDifference(unrotated, rotated, 45).ShouldBeLessThan(0.5);
    }

    [Theory]
    [InlineData(90f)]
    [InlineData(45f)]
    public void Render_RotatedDropshadow_TurnsWithTheText(float rotation)
    {
        Action<Text> shadow = text =>
        {
            text.HasDropshadow = true;
            text.DropshadowOffsetX = 3;
            text.DropshadowOffsetY = 5;
        };
        byte[] unrotated = RenderAlpha(0, HorizontalAlignment.Center, 1, shadow);
        byte[] rotated = RenderAlpha(rotation, HorizontalAlignment.Center, 1, shadow);

        TurnedDifference(unrotated, rotated, rotation).ShouldBeLessThan(rotation == 45 ? 0.5 : 0.1);
    }

    [Theory]
    [InlineData(90f)]
    [InlineData(45f)]
    public void Render_RotatedOutline_TurnsWithTheText(float rotation)
    {
        Action<Text> outline = text =>
        {
            text.OutlineThickness = 2;
            text.OutlineColor = SKColors.Black;
        };
        byte[] unrotated = RenderAlpha(0, HorizontalAlignment.Center, 1.9f, outline);
        byte[] rotated = RenderAlpha(rotation, HorizontalAlignment.Center, 1.9f, outline);

        TurnedDifference(unrotated, rotated, rotation).ShouldBeLessThan(rotation == 45 ? 0.5 : 0.1);
    }
}
