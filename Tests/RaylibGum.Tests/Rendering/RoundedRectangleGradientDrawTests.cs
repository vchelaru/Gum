using Gum.GueDeriving;
using Raylib_cs;
using RaylibGum.Tests.Helpers;
using RenderingLibrary.Graphics;
using Shouldly;
using System;

namespace RaylibGum.Tests.Rendering;

/// <summary>
/// Gradient fills and dashed strokes of a raylib RectangleRuntime follow its CornerRadius, as on
/// MonoGame and Skia (#9954).
/// </summary>
public class RoundedRectangleGradientDrawTests : BaseTestClass
{
    private const int CanvasSize = 120;
    // The rectangle's top-left, which it turns about.
    private const int PivotX = 40;
    private const int PivotY = 70;
    // How far around the rectangle the pixels are checked.
    private const int Margin = 9;
    private const int Width = 60;
    private const int Height = 40;

    private static readonly Color Backdrop = new((byte)30, (byte)30, (byte)30, (byte)255);

    [Theory]
    [InlineData(GradientType.Linear, 14, 0, 255)]
    [InlineData(GradientType.Linear, 14, 5, 255)]
    [InlineData(GradientType.Linear, 14, 0, 60)]
    [InlineData(GradientType.Linear, 14, 5, 60)]
    [InlineData(GradientType.Linear, 4, 10, 255)]   // the radius is smaller than the stroke
    [InlineData(GradientType.Linear, 20, 0, 255)]   // half the height
    [InlineData(GradientType.Linear, 5000, 5, 60)]  // limited to half the height
    [InlineData(GradientType.Radial, 14, 0, 255)]
    [InlineData(GradientType.Radial, 14, 5, 255)]
    [InlineData(GradientType.Radial, 14, 0, 60)]
    [InlineData(GradientType.Radial, 14, 5, 60)]
    [InlineData(GradientType.Radial, 4, 10, 255)]
    [InlineData(GradientType.Radial, 20, 0, 255)]
    [InlineData(GradientType.Radial, 5000, 5, 60)]
    public void Draw_GradientWithCornerRadius_FillsTheRoundedShapeInsideTheStroke(
        GradientType gradientType, float cornerRadius, float strokeWidth, int endAlpha)
    {
        foreach (float rotation in new[] { 0f, 90f })
        {
            PixelGrid pixels = RaylibPixelHarness.Render(CanvasSize, CanvasSize, Backdrop, container =>
            {
                RectangleRuntime rectangle = CreateRectangle(cornerRadius, strokeWidth, rotation);
                rectangle.IsFilled = true;
                rectangle.UseGradient = true;
                rectangle.GradientType = gradientType;
                rectangle.SetProperty("Red1", 255);
                rectangle.SetProperty("Green1", 0);
                rectangle.SetProperty("Blue1", 0);
                rectangle.SetProperty("Red2", 0);
                rectangle.SetProperty("Green2", 0);
                rectangle.SetProperty("Blue2", 255);
                rectangle.SetProperty("Alpha2", endAlpha);
                rectangle.GradientX1 = gradientType == GradientType.Linear ? 10 : 30;
                rectangle.GradientY1 = gradientType == GradientType.Linear ? 5 : 20;
                rectangle.GradientX2 = 50;
                rectangle.GradientY2 = 35;
                rectangle.GradientInnerRadius = 4;
                rectangle.GradientOuterRadius = 34;
                container.AddChild(rectangle);
            });

            ForEachPixelClearOfTheEdges(cornerRadius, strokeWidth, rotation, (localX, localY, x, y, distance) =>
            {
                Color expected = Color.White;
                if (distance < 0)
                {
                    expected = Backdrop;
                }
                else if (distance > strokeWidth)
                {
                    expected = GradientOverBackdrop(gradientType, localX, localY, endAlpha);
                }
                // A radial gradient is a mesh of 4 pixel cells, so it is a little off where the inner circle ends.
                pixels.ShouldMatchPixel(x, y, expected, tolerance: 16);
            });
        }
    }

    [Theory]
    [InlineData(14, 5)]
    [InlineData(20, 5)]
    [InlineData(5000, 5)]
    public void Draw_DashedStrokeWithCornerRadius_FollowsTheRoundedEdge(float cornerRadius, float strokeWidth)
    {
        const float dashLength = 12;
        const float gapLength = 7;
        foreach (float rotation in new[] { 0f, 90f })
        {
            PixelGrid pixels = DrawDashed(cornerRadius, strokeWidth, rotation, dashLength, gapLength);

            int dashPixels = 0;
            int bandPixels = 0;
            ForEachPixelClearOfTheEdges(cornerRadius, strokeWidth, rotation, (_, _, x, y, distance) =>
            {
                if (distance < 0 || distance > strokeWidth)
                {
                    pixels.ShouldMatchPixel(x, y, Backdrop);
                }
                else
                {
                    bandPixels++;
                    dashPixels += pixels[x, y].R > 200 ? 1 : 0;
                }
            });

            // Where the pattern is cut off at its start moves this by up to one gap.
            ((double)dashPixels / bandPixels).ShouldBe(dashLength / (dashLength + gapLength), 0.08);
        }
    }

