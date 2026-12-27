using Gum.GueDeriving;
using Gum.Wireframe;
using Shouldly;
using SkiaSharp;
using System;

namespace SkiaGum.Tests.GueDeriving;

/// <summary>
/// The dropshadow of a Rectangle or Circle with a fill and an outline is as large as the shape (#9962), so it is
/// the shadow the same shape casts without its outline.
/// </summary>
public class OutlinedFillShadowTests : BaseTestClass
{
    private const int CanvasSize = 240;
    // Far enough that the shadow is clear of the shape at every rotation used here.
    private const int ShadowOffset = 110;

    public enum ShapeKind { Rectangle, RoundedRectangle, CustomCorners, Circle }

    public enum FillKind { Solid, Translucent, Gradient, GradientToTranslucent }

    [Theory]
    [InlineData(ShapeKind.Rectangle, FillKind.Solid, 0f)]
    [InlineData(ShapeKind.Rectangle, FillKind.Solid, 6f)]
    [InlineData(ShapeKind.Rectangle, FillKind.Translucent, 0f)]
    [InlineData(ShapeKind.Rectangle, FillKind.GradientToTranslucent, 6f)]
    [InlineData(ShapeKind.RoundedRectangle, FillKind.Solid, 0f)]
    [InlineData(ShapeKind.RoundedRectangle, FillKind.Solid, 6f)]
    [InlineData(ShapeKind.RoundedRectangle, FillKind.Translucent, 6f)]
    [InlineData(ShapeKind.RoundedRectangle, FillKind.Gradient, 6f)]
    [InlineData(ShapeKind.RoundedRectangle, FillKind.GradientToTranslucent, 0f)]
    [InlineData(ShapeKind.CustomCorners, FillKind.Solid, 0f)]
    [InlineData(ShapeKind.CustomCorners, FillKind.Solid, 6f)]
    [InlineData(ShapeKind.Circle, FillKind.Solid, 0f)]
    [InlineData(ShapeKind.Circle, FillKind.Solid, 6f)]
    [InlineData(ShapeKind.Circle, FillKind.Translucent, 0f)]
    [InlineData(ShapeKind.Circle, FillKind.GradientToTranslucent, 6f)]
    public void Shadow_OfAFillWithAnOutline_IsTheShadowWithoutTheOutline(ShapeKind kind, FillKind fill, float blur)
    {
        foreach (float rotation in new[] { 0f, 20f, 90f })
        {
            // 25 is more than half the height, so the outline leaves no fill to see.
            foreach (float strokeWidth in new[] { 8f, 25f })
            {
                using SKBitmap expected = Draw(kind, fill, blur, rotation, strokeWidth: 0);
                using SKBitmap actual = Draw(kind, fill, blur, rotation, strokeWidth);

                int shadowPixels = 0;
                for (int y = 0; y < CanvasSize; y++)
                {
                    for (int x = 0; x < CanvasSize; x++)
                    {
                        // The shape has no red and the outline is blue, so red is the shadow.
                        int wanted = expected.GetPixel(x, y).Red;
                        shadowPixels += wanted > 20 ? 1 : 0;
                        // The edge pixels of a turned shadow come out slightly apart in the two draws.
                        Math.Abs(actual.GetPixel(x, y).Red - wanted)
                            .ShouldBeLessThanOrEqualTo(30, $"({x},{y}), rotation {rotation}, outline {strokeWidth}");
                    }
                }
                shadowPixels.ShouldBeGreaterThan(500);
            }
        }
    }

    [Fact]
    public void Shadow_WhenTheOutlineIsAddedAfterADraw_KeepsItsSize()
    {
        using SKBitmap expected = Draw(ShapeKind.Rectangle, FillKind.Solid, blur: 0, rotation: 0, strokeWidth: 8);
        using SKBitmap actual = Draw(ShapeKind.Rectangle, FillKind.Solid, blur: 0, rotation: 0, strokeWidth: 0,
            afterFirstDraw: shape => ((RectangleRuntime)shape).StrokeWidth = 8);

        actual.Bytes.ShouldBe(expected.Bytes);
    }

