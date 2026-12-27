using Gum.GueDeriving;
using Raylib_cs;
using RaylibGum.Tests.Helpers;
using Shouldly;
using System;

namespace RaylibGum.Tests.Rendering;

/// <summary>
/// The outline of a raylib RectangleRuntime with a CornerRadius lies inside the rectangle, with the
/// radius at its outer edge, as on MonoGame (#9950).
/// </summary>
public class RoundedRectangleStrokeDrawTests : BaseTestClass
{
    private const int CanvasSize = 120;
    private const int Left = 30;
    private const int Top = 40;
    private const int Width = 60;
    private const int Height = 40;

    private static readonly Color Backdrop = new((byte)30, (byte)30, (byte)30, (byte)255);
    private static readonly Color Fill = new((byte)0, (byte)200, (byte)0, (byte)255);

    [Theory]
    [InlineData(14, 5)]
    [InlineData(14, 1)]
    [InlineData(14, 2.5f)]
    [InlineData(4, 10)]     // the radius is smaller than the stroke, so the inner corners are square
    [InlineData(14, 20)]    // half the height: nothing is left inside
    [InlineData(14, 30)]
    [InlineData(20, 5)]     // half the height: the short sides are half circles
    [InlineData(50, 5)]     // limited to half the height
    public void Draw_RoundedStroke_CoversTheBandInsideTheRectangle(float cornerRadius, float strokeWidth)
    {
        PixelGrid outlineOnly = Draw(cornerRadius, strokeWidth, isFilled: false);
        PixelGrid filled = Draw(cornerRadius, strokeWidth, isFilled: true);

        for (int y = 0; y < CanvasSize; y++)
        {
            for (int x = 0; x < CanvasSize; x++)
            {
                float distance = DistanceInside(x + 0.5f, y + 0.5f, cornerRadius);
                float fromInnerEdge = distance - strokeWidth;
                // The arcs are drawn as short straight lines, so a pixel this close to an edge can go either way.
                const float unsure = 0.3f;
                if (MathF.Abs(distance) < unsure || MathF.Abs(fromInnerEdge) < unsure)
                {
                    continue;
                }

                Color outside = distance < 0 ? Backdrop : Color.White;
                outlineOnly.ShouldMatchPixel(x, y, fromInnerEdge > 0 ? Backdrop : outside);
                filled.ShouldMatchPixel(x, y, fromInnerEdge > 0 ? Fill : outside);
            }
        }
    }

    [Fact]
    public void Draw_TranslucentRoundedStrokeWithFill_MeetsTheFillWithoutAGapOrOverlap()
    {
        Color translucent = new((byte)255, (byte)255, (byte)255, (byte)128);
        Color overBackdrop = new((byte)143, (byte)143, (byte)143, (byte)255);

        foreach (float rotation in new[] { 0f, 20f })
        {
            PixelGrid pixels = Draw(cornerRadius: 14, strokeWidth: 5, isFilled: true, translucent, rotation);

            foreach (Color pixel in pixels.Pixels)
            {
                bool isExpected = IsNear(pixel, Backdrop) || IsNear(pixel, Fill) || IsNear(pixel, overBackdrop);
                isExpected.ShouldBeTrue($"rotation {rotation}: ({pixel.R},{pixel.G},{pixel.B})");
            }
            CountHoles(pixels).ShouldBe(0, $"rotation {rotation}");
        }
    }

    [Fact]
    public void Draw_BlurredShadowOfRoundedStroke_HasTheSizeOfTheRectangle()
    {
        PixelGrid pixels = RaylibPixelHarness.Render(CanvasSize, CanvasSize, Backdrop, container =>
            container.AddChild(new RectangleRuntime
            {
                X = Left,
                Y = Top,
                Width = Width,
                Height = Height,
                CornerRadius = 14,
                IsFilled = false,
                StrokeColor = new Color((byte)0, (byte)0, (byte)255, (byte)255),
                StrokeWidth = 8,
                HasDropshadow = true,
                DropshadowColor = Color.Red,
                DropshadowBlur = 2,
                // Clear of the outline itself, whose right part would cover the shadow's left part.
                DropshadowOffsetX = 0,
                DropshadowOffsetY = 30,
            }));

        int x = Left + (Width / 2);
        int shadowBottom = Top + Height + 30;
        ((int)pixels[x, shadowBottom - 4].R).ShouldBeGreaterThan(200, "middle of the shadow's lower band");
        ((int)pixels[x, shadowBottom + 3].R).ShouldBeLessThan(60, "below the shadow");
    }

    // How far the point is inside the rounded rectangle, negative when it is outside.
    private static float DistanceInside(float x, float y, float cornerRadius)
    {
        float radius = MathF.Min(cornerRadius, Height / 2f);
        float dx = MathF.Abs(x - (Left + (Width / 2f))) - ((Width / 2f) - radius);
        float dy = MathF.Abs(y - (Top + (Height / 2f))) - ((Height / 2f) - radius);
        float beyondX = MathF.Max(dx, 0);
        float beyondY = MathF.Max(dy, 0);
        return radius - MathF.Sqrt((beyondX * beyondX) + (beyondY * beyondY)) - MathF.Min(MathF.Max(dx, dy), 0);
    }

    // Backdrop pixels with something drawn on both sides of them in their row.
    private static int CountHoles(PixelGrid pixels)
    {
        int count = 0;
        for (int y = 0; y < CanvasSize; y++)
        {
            int first = -1;
            int last = -1;
            for (int x = 0; x < CanvasSize; x++)
            {
                if (!IsNear(pixels[x, y], Backdrop))
                {
                    first = first < 0 ? x : first;
                    last = x;
                }
            }
            for (int x = first; x >= 0 && x <= last; x++)
            {
                if (IsNear(pixels[x, y], Backdrop))
                {
                    count++;
                }
            }
        }
        return count;
    }

    private static bool IsNear(Color a, Color b) =>
        Math.Abs(a.R - b.R) <= 12 && Math.Abs(a.G - b.G) <= 12 && Math.Abs(a.B - b.B) <= 12;

    private static PixelGrid Draw(float cornerRadius, float strokeWidth, bool isFilled, Color? strokeColor = null,
        float rotation = 0) =>
        RaylibPixelHarness.Render(CanvasSize, CanvasSize, Backdrop, container =>
            container.AddChild(new RectangleRuntime
            {
                X = Left,
                Y = Top,
                Width = Width,
                Height = Height,
                CornerRadius = cornerRadius,
                Rotation = rotation,
                IsFilled = isFilled,
                FillColor = Fill,
                StrokeColor = strokeColor ?? Color.White,
                StrokeWidth = strokeWidth,
            }));
}
