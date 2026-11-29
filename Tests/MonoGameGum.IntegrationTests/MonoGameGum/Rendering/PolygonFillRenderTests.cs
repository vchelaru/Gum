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
