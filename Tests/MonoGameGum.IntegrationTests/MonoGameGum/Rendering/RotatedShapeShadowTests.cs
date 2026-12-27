using Gum.GueDeriving;
using Gum.Wireframe;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using Shouldly;
using System;
using Xunit;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Rendering;

/// <summary>
/// Issue #9953: a rotated shape's drop shadow and its offset turn with the shape, as on Skia, so a shape
/// turned 90 degrees draws the pixels of the unrotated one turned 90 degrees. Issue #9990: so do a circle's dashes.
/// Real GL, Apos.Shapes.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class RotatedShapeShadowTests : BaseTestClass
{
    private const int CaptureSize = 160;
    // The shape's top-left, which it turns about. In the middle, so the canvas maps to itself when turned.
    private const int Pivot = CaptureSize / 2;
    private const int Tolerance = 12;
    // Apos.Shapes measures the soft edge of a stretched shape once per 2x2 block of screen pixels, so an arc in a
    // box that isn't square gets slightly different edges when it is turned, or moved by one pixel.
    private const int StretchedTolerance = 30;

    public enum ShapeKind { Rectangle, RoundedRectangle, RectangleOutline, Circle, CircleOutline, Arc, WideArc, DashedRectangle, DashedArc, DashedCircle, DashedGradientCircle }

    [Theory]
    [InlineData(ShapeKind.Rectangle, 0f)]
    [InlineData(ShapeKind.Rectangle, 10f)]
    [InlineData(ShapeKind.RoundedRectangle, 0f)]
    [InlineData(ShapeKind.RoundedRectangle, 6f)]
    [InlineData(ShapeKind.RectangleOutline, 0f)]
    [InlineData(ShapeKind.RectangleOutline, 6f)]
    [InlineData(ShapeKind.Circle, 0f)]
    [InlineData(ShapeKind.Circle, 6f)]
    [InlineData(ShapeKind.CircleOutline, 6f)]
    [InlineData(ShapeKind.Arc, 0f)]
    [InlineData(ShapeKind.Arc, 6f)]
    [InlineData(ShapeKind.WideArc, 6f)]
    [InlineData(ShapeKind.DashedRectangle, 0f)]
    [InlineData(ShapeKind.DashedRectangle, 6f)]
    [InlineData(ShapeKind.DashedArc, 0f)]
    [InlineData(ShapeKind.DashedArc, 6f)]
    [InlineData(ShapeKind.DashedCircle, 0f)]
    [InlineData(ShapeKind.DashedCircle, 6f)]
    [InlineData(ShapeKind.DashedGradientCircle, 0f)]
    public void DropShadowOffset_OfAShapeTurned90Degrees_TurnsWithTheShape(ShapeKind kind, float blur)
    {
        ShouldDrawTheUnrotatedPixelsTurned(kind, blur, offsetX: 14);
    }

    [Theory]
    [InlineData(ShapeKind.Rectangle)]
    [InlineData(ShapeKind.RoundedRectangle)]
    public void BlurredDropShadowWithoutOffset_OfARectangleTurned90Degrees_StaysCenteredOnIt(ShapeKind kind)
    {
        ShouldDrawTheUnrotatedPixelsTurned(kind, blur: 10, offsetX: 0);
    }

    private static void ShouldDrawTheUnrotatedPixelsTurned(ShapeKind kind, float blur, float offsetX)
    {
        int tolerance = kind == ShapeKind.WideArc ? StretchedTolerance : Tolerance;
        XnaColor[] unrotated = Render(kind, blur, offsetX, rotation: 0, parentRotation: 0);

        foreach ((float own, float parent) in new[] { (90f, 0f), (0f, 90f), (30f, 60f) })
        {
            XnaColor[] rotated = Render(kind, blur, offsetX, own, parent);

            int differences = 0;
            for (int y = 0; y < CaptureSize; y++)
            {
                for (int x = 0; x < CaptureSize; x++)
                {
                    XnaColor expected = unrotated[(y * CaptureSize) + x];
                    XnaColor actual = rotated[((CaptureSize - 1 - x) * CaptureSize) + y];
                    if (Math.Abs(expected.R - actual.R) > tolerance || Math.Abs(expected.G - actual.G) > tolerance)
                    {
                        differences++;
                    }
                }
            }
            differences.ShouldBe(0, $"rotation {own}, parent rotation {parent}");
        }
    }

    private static XnaColor[] Render(ShapeKind kind, float blur, float offsetX, float rotation, float parentRotation)
    {
        using ShapeGameLease game = new ShapeGameLease();
        GraphicsDevice gd = game.GraphicsDevice;
        SystemManagers managers = SystemManagers.Default;

        ContainerRuntime root = new() { X = Pivot, Y = Pivot, Width = 0, Height = 0, Rotation = parentRotation };
        GraphicalUiElement shape = CreateShape(kind);
        shape.Rotation = rotation;
        if (kind is ShapeKind.DashedRectangle or ShapeKind.DashedArc or ShapeKind.DashedCircle or ShapeKind.DashedGradientCircle)
        {
            // On the rectangle these end every dash near a pixel's edge. A dash that ends on a pixel's center
            // can round to the other side once turned.
            shape.SetProperty("StrokeDashLength", 13f);
            shape.SetProperty("StrokeGapLength", 9.05f);
        }
        shape.SetProperty("HasDropshadow", true);
        shape.SetProperty("DropshadowAlpha", 255);
        shape.SetProperty("DropshadowRed", 255);
        shape.SetProperty("DropshadowGreen", 0);
        shape.SetProperty("DropshadowBlue", 0);
        shape.SetProperty("DropshadowBlur", blur);
        shape.SetProperty("DropshadowOffsetX", offsetX);
        shape.SetProperty("DropshadowOffsetY", offsetX / 2);
        root.AddChild(shape);
        root.AddToManagers(managers, null);
        root.UpdateLayout();

        using RenderTarget2D capture = new(gd, CaptureSize, CaptureSize, false, SurfaceFormat.Color,
            DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        gd.SetRenderTarget(capture);
        gd.Clear(XnaColor.Black);
        managers.Renderer.Draw(managers);
        gd.SetRenderTarget(null);

        XnaColor[] pixels = new XnaColor[CaptureSize * CaptureSize];
        capture.GetData(pixels);
        root.RemoveFromManagers();
        return pixels;
    }

    private static GraphicalUiElement CreateShape(ShapeKind kind)
    {
        XnaColor green = new XnaColor((byte)0, (byte)200, (byte)0, (byte)255);
        if (kind is ShapeKind.Arc or ShapeKind.WideArc or ShapeKind.DashedArc)
        {
            return new ArcRuntime
            {
                Width = kind == ShapeKind.WideArc ? 44 : 30, Height = 30, Color = green, Thickness = 6, StartAngle = 20, SweepAngle = 200,
            };
        }

        if (kind is ShapeKind.DashedCircle or ShapeKind.DashedGradientCircle)
        {
            // At this size a quarter turn is not close to a whole number of dashes, so unturned dashes show.
            return new CircleRuntime
            {
                Width = 44, Height = 44, IsFilled = false, StrokeColor = green, StrokeWidth = 6,
                UseGradient = kind == ShapeKind.DashedGradientCircle, Color2 = XnaColor.Yellow, GradientX2 = 44,
            };
        }

        bool isOutline = kind is ShapeKind.RectangleOutline or ShapeKind.DashedRectangle or ShapeKind.CircleOutline;
        if (kind is ShapeKind.Circle or ShapeKind.CircleOutline)
        {
            return new CircleRuntime
            {
                Width = 30, Height = 30, IsFilled = !isOutline, FillColor = green, StrokeColor = green, StrokeWidth = isOutline ? 6 : 0,
            };
        }
        return new RectangleRuntime
        {
            Width = 44, Height = 30, CornerRadius = kind == ShapeKind.RoundedRectangle ? 8 : 0,
            IsFilled = !isOutline, FillColor = green, StrokeColor = green, StrokeWidth = isOutline ? 6 : 0,
        };
    }
}
