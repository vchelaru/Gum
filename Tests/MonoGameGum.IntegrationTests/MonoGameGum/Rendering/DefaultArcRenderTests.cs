using Gum.GueDeriving;
using Gum.Renderables;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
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

    [Theory]
    [InlineData("position")]
    [InlineData("size")]
    [InlineData("rotation")]
    [InlineData("start angle")]
    [InlineData("sweep angle")]
    [InlineData("thickness")]
    [InlineData("camera zoom")]
    [InlineData("camera position")]
    public void DrawnArc_AfterAChange_DrawsLikeAFreshArc(string change)
    {
        using ShapeGameLease game = new ShapeGameLease();
        // Taller than the picture, so moving the camera brings in rows that were not visible.
        ArcCase before = new ArcCase(20, 20, 200, 300, 0, 270, 10);
        float cameraY = change == "camera position" ? 60 : 0;
        ArcCase after = change switch
        {
            "position" => before with { X = 25, Y = 27 },
            "size" => before with { Width = 150, Height = 180 },
            "rotation" => before with { Rotation = 15 },
            "start angle" => before with { Start = 40 },
            "sweep angle" => before with { Sweep = 100 },
            "thickness" => before with { Thickness = 25 },
            "camera zoom" => before with { Zoom = 0.5f },
            _ => before,
        };

        DefaultArcRenderable reused = new DefaultArcRenderable();
        XnaColor[] original = CaptureCase(game.GraphicsDevice, reused, before);
        XnaColor[] changed = CaptureCase(game.GraphicsDevice, reused, after, cameraY);
        XnaColor[] fresh = CaptureCase(game.GraphicsDevice, new DefaultArcRenderable(), after, cameraY);

        fresh.SequenceEqual(original).ShouldBeFalse("the change must be visible");
        changed.SequenceEqual(fresh).ShouldBeTrue(change);
    }

    [Theory]
    [InlineData("no thickness", 100, 100, 270, 0)]
    [InlineData("no sweep", 100, 100, 0, 10)]
    [InlineData("no width", 0, 100, 270, 10)]
    [InlineData("no height", 100, 0, 270, 10)]
    public void EmptyArc_DrawsNothing(string name, float width, float height, float sweep, float thickness)
    {
        XnaColor[] pixels = RenderPlain(new ArcCase(20, 20, width, height, 0, sweep, thickness), XnaColor.Red);

        pixels.ShouldAllBe(pixel => pixel == Backdrop, name);
    }

    [Fact]
    public void ArcInAHalfTransparentContainer_DrawsAtHalfStrength()
    {
        using ShapeGameLease game = new ShapeGameLease();
        DefaultArcRenderable arc = new DefaultArcRenderable { Color = XnaColor.Red, SweepAngle = 360 };
        ContainerRuntime container = new ContainerRuntime { Width = 200, Height = 200, Alpha = 128 };
        container.AddChild(new GraphicalUiElement(arc) { X = 20, Y = 20, Width = 100, Height = 100 });

        XnaColor[] pixels = CaptureElement(game.GraphicsDevice, container, zoom: 1, cameraY: 0);

        // Halfway from the backdrop's 70 to 255.
        ((int)pixels[(70 * CaptureSize) + 25].R).ShouldBeInRange(161, 164);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MostlyOffscreenArc_DrawsOnlyItsVisibleRows(bool isClipped)
    {
        using ShapeGameLease game = new ShapeGameLease();
        SystemManagers managers = SystemManagers.Default;
        // 32,000 rows tall. The ring's left and right sides each take one sprite per row.
        DefaultArcRenderable arc = new DefaultArcRenderable { SweepAngle = 360, StrokeWidth = 1 };
        ContainerRuntime container = new ContainerRuntime { Width = 1, Height = 1, ClipsChildren = isClipped };
        container.AddChild(new GraphicalUiElement(arc) { X = 0, Y = -500, Width = 1000, Height = 1000 });
        int sprites = 0;
        managers.Renderer.SpriteRenderer.DrawObserver = (_, _, _) => sprites++;

        CaptureElement(game.GraphicsDevice, container, zoom: 32, cameraY: 0);

        managers.Renderer.SpriteRenderer.DrawObserver = null;
        // The 1x1 container is 32 rows on screen, and the picture is 240.
        int visibleRows = isClipped ? 32 : CaptureSize;
        sprites.ShouldBeInRange(visibleRows * 2, visibleRows * 2 + 8);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void MostlyOffscreenArc_LooksTheSameWhereItIsVisible(bool isClipped, bool isCameraCentered)
    {
        using ShapeGameLease game = new ShapeGameLease();
        Camera camera = SystemManagers.Default.Renderer.Camera;
        CameraCenterOnScreen originalCenter = camera.CameraCenterOnScreen;
        camera.CameraCenterOnScreen = isCameraCentered ? CameraCenterOnScreen.Center : CameraCenterOnScreen.TopLeft;
        float shift = isCameraCentered ? -CaptureSize / 2 : 0;
        ContainerRuntime container = new ContainerRuntime { X = shift, Y = shift + 40, Width = 240, Height = 120, ClipsChildren = isClipped };
        container.AddChild(new GraphicalUiElement(new DefaultArcRenderable { Color = XnaColor.Red, SweepAngle = 360, StrokeWidth = 30 })
        {
            X = 20, Y = -440, Width = 1000, Height = 1000,
        });

        XnaColor[] pixels = CaptureElement(game.GraphicsDevice, container, zoom: 1, cameraY: 0);

        camera.CameraCenterOnScreen = originalCenter;
        ShouldShowBigRing(pixels, isClipped);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MostlyOffscreenArc_DrawnWithAGumBatchMatrix_LooksTheSame(bool isTurned)
    {
        using ShapeGameLease game = new ShapeGameLease();
        // Both matrices put the arc's box at (20, -400).
        Matrix matrix = isTurned ? Matrix.CreateRotationZ(MathHelper.PiOver2) : Matrix.CreateTranslation(0, -800, 0);
        GraphicalUiElement element = new GraphicalUiElement(
            new DefaultArcRenderable { Color = XnaColor.Red, SweepAngle = 360, StrokeWidth = 30 })
        {
            X = isTurned ? -400 : 20, Y = isTurned ? -1020 : 400, Width = 1000, Height = 1000,
        };
        element.UpdateLayout();
        GumBatch batch = new GumBatch();
        using RenderTarget2D capture = new(game.GraphicsDevice, CaptureSize, CaptureSize);

        game.GraphicsDevice.SetRenderTarget(capture);
        game.GraphicsDevice.Clear(Backdrop);
        batch.Begin(matrix);
        batch.Draw(element);
        batch.End();
        game.GraphicsDevice.SetRenderTarget(null);

        XnaColor[] pixels = new XnaColor[CaptureSize * CaptureSize];
        capture.GetData(pixels);
        ShouldShowBigRing(pixels, isClipped: false);
    }

    [Fact]
    public void Clone_DrawsItsOwnArc()
    {
        using ShapeGameLease game = new ShapeGameLease();
        DefaultArcRenderable original = new DefaultArcRenderable();
        ArcCase arc = new ArcCase(20, 20, 100, 100, 0, 90, 10);
        CaptureCase(game.GraphicsDevice, original, arc);
        DefaultArcRenderable clone = (DefaultArcRenderable)original.Clone();
        CaptureCase(game.GraphicsDevice, clone, arc with { Start = 180 });

        XnaColor[] pixels = CaptureCase(game.GraphicsDevice, original, arc);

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
        DefaultArcRenderable renderable = RenderableRegistry.Create<IArcRenderable>().ShouldBeOfType<DefaultArcRenderable>();
        renderable.Color = color;
        return CaptureCase(game.GraphicsDevice, renderable, arc);
    }

    private static XnaColor[] CaptureCase(GraphicsDevice device, DefaultArcRenderable renderable, ArcCase arc, float cameraY = 0)
    {
        renderable.StartAngle = arc.Start;
        renderable.SweepAngle = arc.Sweep;
        renderable.StrokeWidth = arc.Thickness;
        GraphicalUiElement element = new GraphicalUiElement(renderable)
        {
            X = arc.X,
            Y = arc.Y,
            Width = arc.Width,
            Height = arc.Height,
            Rotation = arc.Rotation,
        };
        return CaptureElement(device, element, arc.Zoom, cameraY);
    }

    private static XnaColor[] CaptureElement(GraphicsDevice device, GraphicalUiElement element, float zoom, float cameraY)
    {
        SystemManagers managers = SystemManagers.Default;
        element.AddToManagers(managers, null);
        element.UpdateLayout();
        Camera camera = managers.Renderer.Camera;
        (float originalZoom, float originalY) = (camera.Zoom, camera.Y);
        camera.Zoom = zoom;
        camera.Y = originalY + cameraY;

        using RenderTarget2D capture = new(device, CaptureSize, CaptureSize, false, SurfaceFormat.Color,
            DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        device.SetRenderTarget(capture);
        device.Clear(Backdrop);
        managers.Renderer.Draw(managers);
        device.SetRenderTarget(null);
        camera.Zoom = originalZoom;
        camera.Y = originalY;
        element.RemoveFromManagers();

        XnaColor[] pixels = new XnaColor[CaptureSize * CaptureSize];
        capture.GetData(pixels);
        return pixels;
    }

    // Red where Skia draws a 1000 unit ring whose box starts at (20, -400).
    private static void ShouldShowBigRing(XnaColor[] pixels, bool isClipped)
    {
        using SKBitmap skia = RenderSkia(new ArcCase(20, -400, 1000, 1000, 0, 360, 30), SKColors.Red, SKColors.Black);
        for (int y = 0; y < CaptureSize; y++)
        {
            bool isRowVisible = !isClipped || (y >= 40 && y < 160);
            for (int x = 0; x < CaptureSize; x++)
            {
                double expected = isRowVisible ? skia.GetPixel(x, y).Red / 255.0 : 0;
                if (expected > 0.9 || expected < 0.1)
                {
                    (pixels[(y * CaptureSize) + x] == XnaColor.Red).ShouldBe(expected > 0.5, $"({x}, {y})");
                }
            }
        }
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
