using Gum.GueDeriving;
using Shouldly;
using SkiaSharp;
using System;

namespace SkiaGum.Tests.GueDeriving;

/// <summary>
/// The outer corners of a Rectangle's outline have the radius CornerRadius, also when the outline is at least twice
/// as wide as that (#9966). The same rectangle filled, without an outline, shows where they are.
/// </summary>
public class ThickOutlineCornerTests : BaseTestClass
{
    private const int CanvasSize = 240;

    public enum OutlineKind { Solid, WithFill, Dashed, Gradient, CustomCorners }

    [Theory]
    [InlineData(OutlineKind.Solid, 4, 10)]
    [InlineData(OutlineKind.Solid, 10, 20)]
    [InlineData(OutlineKind.WithFill, 6, 16)]
    [InlineData(OutlineKind.Dashed, 8, 20)]
    [InlineData(OutlineKind.Gradient, 6, 16)]
    [InlineData(OutlineKind.CustomCorners, 6, 18)]
    public void Outline_StaysInsideTheRoundedCorners(OutlineKind kind, float cornerRadius, float strokeWidth)
    {
        foreach (float rotation in new[] { 0f, 20f })
        {
            foreach (float blur in new[] { 0f, 5f })
            {
                using SKBitmap filled = Draw(kind, cornerRadius, strokeWidth: 0, rotation, blur);
                using SKBitmap outlined = Draw(kind, cornerRadius, strokeWidth, rotation, blur);

                for (int y = 0; y < CanvasSize; y++)
                {
                    for (int x = 0; x < CanvasSize; x++)
                    {
                        // Green is the shape and red without green is its shadow.
                        SKColor wanted = filled.GetPixel(x, y);
                        SKColor actual = outlined.GetPixel(x, y);
                        string where = $"({x},{y}), rotation {rotation}, blur {blur}";
                        // The two draws antialias a turned edge differently, by up to about 40 levels.
                        ((int)actual.Green).ShouldBeLessThanOrEqualTo(wanted.Green + 60, where);
                        ((int)actual.Red).ShouldBeLessThanOrEqualTo(wanted.Red + 60, where);
                        if (kind == OutlineKind.WithFill && wanted.Green == 255)
                        {
                            // The turned edge between the fill and the outline is antialiased twice.
                            ((int)actual.Green).ShouldBeGreaterThan(180, where);
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void Outline_WhenTheRadiusChangesAfterADraw_HasTheNewCorners()
    {
        using SKBitmap expected = Draw(OutlineKind.Solid, cornerRadius: 8, strokeWidth: 20, rotation: 0, blur: 0);
        using SKBitmap actual = Draw(OutlineKind.Solid, cornerRadius: 3, strokeWidth: 20, rotation: 0, blur: 0,
            afterFirstDraw: rectangle => rectangle.CornerRadius = 8);

        actual.Bytes.ShouldBe(expected.Bytes);
    }

    // Without an outline the rectangle is filled, whatever the kind.
    private static SKBitmap Draw(OutlineKind kind, float cornerRadius, float strokeWidth, float rotation, float blur,
        Action<RectangleRuntime>? afterFirstDraw = null)
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(CanvasSize, CanvasSize));
        Gum.GumService.Default.Initialize(surface.Canvas, CanvasSize, CanvasSize);
        RectangleRuntime rectangle = new RectangleRuntime
        {
            X = 20, Y = 60, Width = 80, Height = 50, Rotation = rotation, CornerRadius = cornerRadius,
            IsFilled = strokeWidth == 0 || kind == OutlineKind.WithFill,
            FillColor = SKColors.White, StrokeColor = SKColors.White, StrokeWidth = strokeWidth,
            StrokeDashLength = kind == OutlineKind.Dashed ? 14 : 0, StrokeGapLength = kind == OutlineKind.Dashed ? 6 : 0,
            HasDropshadow = true, DropshadowColor = SKColors.Red, DropshadowOffsetX = 110, DropshadowOffsetY = 40,
            DropshadowBlur = blur,
        };
        if (kind == OutlineKind.Gradient)
        {
            rectangle.UseGradient = true;
            rectangle.GradientX2 = 80;
            rectangle.Red2 = 255;
            rectangle.Green2 = 255;
            rectangle.Blue2 = 0;
            rectangle.Alpha2 = 255;
        }
        if (kind == OutlineKind.CustomCorners)
        {
            rectangle.CustomRadiusTopLeft = 0;
            rectangle.CustomRadiusTopRight = 5;
            rectangle.CustomRadiusBottomRight = 9;
            rectangle.CustomRadiusBottomLeft = 20;
        }
        Gum.GumService.Default.Root.Children.Add(rectangle);
        surface.Canvas.Clear(SKColors.Black);
        Gum.GumService.Default.Draw();
        if (afterFirstDraw != null)
        {
            afterFirstDraw(rectangle);
            surface.Canvas.Clear(SKColors.Black);
            Gum.GumService.Default.Draw();
        }

        SKBitmap bitmap = SKBitmap.FromImage(surface.Snapshot());
        Gum.GumService.Default.Root.Children.Clear();
        return bitmap;
    }
}
