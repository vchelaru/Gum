using Gum.GueDeriving;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using Shouldly;
using System;
using Xunit;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Rendering;

/// <summary>
/// Issue #9963: a dashed <see cref="ArcRuntime"/> casts a dashed shadow, as on Skia and raylib and as a dashed
/// rectangle or circle does. Real GL, Apos.Shapes.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class DashedArcShadowTests : BaseTestClass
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
        XnaColor[] pixels = Render(width, height, sweep, isEndRounded, blur: 0, isDashed: true);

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

    [Fact]
    public void BlurredShadow_OfADashedArc_IsLighterInTheGaps()
    {
        XnaColor[] solid = Render(60, 60, 360, isEndRounded: false, blur: 4, isDashed: false);
        XnaColor[] dashed = Render(60, 60, 360, isEndRounded: false, blur: 4, isDashed: true);

        MinimumAlongTheRing(solid).ShouldBeGreaterThan(200);
        MinimumAlongTheRing(dashed).ShouldBeLessThan(150);
    }

    // The least red in the middle of the shadow's band.
    private static int MinimumAlongTheRing(XnaColor[] pixels)
    {
        int minimum = 255;
        for (int degrees = 0; degrees < 360; degrees++)
        {
            double radians = degrees * Math.PI / 180;
            int x = (int)(20 + ShadowOffset + 30 + (26 * Math.Cos(radians)));
            int y = (int)(20 + 30 + (26 * Math.Sin(radians)));
            minimum = Math.Min(minimum, pixels[(y * CaptureSize) + x].R);
        }
        return minimum;
    }

    private static XnaColor[] Render(float width, float height, float sweep, bool isEndRounded, float blur, bool isDashed)
    {
        using ShapeGameLease game = new ShapeGameLease();
        GraphicsDevice gd = game.GraphicsDevice;
        SystemManagers managers = SystemManagers.Default;

        ArcRuntime arc = new()
        {
            X = 20, Y = 20, Width = width, Height = height, Thickness = 8, StartAngle = 20, SweepAngle = sweep,
            IsEndRounded = isEndRounded, Color = new XnaColor((byte)0, (byte)255, (byte)0, (byte)255),
            StrokeDashLength = isDashed ? 14 : 0, StrokeGapLength = isDashed ? 12 : 0,
            HasDropshadow = true, DropshadowColor = new XnaColor((byte)255, (byte)0, (byte)0, (byte)255),
            DropshadowOffsetX = ShadowOffset, DropshadowOffsetY = 0, DropshadowBlur = blur,
        };
        arc.AddToManagers(managers, null);
        arc.UpdateLayout();

        using RenderTarget2D capture = new(gd, CaptureSize, CaptureSize, false, SurfaceFormat.Color,
            DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        gd.SetRenderTarget(capture);
        gd.Clear(XnaColor.Black);
        managers.Renderer.Draw(managers);
        gd.SetRenderTarget(null);

        XnaColor[] pixels = new XnaColor[CaptureSize * CaptureSize];
        capture.GetData(pixels);
        arc.RemoveFromManagers();
        return pixels;
    }
}
