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
/// Font hinting snaps glyph outlines to the device pixel grid, so even raw SkiaSharp text turned a quarter does
/// not match its upright ink pixel for pixel (#9075). The comparison box-blurs both renders first, which keeps a
/// misplaced line far above the bound while the hinting difference stays well under it.
/// </summary>
public class TextRotatedLinesInkTests
{
    const int CanvasSize = 240;
    const string Lines = "ab\nabcdef\nW\nabc";
    const int BlurRadius = 2;

    // Measured on Windows (blurred): hinting alone gives up to 0.16 at a quarter turn and 0.28 at 45 degrees, while
    // lines misplaced by a line height nudge of 0.2 give 1.15 or more.
    const double QuarterTurnBound = 0.3;
    // Off the pixel grid every antialiased edge also resamples, so the 45 degree match is looser.
    const double Bound45 = 0.5;

    // A bundled font, so every OS draws the same glyph outlines (the system "Arial" differs per OS).
    static readonly SKTypeface Font = SKTypeface.FromFile(
        Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts", "LiberationSans-Regular.ttf"));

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
        // A missing file gives null, and Text would then silently fall back to a system font.
        Font.ShouldNotBeNull();
        Text sut = new Text();
        sut.Typeface = Font;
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
        unrotated = BoxBlur(unrotated);
        rotated = BoxBlur(rotated);
        (float fromX, float fromY) = OriginFor(0);
        (float toX, float toY) = OriginFor(rotation);
        double radians = rotation * Math.PI / 180;
        double cos = Math.Cos(radians);
        double sin = Math.Sin(radians);

        long inkTotal = InkTotal(unrotated);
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

    static long InkTotal(byte[] alpha)
    {
        long total = 0;
        foreach (byte value in alpha)
        {
            total += value;
        }
        return total;
    }

    // A square box blur turns with the image, so it does not bias any rotation.
    static byte[] BoxBlur(byte[] alpha)
    {
        const int span = 2 * BlurRadius + 1;
        byte[] blurred = new byte[alpha.Length];
        for (int y = 0; y < CanvasSize; y++)
        {
            for (int x = 0; x < CanvasSize; x++)
            {
                int sum = 0;
                for (int j = Math.Max(0, y - BlurRadius); j <= Math.Min(CanvasSize - 1, y + BlurRadius); j++)
                {
                    for (int i = Math.Max(0, x - BlurRadius); i <= Math.Min(CanvasSize - 1, x + BlurRadius); i++)
                    {
                        sum += alpha[j * CanvasSize + i];
                    }
                }
                blurred[y * CanvasSize + x] = (byte)(sum / (span * span));
            }
        }
        return blurred;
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

        TurnedDifference(unrotated, rotated, rotation).ShouldBeLessThan(QuarterTurnBound);
    }

    [Theory]
    [InlineData(90, VerticalAlignment.Bottom)]
    [InlineData(180, VerticalAlignment.Center)]
    [InlineData(270, VerticalAlignment.Bottom)]
    public void Render_QuarterTurnedVerticallyAlignedLines_TurnTheAlignmentOffset(float rotation, VerticalAlignment verticalAlignment)
    {
        // Height 100 leaves room under the block, so the vertical alignment offset is not zero and must turn too.
        byte[] unrotated = RenderAlpha(0, HorizontalAlignment.Center, 1, text => text.VerticalAlignment = verticalAlignment);
        byte[] rotated = RenderAlpha(rotation, HorizontalAlignment.Center, 1, text => text.VerticalAlignment = verticalAlignment);

        TurnedDifference(unrotated, rotated, rotation).ShouldBeLessThan(QuarterTurnBound);
    }

    [Theory]
    [InlineData(90f)]
    [InlineData(180f)]
    [InlineData(270f)]
    [InlineData(45f)]
    public void Render_MisplacedLines_ExceedTheBound(float rotation)
    {
        byte[] unrotated = RenderAlpha(0, HorizontalAlignment.Center, 1);
        // Line height nudged by 0.2 moves lines 2 to 4 by about 4 to 12 pixels, the size of a real placement bug.
        byte[] misplaced = RenderAlpha(rotation, HorizontalAlignment.Center, 1.2f);

        TurnedDifference(unrotated, misplaced, rotation).ShouldBeGreaterThan(rotation == 45 ? Bound45 : QuarterTurnBound);
    }

    [Theory]
    [InlineData(HorizontalAlignment.Center, 1f)]
    [InlineData(HorizontalAlignment.Right, 1.9f)]
    public void Render_Lines45_MatchTheUnrotatedInkTurnedAboutTheOrigin(HorizontalAlignment horizontalAlignment, float lineHeightMultiplier)
    {
        byte[] unrotated = RenderAlpha(0, horizontalAlignment, lineHeightMultiplier);
        byte[] rotated = RenderAlpha(45, horizontalAlignment, lineHeightMultiplier);

        TurnedDifference(unrotated, rotated, 45).ShouldBeLessThan(Bound45);
    }

    [Theory]
    [InlineData(90f)]
    [InlineData(180f)]
    [InlineData(270f)]
    [InlineData(45f)]
    public void Render_RotatedDropshadow_TurnsWithTheText(float rotation)
    {
        Action<Text> shadow = text =>
        {
            text.HasDropshadow = true;
            text.DropshadowOffsetX = 6;
            text.DropshadowOffsetY = 10;
            // Text's shadow color defaults to transparent, which would draw no shadow ink at all.
            text.DropshadowColor = SKColors.Black;
        };
        byte[] unrotated = RenderAlpha(0, HorizontalAlignment.Center, 1, shadow);
        byte[] rotated = RenderAlpha(rotation, HorizontalAlignment.Center, 1, shadow);

        // The offset shadow must add ink of its own, or the comparison only checks the plain text.
        double shadowInk = InkTotal(unrotated) / (double)InkTotal(RenderAlpha(0, HorizontalAlignment.Center, 1));
        shadowInk.ShouldBeGreaterThan(1.3);
        // Measured on Windows: an offset left in screen space scores 0.59 to 0.68 at the quarter turns (turned: up to
        // 0.17) and 0.43 at 45 degrees, under Bound45, so only the quarter turns catch that defect.

        TurnedDifference(unrotated, rotated, rotation).ShouldBeLessThan(rotation == 45 ? Bound45 : QuarterTurnBound);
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

        TurnedDifference(unrotated, rotated, rotation).ShouldBeLessThan(rotation == 45 ? Bound45 : QuarterTurnBound);
    }
}
