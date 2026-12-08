using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using SkiaSharp;

namespace SkiaGum.Tests.Renderables;

/// <summary>
/// #8998: rotated multi-line Text draws like the unrotated Text turned as a whole about its top-left, with the
/// same line spacing and per-line alignment. The unrotated render is the reference: each test turns its ink a
/// whole quarter about the origin and compares it with the rotated render. Both renders come from the same
/// rasterizer in the same run, so no checked-in image is involved.
/// </summary>
public class TextRotatedLinesInkTests
{
    const int CanvasSize = 240;
    const string Lines = "ab\nabcdef\nW\nabc";

    static (float X, float Y) OriginFor(float rotation) => rotation switch
    {
        90 => (20, 220),
        180 => (220, 220),
        270 => (220, 20),
        _ => (20, 20),
    };

    static byte[] RenderAlpha(float rotation, HorizontalAlignment horizontalAlignment, float lineHeightMultiplier)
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

        (float fromX, float fromY) = OriginFor(0);
        (float toX, float toY) = OriginFor(rotation);
        double radians = rotation * Math.PI / 180;
        int cos = (int)Math.Round(Math.Cos(radians));
        int sin = (int)Math.Round(Math.Sin(radians));

        // Total alpha that differs between the rotated render and the turned reference, over the reference's total.
        byte[] expected = new byte[CanvasSize * CanvasSize];
        long inkTotal = 0;
        for (int i = 0; i < unrotated.Length; i++)
        {
            if (unrotated[i] == 0)
            {
                continue;
            }
            inkTotal += unrotated[i];
            // The pixel's center turned counterclockwise (screen Y points down) about the origin.
            float dx = i % CanvasSize + 0.5f - fromX;
            float dy = i / CanvasSize + 0.5f - fromY;
            int x = (int)MathF.Floor(toX + dx * cos + dy * sin);
            int y = (int)MathF.Floor(toY - dx * sin + dy * cos);
            (x >= 0 && x < CanvasSize && y >= 0 && y < CanvasSize).ShouldBeTrue("because the turned text fits the canvas");
            expected[y * CanvasSize + x] = unrotated[i];
        }
        inkTotal.ShouldBeGreaterThan(0);

        long difference = 0;
        for (int i = 0; i < rotated.Length; i++)
        {
            difference += Math.Abs(rotated[i] - expected[i]);
        }
        // Glyph edges antialias a little differently once turned; a misplaced line or glyph differs by far more.
        (difference / (double)inkTotal).ShouldBeLessThan(0.1);
    }
}
