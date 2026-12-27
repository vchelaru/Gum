using Gum.GueDeriving;
using Gum.Wireframe;
using Raylib_cs;
using RaylibGum.Tests.Helpers;
using Shouldly;
using System;

namespace RaylibGum.Tests.Rendering;

/// <summary>
/// A rotated raylib RectangleRuntime is the unrotated one turned counterclockwise about its position:
/// its fill draws, its corners stay round, and its dropshadow and the dropshadow's offset turn with it.
/// The same goes for the dashes of a CircleRuntime (#9990).
/// </summary>
public class RotatedRectangleDrawTests : BaseTestClass
{
    private const int CanvasSize = 200;
    private const int PivotX = 90;
    private const int PivotY = 100;

    private static readonly Color Backdrop = new((byte)30, (byte)30, (byte)30, (byte)255);

    public enum Style { Fill, Stroke, FillAndStroke, DashedStroke, HardShadow, BlurredShadow, StrokeBlurredShadow,
        StrokeHardShadow, DashedStrokeHardShadow, DashedStrokeBlurredShadow }

    [Theory]
    [InlineData(Style.Fill, 0)]
    [InlineData(Style.Fill, 14)]
    [InlineData(Style.Stroke, 0)]
    [InlineData(Style.Stroke, 14)]
    [InlineData(Style.FillAndStroke, 0)]
    [InlineData(Style.FillAndStroke, 14)]
    [InlineData(Style.DashedStroke, 0)]
    [InlineData(Style.HardShadow, 0)]
    [InlineData(Style.HardShadow, 14)]
    [InlineData(Style.BlurredShadow, 0)]
    [InlineData(Style.BlurredShadow, 14)]
    [InlineData(Style.StrokeBlurredShadow, 0)]
    [InlineData(Style.StrokeBlurredShadow, 14)]
    [InlineData(Style.StrokeHardShadow, 0)]
    [InlineData(Style.StrokeHardShadow, 14)]
    [InlineData(Style.DashedStrokeHardShadow, 0)]
    [InlineData(Style.DashedStrokeHardShadow, 14)]
    [InlineData(Style.DashedStrokeBlurredShadow, 0)]
    [InlineData(Style.DashedStrokeBlurredShadow, 14)]
    public void Draw_Rotated_MatchesTheUnrotatedDrawTurned(Style style, float cornerRadius)
    {
        ShouldMatchTheUnrotatedDrawTurned(() => CreateRectangle(style, cornerRadius));
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(true, 6)]
    public void Draw_RotatedDashedCircle_MatchesTheUnrotatedDrawTurned(bool hasShadow, float blur)
    {
        ShouldMatchTheUnrotatedDrawTurned(() => new CircleRuntime
        {
            Width = 50,
            Height = 50,
            IsFilled = false,
            StrokeColor = Color.White,
            StrokeWidth = 6,
            StrokeDashLength = 20,
            StrokeGapLength = 11,
            HasDropshadow = hasShadow,
            DropshadowColor = new Color((byte)255, (byte)0, (byte)0, (byte)255),
            DropshadowBlur = blur,
            DropshadowOffsetX = 12,
            DropshadowOffsetY = 8,
        });
    }

    private static void ShouldMatchTheUnrotatedDrawTurned(Func<GraphicalUiElement> createShape)
    {
        foreach ((float own, float parent) in new[] { (20f, 0f), (90f, 0f), (-20f, 0f), (0f, 20f), (25f, 20f) })
        {
            double radians = (own + parent) * Math.PI / 180;
            float cos = (float)Math.Cos(radians);
            float sin = (float)Math.Sin(radians);

            PixelGrid unrotated = Draw(createShape, rotation: 0, parentRotation: 0);
            PixelGrid rotated = Draw(createShape, own, parent);

            CountDrawn(unrotated).ShouldBeGreaterThan(500);
            CountPixelsUnlikeTheTurned(unrotated, rotated, cos, sin)
                .ShouldBe(0, $"rotation {own}, parent rotation {parent}");
        }
    }

