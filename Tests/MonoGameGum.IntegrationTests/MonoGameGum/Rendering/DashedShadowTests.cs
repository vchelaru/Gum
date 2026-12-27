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
/// Issue #9963: a dashed arc, circle or rectangle casts a dashed shadow, and a blur leaves the gaps open, as on
/// Skia. Real GL, Apos.Shapes.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class DashedShadowTests : BaseTestClass
{
    private const int CaptureSize = 240;
    private const int ShadowOffset = 120;

    [Theory]
    [InlineData(60, 60, 200, false)]
    [InlineData(60, 60, 200, true)]
    [InlineData(60, 60, 360, false)]
    [InlineData(80, 50, 200, false)]
    public void HardShadow_OfADashedArc_HasTheArcsDashes(float width, float height, float sweep, bool isEndRounded)
    {
        XnaColor[] pixels = Render(() => CreateArc(width, height, sweep, isEndRounded, strokeWidth: 8), blur: 0, dash: 14, gap: 12);

        int inBoth = 0;
        int differences = 0;
        for (int y = 0; y < CaptureSize; y++)
        {
            for (int x = 0; x < ShadowOffset; x++)
            {
                byte arc = pixels[(y * CaptureSize) + x].G;
                byte shadow = pixels[(y * CaptureSize) + x + ShadowOffset].R;
                // Partly covered edge pixels are left out: the arc is antialiased and its hard shadow is not.
                if (arc > 250 && shadow > 250)
                {
                    inBoth++;
                }
                else if (arc < 5 && shadow > 5)
                {
                    differences++;
                }
            }
        }
        inBoth.ShouldBeGreaterThan(200);
        differences.ShouldBeLessThan(10);
    }

    // The blur is less than half the stroke on a thick stroke and more than half the stroke on a thin one, which are two ways to draw it.
    [Theory]
    [InlineData("Arc", 12, 5, 1)]
    [InlineData("Arc", 4, 6, 1)]
    [InlineData("Ring", 12, 5, 1)]
    [InlineData("Ring", 4, 6, 1)]
    [InlineData("Circle", 12, 5, 1)]
    [InlineData("Circle", 4, 6, 1)]
    [InlineData("Circle", 4, 6, 2)]
    [InlineData("Rectangle", 12, 5, 1)]
    [InlineData("Rectangle", 4, 6, 1)]
    [InlineData("RectangleWithCustomCorners", 12, 5, 1)]
    public void BlurredShadow_IsDarkUnderTheGaps(string kind, float strokeWidth, float blur, float zoom)
    {
        XnaColor[] solid = Render(() => Create(kind, strokeWidth), blur, dash: 0, gap: 0, zoom);
        XnaColor[] dashed = Render(() => Create(kind, strokeWidth), blur, dash: 14, gap: 10, zoom);

        (float dashes, float gaps) = ShadowComparedWithSolid(solid, dashed, zoom);
        dashes.ShouldBeGreaterThan(0.6f);
        gaps.ShouldBeLessThan(0.6f);
    }

    [Theory]
    [InlineData("Ring")]
    [InlineData("Circle")]
    [InlineData("Rectangle")]
    public void BlurredShadow_OfVeryShortDashes_IsLighterThanASolidOne(string kind)
    {
        int solid = MaximumShadow(Render(() => Create(kind, strokeWidth: 4), blur: 8, dash: 0, gap: 0));
        int dashed = MaximumShadow(Render(() => Create(kind, strokeWidth: 4), blur: 8, dash: 3, gap: 3));

        ((float)dashed).ShouldBeInRange(solid * 0.4f, solid * 0.7f);
    }

    // Between two dashes the shadow gets lighter away from the middle of the stroke. With flat dash ends it
    // stayed the same, which drew an X.
    [Fact]
    public void BlurredShadow_OfADashedRing_FadesEvenlyAroundADash()
    {
        XnaColor[] pixels = Render(() => Create("Ring", strokeWidth: 4), blur: 10, dash: 14, gap: 10);

        float middle = 0;
        float outside = 0;
        for (int gap = 0; gap < 7; gap++)
        {
            double radians = (20 * Math.PI / 180) + (((gap * 24) + 19) / 28.0);
            middle += ShadowAt(pixels, radius: 28, radians);
            outside += ShadowAt(pixels, radius: 32, radians);
        }
        outside.ShouldBeLessThan(middle * 0.85f);
    }

    private static int ShadowAt(XnaColor[] pixels, float radius, double radians)
    {
        int x = (int)(20 + ShadowOffset + 30 + (radius * Math.Cos(radians)));
        int y = (int)(20 + 30 - (radius * Math.Sin(radians)));
        return pixels[(y * CaptureSize) + x].R;
    }

    // At 220 degrees the last thing on the arc is a gap. The blur must not show the dash after it.
    [Fact]
    public void BlurredShadow_OfAnOpenArc_EndsWithItsLastDash()
    {
        XnaColor[] pixels = Render(() => CreateArc(60, 60, sweep: 220, isEndRounded: false, strokeWidth: 12), blur: 10, dash: 14, gap: 10);

        // The arc starts at 20 degrees and turns counterclockwise, so it ends at 240.
        ShadowAt(pixels, radius: 24, 246 * Math.PI / 180).ShouldBeLessThan(40);
    }

    // Shorter than the blur, so its ends meet in the middle.
    [Fact]
    public void BlurredShadow_OfAVeryShortArc_IsDrawn()
    {
        XnaColor[] pixels = Render(() => CreateArc(60, 60, sweep: 12, isEndRounded: false, strokeWidth: 4), blur: 8, dash: 14, gap: 10);

        MaximumShadow(pixels).ShouldBeGreaterThan(40);
    }

    // How dark the shadow is under the dashes and under the gaps, where a solid stroke's shadow is 1.
    private static (float dashes, float gaps) ShadowComparedWithSolid(XnaColor[] solid, XnaColor[] dashed, float zoom)
    {
        int offset = (int)(ShadowOffset * zoom);
        int size = CaptureSize * (int)zoom;
        float dashes = 0;
        float gaps = 0;
        float solidAtDashes = 0;
        float solidAtGaps = 0;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < offset; x++)
            {
                int index = (y * size) + x;
                if (solid[index].G < 250)
                {
                    continue;
                }
                if (dashed[index].G > 250)
                {
                    dashes += dashed[index + offset].R;
                    solidAtDashes += solid[index + offset].R;
                }
                else if (dashed[index].G < 5)
                {
                    gaps += dashed[index + offset].R;
                    solidAtGaps += solid[index + offset].R;
                }
            }
        }
        return (dashes / solidAtDashes, gaps / solidAtGaps);
    }

    private static int MaximumShadow(XnaColor[] pixels)
    {
        int maximum = 0;
        foreach (XnaColor pixel in pixels)
        {
            maximum = Math.Max(maximum, pixel.R);
        }
        return maximum;
    }

    private static readonly XnaColor Green = new XnaColor((byte)0, (byte)255, (byte)0, (byte)255);

    private static GraphicalUiElement Create(string kind, float strokeWidth)
    {
        switch (kind)
        {
            case "Arc":
                return CreateArc(60, 60, sweep: 200, isEndRounded: false, strokeWidth);
            case "Ring":
                return CreateArc(60, 60, sweep: 360, isEndRounded: false, strokeWidth);
            case "Circle":
                return new CircleRuntime { Width = 60, Height = 60, IsFilled = false, StrokeColor = Green, StrokeWidth = strokeWidth };
            default:
                RectangleRuntime rectangle = new()
                {
                    Width = 80, Height = 60, IsFilled = false, StrokeColor = Green, StrokeWidth = strokeWidth, CornerRadius = 16,
                };
                if (kind == "RectangleWithCustomCorners")
                {
                    rectangle.CustomRadiusTopLeft = 24;
                    rectangle.CustomRadiusBottomRight = 24;
                }
                return rectangle;
        }
    }

    private static ArcRuntime CreateArc(float width, float height, float sweep, bool isEndRounded, float strokeWidth) => new()
    {
        Width = width, Height = height, Thickness = strokeWidth, StartAngle = 20, SweepAngle = sweep,
        IsEndRounded = isEndRounded, Color = Green,
    };

    private static XnaColor[] Render(Func<GraphicalUiElement> create, float blur, float dash, float gap, float zoom = 1)
    {
        using ShapeGameLease game = new ShapeGameLease();
        GraphicsDevice gd = game.GraphicsDevice;
        SystemManagers managers = SystemManagers.Default;

        GraphicalUiElement shape = create();
        shape.X = 20;
        shape.Y = 20;
        shape.SetProperty("StrokeDashLength", dash);
        shape.SetProperty("StrokeGapLength", gap);
        shape.SetProperty("HasDropshadow", true);
        shape.SetProperty("DropshadowRed", 255);
        shape.SetProperty("DropshadowGreen", 0);
        shape.SetProperty("DropshadowBlue", 0);
        shape.SetProperty("DropshadowAlpha", 255);
        shape.SetProperty("DropshadowOffsetX", (float)ShadowOffset);
        shape.SetProperty("DropshadowOffsetY", 0f);
        shape.SetProperty("DropshadowBlur", blur);
        shape.AddToManagers(managers, null);
        shape.UpdateLayout();

        int size = CaptureSize * (int)zoom;
        using RenderTarget2D capture = new(gd, size, size, false, SurfaceFormat.Color,
            DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        gd.SetRenderTarget(capture);
        gd.Clear(XnaColor.Black);
        managers.Renderer.Camera.Zoom = zoom;
        managers.Renderer.Draw(managers);
        managers.Renderer.Camera.Zoom = 1;
        gd.SetRenderTarget(null);

        XnaColor[] pixels = new XnaColor[size * size];
        capture.GetData(pixels);
        shape.RemoveFromManagers();
        return pixels;
    }
}