    // As on MonoGame and raylib, the fill is added to its shadow, not drawn over it.
    [Fact]
    public void Shadow_UnderAnAdditiveFillWithAnOutline_IsAddedToTheFill()
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(CanvasSize, CanvasSize));
        Gum.GumService.Default.Initialize(surface.Canvas, CanvasSize, CanvasSize);
        RectangleRuntime shape = new RectangleRuntime
        {
            X = 20, Y = 20, Width = 60, Height = 40, IsFilled = true, FillColor = new SKColor(0, 100, 0),
            StrokeColor = SKColors.Blue, StrokeWidth = 8, Blend = Gum.RenderingLibrary.Blend.Additive,
            HasDropshadow = true, DropshadowColor = new SKColor(200, 0, 0), DropshadowOffsetX = 10, DropshadowOffsetY = 0,
            DropshadowBlur = 0,
        };
        Gum.GumService.Default.Root.Children.Add(shape);
        surface.Canvas.Clear(new SKColor(0, 0, 30));

        Gum.GumService.Default.Draw();

        using SKBitmap bitmap = SKBitmap.FromImage(surface.Snapshot());
        Gum.GumService.Default.Root.Children.Clear();
        bitmap.GetPixel(50, 40).ShouldBe(new SKColor(200, 100, 30));
    }

    // The shape is 60 by 40 (a circle 48 by 48) with its top-left at (20, 180).
    private static SKBitmap Draw(ShapeKind kind, FillKind fill, float blur, float rotation, float strokeWidth,
        Action<GraphicalUiElement>? afterFirstDraw = null)
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(CanvasSize, CanvasSize));
        Gum.GumService.Default.Initialize(surface.Canvas, CanvasSize, CanvasSize);
        SKColor fillColor = new SKColor(0, 200, 0, fill == FillKind.Translucent ? (byte)120 : (byte)255);
        GraphicalUiElement shape;
        if (kind == ShapeKind.Circle)
        {
            shape = new CircleRuntime
            {
                Width = 48, Height = 48, IsFilled = true, FillColor = fillColor, StrokeColor = SKColors.Blue, StrokeWidth = strokeWidth,
            };
        }
        else
        {
            shape = new RectangleRuntime
            {
                Width = 60, Height = 40, CornerRadius = kind == ShapeKind.Rectangle ? 0 : 12,
                CustomRadiusTopLeft = kind == ShapeKind.CustomCorners ? 2 : null,
                IsFilled = true, FillColor = fillColor, StrokeColor = SKColors.Blue, StrokeWidth = strokeWidth,
            };
        }
        shape.X = 20;
        shape.Y = 180;
        shape.Rotation = rotation;
        if (fill is FillKind.Gradient or FillKind.GradientToTranslucent)
        {
            shape.SetProperty("UseGradient", true);
            shape.SetProperty("GradientX2", 50f);
            shape.SetProperty("Red2", 0);
            shape.SetProperty("Green2", 80);
            shape.SetProperty("Blue2", 0);
            shape.SetProperty("Alpha2", fill == FillKind.Gradient ? 255 : 60);
        }
        shape.SetProperty("HasDropshadow", true);
        shape.SetProperty("DropshadowRed", 255);
        shape.SetProperty("DropshadowGreen", 0);
        shape.SetProperty("DropshadowBlue", 0);
        shape.SetProperty("DropshadowAlpha", 255);
        shape.SetProperty("DropshadowBlur", blur);
        shape.SetProperty("DropshadowOffsetX", (float)ShadowOffset);
        shape.SetProperty("DropshadowOffsetY", 0f);
        Gum.GumService.Default.Root.Children.Add(shape);

        surface.Canvas.Clear(SKColors.Black);
        Gum.GumService.Default.Draw();
        if (afterFirstDraw != null)
        {
            afterFirstDraw(shape);
            surface.Canvas.Clear(SKColors.Black);
            Gum.GumService.Default.Draw();
        }
        using SKImage image = surface.Snapshot();
        Gum.GumService.Default.Root.Children.Clear();
        return SKBitmap.FromImage(image);
    }
}