    // How many pixels of rotated have a color outside the range of the 3x3 pixels at the matching place
    // in unrotated. The range allows for edges, which land on other pixel centers once turned.
    private static int CountPixelsUnlikeTheTurned(PixelGrid unrotated, PixelGrid rotated, float cos, float sin)
    {
        // A blurred shadow's mask is sampled at whole pixels, so it can be one step of its falloff off.
        const int tolerance = 30;
        int count = 0;
        for (int y = 0; y < CanvasSize; y++)
        {
            for (int x = 0; x < CanvasSize; x++)
            {
                float dx = x + 0.5f - PivotX;
                float dy = y + 0.5f - PivotY;
                int sourceX = (int)MathF.Floor(PivotX + (dx * cos) - (dy * sin));
                int sourceY = (int)MathF.Floor(PivotY + (dx * sin) + (dy * cos));

                Color low = new((byte)255, (byte)255, (byte)255, (byte)255);
                Color high = new((byte)0, (byte)0, (byte)0, (byte)255);
                for (int row = sourceY - 1; row <= sourceY + 1; row++)
                {
                    for (int column = sourceX - 1; column <= sourceX + 1; column++)
                    {
                        bool isInside = column >= 0 && column < CanvasSize && row >= 0 && row < CanvasSize;
                        Color near = isInside ? unrotated[column, row] : Backdrop;
                        low = new Color(Math.Min(low.R, near.R), Math.Min(low.G, near.G), Math.Min(low.B, near.B), (byte)255);
                        high = new Color(Math.Max(high.R, near.R), Math.Max(high.G, near.G), Math.Max(high.B, near.B), (byte)255);
                    }
                }

                Color actual = rotated[x, y];
                if (actual.R < low.R - tolerance || actual.R > high.R + tolerance ||
                    actual.G < low.G - tolerance || actual.G > high.G + tolerance ||
                    actual.B < low.B - tolerance || actual.B > high.B + tolerance)
                {
                    count++;
                }
            }
        }
        return count;
    }

    private static int CountDrawn(PixelGrid pixels)
    {
        int count = 0;
        foreach (Color pixel in pixels.Pixels)
        {
            if (pixel.R > Backdrop.R + 20 || pixel.G > Backdrop.G + 20)
            {
                count++;
            }
        }
        return count;
    }

    private static PixelGrid Draw(Func<GraphicalUiElement> createShape, float rotation, float parentRotation) =>
        RaylibPixelHarness.Render(CanvasSize, CanvasSize, Backdrop, container =>
        {
            ContainerRuntime parent = new()
            {
                X = PivotX, Y = PivotY, Width = 0, Height = 0, Rotation = parentRotation,
            };
            GraphicalUiElement shape = createShape();
            shape.Rotation = rotation;
            parent.AddChild(shape);
            container.AddChild(parent);
        });

    private static RectangleRuntime CreateRectangle(Style style, float cornerRadius)
    {
        bool isDashed = style is Style.DashedStroke or Style.DashedStrokeHardShadow or Style.DashedStrokeBlurredShadow;
        bool isHardShadow = style is Style.HardShadow or Style.StrokeHardShadow or Style.DashedStrokeHardShadow;
        bool isBlurredShadow = style is Style.BlurredShadow or Style.StrokeBlurredShadow or Style.DashedStrokeBlurredShadow;
        return new RectangleRuntime
        {
            Width = 60,
            Height = 40,
            CornerRadius = cornerRadius,
            IsFilled = style is Style.Fill or Style.FillAndStroke or Style.HardShadow or Style.BlurredShadow,
            FillColor = new Color((byte)0, (byte)200, (byte)0, (byte)255),
            StrokeColor = Color.White,
            StrokeWidth = style is Style.Fill or Style.HardShadow or Style.BlurredShadow ? 0 : 6,
            StrokeDashLength = isDashed ? 12 : 0,
            StrokeGapLength = isDashed ? 7 : 0,
            HasDropshadow = isHardShadow || isBlurredShadow,
            DropshadowColor = new Color((byte)255, (byte)0, (byte)0, (byte)255),
            DropshadowBlur = isHardShadow ? 0 : 10,
            DropshadowOffsetX = 12,
            DropshadowOffsetY = 8,
        };
    }
}
