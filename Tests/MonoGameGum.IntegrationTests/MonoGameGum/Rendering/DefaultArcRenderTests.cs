using Gum.GueDeriving;
using Gum.Renderables;
using Gum.Wireframe;
using Microsoft.Xna.Framework.Graphics;
using MonoGameGum.TestsCommon;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Rendering;

/// <summary>
/// #9977: the arc core draws without Gum.Shapes covers the pixels Skia's arc covers, and covers each one
/// once. Real GL.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class DefaultArcRenderTests : BaseTestClass
{
    private const int CaptureSize = 240;

    private static readonly XnaColor Backdrop = new XnaColor((byte)70, (byte)70, (byte)90, (byte)255);

    private sealed record ArcCase(float X, float Y, float Width, float Height, float Start, float Sweep,
        float Thickness, float Rotation = 0, float Zoom = 1);

    [Theory]
    [InlineData("quarter", 20, 20, 100, 100, 0, 90, 10, 0, 1)]
    [InlineData("quarter from 30 degrees", 20, 20, 100, 100, 30, 90, 10, 0, 1)]
    [InlineData("270", 20, 20, 100, 100, 0, 270, 24, 0, 1)]
    [InlineData("360", 20, 20, 100, 100, 0, 360, 10, 0, 1)]
    [InlineData("negative sweep", 20, 20, 100, 100, 20, -130, 10, 0, 1)]
    [InlineData("wide box", 20, 20, 180, 90, 0, 270, 16, 0, 1)]
    [InlineData("tall box", 20, 20, 60, 150, 40, 360, 10, 0, 1)]
    [InlineData("long box", 20, 20, 200, 40, 0, 360, 6, 0, 1)]
    [InlineData("rotated", 20, 120, 120, 70, 0, 200, 12, 30, 1)]
    [InlineData("zoomed in", 10, 10, 60, 60, 0, 270, 8, 0, 2)]
    [InlineData("zoomed out", 20, 20, 200, 200, 0, 270, 16, 0, 0.5)]
    [InlineData("fractional zoom", 10, 10, 90, 90, 0, 270, 8, 0, 1.5)]
    [InlineData("fractional position", 20.5, 20.3, 71, 71, 0, 270, 7, 0, 1)]
    [InlineData("small", 20, 20, 14, 14, 0, 270, 3, 0, 1)]
    [InlineData("full wedge", 20, 20, 120, 120, 30, 250, 60, 0, 1)]
    public void Arc_CoversTheSamePixelsAsSkia(string name, float x, float y, float width, float height,
        float start, float sweep, float thickness, float rotation, float zoom)
    {
        ArcCase arc = new ArcCase(x, y, width, height, start, sweep, thickness, rotation, zoom);

        XnaColor[] pixels = RenderPlain(arc, XnaColor.Red);
        using SKBitmap skia = RenderSkia(arc, SKColors.Red, SKColors.Black);

        // The plain arc has no anti-aliasing, so only the pixels Skia nearly fills or nearly leaves
        // empty have one right answer.
        List<string> wrong = new List<string>();
        int covered = 0;
        for (int py = 0; py < CaptureSize; py++)
        {
            for (int px = 0; px < CaptureSize; px++)
            {
                double expected = skia.GetPixel(px, py).Red / 255.0;
                bool drawn = pixels[(py * CaptureSize) + px] == XnaColor.Red;
                covered += expected > 0.5 ? 1 : 0;
                if ((expected > 0.9 && !drawn) || (expected < 0.1 && drawn))
                {
                    wrong.Add($"({px}, {py}) Skia {expected:0.00}");
                }
            }
        }

        covered.ShouldBeGreaterThan(30);
        wrong.ShouldBeEmpty(name);
    }

    [Theory]
    [InlineData("thick 270", 120, 120, 270, 40, 0, 1)]
    [InlineData("full wedge", 120, 120, 360, 60, 0, 1)]
    [InlineData("rotated wide wedge", 120, 80, 250, 40, 25, 1)]
    [InlineData("fractional zoom", 91, 91, 270, 30, 0, 1.3)]
    public void TranslucentArc_IsOneEvenColor(string name, float width, float height, float sweep,
        float thickness, float rotation, float zoom)
    {
        XnaColor translucent = new XnaColor((byte)255, (byte)0, (byte)0, (byte)128);

        XnaColor[] pixels = RenderPlain(
            new ArcCase(30.5f, 60.5f, width, height, 0, sweep, thickness, rotation, zoom), translucent);

        List<XnaColor> bandColors = pixels.Where(pixel => pixel != Backdrop).Distinct().ToList();
        bandColors.Count.ShouldBe(1, name);
        ((int)bandColors[0].R).ShouldBeInRange(161, 164);
    }

    [Fact]
    public void ThinArc_ZoomedOut_HasNoGaps()
    {
        XnaColor[] pixels = RenderPlain(new ArcCase(20, 20, 400, 400, 0, 360, 1, Zoom: 0.25f), XnaColor.Red);

        // The ring spans pixels 5 to 105, so every row between crosses it on the left and on the right.
        for (int y = 5; y < 105; y++)
        {
            pixels.Skip((y * CaptureSize) + 5).Take(50).ShouldContain(XnaColor.Red, $"left half of row {y}");
            pixels.Skip((y * CaptureSize) + 55).Take(50).ShouldContain(XnaColor.Red, $"right half of row {y}");
        }
    }

    [Fact]
    public void Clone_DrawsItsOwnArc()
    {
        using ShapeGameLease game = new ShapeGameLease();
        DefaultArcRenderable original = new DefaultArcRenderable { Width = 100, Height = 100 };
        Capture(game.GraphicsDevice, original, 20, 20, 0, 1);
        DefaultArcRenderable clone = (DefaultArcRenderable)original.Clone();
        clone.StartAngle = 180;
        Capture(game.GraphicsDevice, clone, 20, 20, 0, 1);

        XnaColor[] pixels = Capture(game.GraphicsDevice, original, 20, 20, 0, 1);

        // Top right quarter, not the clone's bottom left.
        pixels[(25 * CaptureSize) + 72].ShouldBe(XnaColor.White);
        pixels[(114 * CaptureSize) + 68].ShouldBe(Backdrop);
    }

    [Fact]
    public void AnimatingTheSweep_AllocatesNothing()
    {
        using ShapeGameLease game = new ShapeGameLease();
        SystemManagers managers = SystemManagers.Default;
        DefaultArcRenderable arc = new DefaultArcRenderable { X = 20, Y = 20, Width = 100, Height = 100, SweepAngle = 360 };
        managers.Renderer.MainLayer.Add(arc);
        managers.Renderer.Draw(managers);
        int frame = 0;

        AllocationResult result = AllocationMeasurer.Measure(() =>
        {
            arc.SweepAngle = 360 - (frame++ % 90);
            managers.Renderer.Draw(managers);
        }, warmupIterations: 100, measuredIterations: 100);

        managers.Renderer.MainLayer.Remove(arc);
        result.TotalBytes.ShouldBe(0, $"measured {result.BytesPerIteration:N0} bytes/frame");
    }

    [Fact]
    public void RedrawFingerprint_ChangesOnlyWithWhatTheArcDraws()
    {
        using ShapeGameLease game = new ShapeGameLease();
        Renderer renderer = SystemManagers.Default.Renderer;
        DefaultArcRenderable arc = new DefaultArcRenderable { Width = 100, Height = 100 };
        renderer.MainLayer.Add(arc);
        List<ulong> fingerprints = new List<ulong> { renderer.ComputeRedrawFingerprint() };
        renderer.ComputeRedrawFingerprint().ShouldBe(fingerprints[0]);

        arc.Color = XnaColor.Red;
        fingerprints.Add(renderer.ComputeRedrawFingerprint());
        arc.StartAngle = 10;
        fingerprints.Add(renderer.ComputeRedrawFingerprint());
        arc.SweepAngle = 100;
        fingerprints.Add(renderer.ComputeRedrawFingerprint());
        arc.StrokeWidth = 5;
        fingerprints.Add(renderer.ComputeRedrawFingerprint());

        renderer.MainLayer.Remove(arc);
        fingerprints.Distinct().Count().ShouldBe(5);
    }

    private static XnaColor[] RenderPlain(ArcCase arc, XnaColor color)
    {
        using ShapeGameLease game = new ShapeGameLease();
        IArcRenderable renderable = RenderableRegistry.Create<IArcRenderable>().ShouldBeOfType<DefaultArcRenderable>();
        renderable.Color = color;
        renderable.StartAngle = arc.Start;
        renderable.SweepAngle = arc.Sweep;
        renderable.StrokeWidth = arc.Thickness;
        IRenderableIpso box = (IRenderableIpso)renderable;
        box.Width = arc.Width;
        box.Height = arc.Height;
        return Capture(game.GraphicsDevice, box, arc.X, arc.Y, arc.Rotation, arc.Zoom);
    }

    private static XnaColor[] Capture(GraphicsDevice device, IRenderableIpso renderable, float x, float y,
        float rotation, float zoom)
    {
        SystemManagers managers = SystemManagers.Default;
        // Read first: the element resizes its renderable as soon as one of its own sizes is set.
        (float width, float height) = (renderable.Width, renderable.Height);
        GraphicalUiElement element = new GraphicalUiElement(renderable);
        element.X = x;
        element.Y = y;
        element.Width = width;
        element.Height = height;
        element.Rotation = rotation;
        element.AddToManagers(managers, null);
        element.UpdateLayout();
        float originalZoom = managers.Renderer.Camera.Zoom;
        managers.Renderer.Camera.Zoom = zoom;

        using RenderTarget2D capture = new(device, CaptureSize, CaptureSize, false, SurfaceFormat.Color,
            DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        device.SetRenderTarget(capture);
        device.Clear(Backdrop);
        managers.Renderer.Draw(managers);
        device.SetRenderTarget(null);
        managers.Renderer.Camera.Zoom = originalZoom;
        element.RemoveFromManagers();

        XnaColor[] pixels = new XnaColor[CaptureSize * CaptureSize];
        capture.GetData(pixels);
        return pixels;
    }

    // The path and paint SkiaGum's Arc draws with.
    private static SKBitmap RenderSkia(ArcCase arc, SKColor color, SKColor backdrop)
    {
        SKBitmap bitmap = new SKBitmap(new SKImageInfo(CaptureSize, CaptureSize, SKColorType.Rgba8888, SKAlphaType.Premul));
        using SKCanvas canvas = new SKCanvas(bitmap);
        canvas.Clear(backdrop);
        canvas.Scale(arc.Zoom);
        canvas.Translate(arc.X, arc.Y);
        canvas.RotateDegrees(-arc.Rotation);
        using SKPaint paint = new SKPaint
        {
            Color = color,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = arc.Thickness,
            StrokeCap = SKStrokeCap.Butt,
        };
        float inset = arc.Thickness / 2;
        SKRect oval = new SKRect(inset, inset, arc.Width - inset, arc.Height - inset);
        if (MathF.Abs(arc.Sweep) >= 360)
        {
            canvas.DrawOval(oval, paint);
        }
        else
        {
            canvas.DrawArc(oval, -arc.Start, -arc.Sweep, useCenter: false, paint);
        }
        return bitmap;
    }
}
