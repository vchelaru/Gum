using Gum.GueDeriving;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using Shouldly;
using System;
using Xunit;
using NumericsVector2 = System.Numerics.Vector2;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Rendering;

/// <summary>
/// Issue #8598: a filled <see cref="PolygonRuntime"/> paints its inside with Apos.Shapes, under the
/// outline, concave notches and rotation included. Real GL, Apos.Shapes.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class PolygonFillRenderTests : BaseTestClass
{
    private const int CaptureSize = 160;

    private static readonly XnaColor Backdrop = new XnaColor((byte)70, (byte)70, (byte)90, (byte)255);
    private static readonly XnaColor Fill = new XnaColor((byte)255, (byte)0, (byte)0, (byte)255);
    private static readonly XnaColor Outline = new XnaColor((byte)0, (byte)255, (byte)0, (byte)255);

    // An L: a 60x20 arm along the top and a 20x60 arm down the left, with the notch at the bottom right.
    private static readonly NumericsVector2[] LShape =
    {
        new(0, 0), new(60, 0), new(60, 20), new(20, 20), new(20, 60), new(0, 60), new(0, 0),
    };

    [Fact]
    public void FilledPolygon_PaintsItsInsideButNotItsNotch_AndKeepsTheOutline()
    {
        XnaColor[] pixels = Render(polygon => polygon.IsFilled = true, x: 40, y: 40, rotation: 0);

        Pixel(pixels, 80, 50).ShouldBe(Fill);
        Pixel(pixels, 50, 80).ShouldBe(Fill);
        Pixel(pixels, 80, 80).ShouldBe(Backdrop);
        Pixel(pixels, 70, 40).ShouldBe(Outline);
    }

    [Fact]
    public void OutlineOnlyPolygon_LeavesItsInsideEmpty()
    {
        XnaColor[] pixels = Render(polygon => polygon.FillColor = Fill, x: 40, y: 40, rotation: 0);

        Pixel(pixels, 80, 50).ShouldBe(Backdrop);
        Pixel(pixels, 70, 40).ShouldBe(Outline);
    }

    [Fact]
    public void RotatedFilledPolygon_TurnsTheFillWithTheOutline()
    {
        // Turned 90 degrees counterclockwise about its origin at (40,120): the top arm now points up,
        // covering x 40..60, y 60..120, and the left arm points right, covering x 40..100, y 100..120.
        XnaColor[] pixels = Render(polygon => polygon.IsFilled = true, x: 40, y: 120, rotation: 90);

        Pixel(pixels, 50, 70).ShouldBe(Fill);
        Pixel(pixels, 90, 110).ShouldBe(Fill);
        Pixel(pixels, 80, 80).ShouldBe(Backdrop);
    }

    // A closed outline sits inside the shape's edge, like RectangleRuntime and CircleRuntime, whichever
    // way the points wind. The 60x60 square's edges are at x = 40 and x = 100.
    [Theory]
    [InlineData(false, 8)]
    [InlineData(true, 8)]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    public void ClosedOutline_SitsInsideTheEdge_InEitherWinding(bool counterClockwise, int strokeWidth)
    {
        NumericsVector2[] square = counterClockwise
            ? new NumericsVector2[] { new(0, 0), new(0, 60), new(60, 60), new(60, 0), new(0, 0) }
            : new NumericsVector2[] { new(0, 0), new(60, 0), new(60, 60), new(0, 60), new(0, 0) };
        PolygonRuntime? drawn = null;

        XnaColor[] pixels = Render(polygon =>
        {
            polygon.SetPoints(square);
            polygon.IsFilled = true;
            polygon.StrokeWidth = strokeWidth;
            drawn = polygon;
        }, x: 40, y: 40, rotation: 0);

        Pixel(pixels, 39, 70).ShouldBe(Backdrop);
        Pixel(pixels, 40, 70).ShouldBe(Outline);
        Pixel(pixels, 40 + strokeWidth - 1, 70).ShouldBe(Outline);
        Pixel(pixels, 40 + strokeWidth, 70).ShouldBe(Fill);
        Pixel(pixels, 100 - strokeWidth, 70).ShouldBe(Outline);
        Pixel(pixels, 99, 70).ShouldBe(Outline);
        Pixel(pixels, 100, 70).ShouldBe(Backdrop);
        drawn!.IsPointInside(70, 70).ShouldBeTrue();
        drawn.IsPointInside(110, 70).ShouldBeFalse();
    }

    [Fact]
    public void ConcaveOutline_SitsInsideTheNotchEdges()
    {
        XnaColor[] pixels = Render(polygon =>
        {
            polygon.IsFilled = true;
            polygon.StrokeWidth = 8;
        }, x: 40, y: 40, rotation: 0);

        // The left arm's right edge (x = 60) and the top arm's bottom edge (y = 60) border the notch.
        Pixel(pixels, 51, 70).ShouldBe(Fill);
        Pixel(pixels, 52, 70).ShouldBe(Outline);
        Pixel(pixels, 59, 70).ShouldBe(Outline);
        Pixel(pixels, 60, 70).ShouldBe(Backdrop);
        Pixel(pixels, 80, 52).ShouldBe(Outline);
        Pixel(pixels, 80, 59).ShouldBe(Outline);
        Pixel(pixels, 80, 60).ShouldBe(Backdrop);
    }

    // Issue #8609: Skia miters the concave corner, so the square between the two inner edges is outline.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConcaveCorner_IsMiteredLikeSkia_InEitherWinding(bool counterClockwise)
    {
        NumericsVector2[] points = (NumericsVector2[])LShape.Clone();
        if (counterClockwise)
        {
            Array.Reverse(points);
        }

        XnaColor[] pixels = Render(polygon =>
        {
            polygon.SetPoints(points);
            polygon.IsFilled = true;
            polygon.StrokeWidth = 8;
        }, x: 40, y: 40, rotation: 0);

        Pixel(pixels, 52, 52).ShouldBe(Outline);
        Pixel(pixels, 55, 55).ShouldBe(Outline);
        Pixel(pixels, 59, 59).ShouldBe(Outline);
        Pixel(pixels, 51, 51).ShouldBe(Fill);
    }

    // A V notch cut up from the bottom edge to an apex at (50,40). At 35 degrees the miter (length 3.3
    // strokes) is under Skia's default limit of 4 and reaches up to y = 14; at 12 degrees it is over the
    // limit, so the corner is beveled and the inside above the apex stays fill.
    [Theory]
    [InlineData(19, true)]
    [InlineData(6, false)]
    public void SharpConcaveCorner_MitersUnderTheLimit_AndBevelsOverIt(int notchHalfWidth, bool mitered)
    {
        XnaColor[] pixels = Render(polygon =>
        {
            polygon.SetPoints(new NumericsVector2[]
            {
                new(0, 0), new(100, 0), new(100, 100), new(50 + notchHalfWidth, 100), new(50, 40),
                new(50 - notchHalfWidth, 100), new(0, 100), new(0, 0),
            });
            polygon.IsFilled = true;
            polygon.StrokeWidth = 8;
        }, x: 40, y: 0, rotation: 0);

        Pixel(pixels, 90, 30).ShouldBe(mitered ? Outline : Fill);
        Pixel(pixels, 90, 10).ShouldBe(Fill);
    }

    // An acute corner keeps its outline inside the shape, like Skia, which clips the stroke to the path.
    [Fact]
    public void AcuteConvexCorner_KeepsTheOutlineInsideTheShape()
    {
        XnaColor[] pixels = Render(polygon =>
        {
            polygon.SetPoints(new NumericsVector2[] { new(0, 0), new(100, 0), new(0, 30), new(0, 0) });
            polygon.IsFilled = true;
            polygon.StrokeWidth = 8;
        }, x: 40, y: 40, rotation: 0);

        Pixel(pixels, 139, 47).ShouldBe(Backdrop);
        Pixel(pixels, 137, 35).ShouldBe(Backdrop);
        Pixel(pixels, 80, 44).ShouldBe(Outline);
        Pixel(pixels, 130, 41).ShouldBe(Outline);
    }

    // A point in the middle of an edge, or a repeated point, leaves the edge looking like any other.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CollinearOrRepeatedPoint_LeavesTheEdgeUnbroken(bool repeated)
    {
        NumericsVector2 extra = repeated ? new(60, 0) : new(30, 0);

        XnaColor[] pixels = Render(polygon =>
        {
            polygon.SetPoints(new NumericsVector2[] { new(0, 0), extra, new(60, 0), new(60, 60), new(0, 60), new(0, 0) });
            polygon.IsFilled = true;
            polygon.StrokeWidth = 8;
        }, x: 40, y: 40, rotation: 0);

        Pixel(pixels, 70, 39).ShouldBe(Backdrop);
        Pixel(pixels, 70, 40).ShouldBe(Outline);
        Pixel(pixels, 70, 47).ShouldBe(Outline);
        Pixel(pixels, 70, 48).ShouldBe(Fill);
        Pixel(pixels, 99, 99).ShouldBe(Outline);
        Pixel(pixels, 100, 100).ShouldBe(Backdrop);
    }

    [Fact]
    public void OpenOutline_DrawsOnTheRightOfEachSegment()
    {
        // An open path has no inside. Going down the left edge from (40,40), the line's thickness lies
        // to the right of its direction, which is screen left: x 32..39.
        XnaColor[] pixels = Render(polygon =>
        {
            polygon.SetPoints(new NumericsVector2[] { new(0, 0), new(0, 60), new(60, 60), new(60, 0) });
            polygon.StrokeWidth = 8;
        }, x: 40, y: 40, rotation: 0);

        Pixel(pixels, 32, 70).ShouldBe(Outline);
        Pixel(pixels, 39, 70).ShouldBe(Outline);
        Pixel(pixels, 40, 70).ShouldBe(Backdrop);
    }

    private static XnaColor Pixel(XnaColor[] pixels, int x, int y) => pixels[(y * CaptureSize) + x];

    private static XnaColor[] Render(Action<PolygonRuntime> configure, float x, float y, float rotation)
    {
        using ShapeGameLease game = new ShapeGameLease();
        GraphicsDevice gd = game.GraphicsDevice;
        SystemManagers managers = SystemManagers.Default;

        ContainerRuntime root = new();
        root.Width = CaptureSize;
        root.Height = CaptureSize;
#pragma warning disable CS0618 // ColoredRectangleRuntime is obsolete; simplest solid fill.
        root.AddChild(new ColoredRectangleRuntime { Width = CaptureSize, Height = CaptureSize, Color = Backdrop });
#pragma warning restore CS0618

        PolygonRuntime polygon = new();
        polygon.SetPoints(LShape);
        polygon.Color = Outline;
        polygon.FillColor = Fill;
        configure(polygon);
        polygon.X = x;
        polygon.Y = y;
        polygon.Rotation = rotation;
        root.AddChild(polygon);

        root.AddToManagers(managers, null);
        root.UpdateLayout();

        using RenderTarget2D capture = new(gd, CaptureSize, CaptureSize, false, SurfaceFormat.Color,
            DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        for (int i = 0; i < 2; i++)
        {
            gd.SetRenderTarget(capture);
            gd.Clear(XnaColor.Black);
            managers.Renderer.Draw(managers);
        }
        gd.SetRenderTarget(null);

        XnaColor[] pixels = new XnaColor[CaptureSize * CaptureSize];
        capture.GetData(pixels);
        root.RemoveFromManagers();
        return pixels;
    }
}