    [Theory]
    [InlineData(14, 5)]
    [InlineData(5000, 5)]
    [InlineData(4, 10)]
    public void Draw_OneDashAroundTheWholeRoundedEdge_MatchesTheSolidStroke(float cornerRadius, float strokeWidth)
    {
        PixelGrid solid = DrawDashed(cornerRadius, strokeWidth, rotation: 0, dashLength: 0, gapLength: 0);
        PixelGrid dashed = DrawDashed(cornerRadius, strokeWidth, rotation: 0, dashLength: 1000, gapLength: 1);

        dashed.CountDifferences(solid).ShouldBe(0);
    }

    private static PixelGrid DrawDashed(float cornerRadius, float strokeWidth, float rotation, float dashLength,
        float gapLength) =>
        RaylibPixelHarness.Render(CanvasSize, CanvasSize, Backdrop, container =>
        {
            RectangleRuntime rectangle = CreateRectangle(cornerRadius, strokeWidth, rotation);
            rectangle.IsFilled = false;
            rectangle.StrokeDashLength = dashLength;
            rectangle.StrokeGapLength = gapLength;
            container.AddChild(rectangle);
        });

    private static RectangleRuntime CreateRectangle(float cornerRadius, float strokeWidth, float rotation) => new()
    {
        X = PivotX,
        Y = PivotY,
        Width = Width,
        Height = Height,
        Rotation = rotation,
        CornerRadius = cornerRadius,
        StrokeColor = Color.White,
        StrokeWidth = strokeWidth,
    };

    // Passes the pixel's middle in the rectangle's own coordinates, its place on the canvas for a rotation of
    // 0 or 90, and how far it is inside the rectangle's edge.
    private static void ForEachPixelClearOfTheEdges(float cornerRadius, float strokeWidth, float rotation,
        Action<float, float, int, int, float> check)
    {
        // The arcs are drawn as short straight lines, so a pixel this close to an edge can go either way.
        const float unsure = 0.3f;
        for (int row = -Margin; row < Height + Margin; row++)
        {
            for (int column = -Margin; column < Width + Margin; column++)
            {
                float localX = column + 0.5f;
                float localY = row + 0.5f;
                float distance = DistanceInside(localX, localY, cornerRadius);
                if (MathF.Abs(distance) < unsure || MathF.Abs(distance - strokeWidth) < unsure)
                {
                    continue;
                }
                int x = rotation == 0 ? PivotX + column : PivotX + row;
                int y = rotation == 0 ? PivotY + row : PivotY - column - 1;
                check(localX, localY, x, y, distance);
            }
        }
    }

    private static Color GradientOverBackdrop(GradientType gradientType, float x, float y, int endAlpha)
    {
        float t;
        if (gradientType == GradientType.Linear)
        {
            t = (((x - 10) * 40) + ((y - 5) * 30)) / ((40 * 40) + (30 * 30));
        }
        else
        {
            t = (MathF.Sqrt(((x - 30) * (x - 30)) + ((y - 20) * (y - 20))) - 4) / 30;
        }
        t = Math.Clamp(t, 0f, 1f);
        float alpha = (255 + ((endAlpha - 255) * t)) / 255f;
        byte red = (byte)((255 * (1 - t) * alpha) + (Backdrop.R * (1 - alpha)));
        byte green = (byte)(Backdrop.G * (1 - alpha));
        byte blue = (byte)((255 * t * alpha) + (Backdrop.B * (1 - alpha)));
        return new Color(red, green, blue, (byte)255);
    }

    // How far the point is inside the rounded rectangle, negative when it is outside.
    private static float DistanceInside(float x, float y, float cornerRadius)
    {
        float radius = MathF.Min(cornerRadius, Height / 2f);
        float dx = MathF.Abs(x - (Width / 2f)) - ((Width / 2f) - radius);
        float dy = MathF.Abs(y - (Height / 2f)) - ((Height / 2f) - radius);
        float beyondX = MathF.Max(dx, 0);
        float beyondY = MathF.Max(dy, 0);
        return radius - MathF.Sqrt((beyondX * beyondX) + (beyondY * beyondY)) - MathF.Min(MathF.Max(dx, dy), 0);
    }
}
