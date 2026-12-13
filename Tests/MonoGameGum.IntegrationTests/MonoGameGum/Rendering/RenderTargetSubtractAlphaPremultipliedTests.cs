using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Gum.Forms;
using Gum.GueDeriving;
using RenderingLibrary;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Rendering;

/// <summary>
/// Issue #5678: in a premultiplied pipeline (<c>NormalBlendState == AlphaBlend</c>, as FRB's GumIdb
/// sets) a partially transparent <c>SubtractAlpha</c> mask must scale the destination by
/// (1 - srcAlpha) in both color and alpha. <c>SubtractAlphaPremultiplied</c> used to subtract the
/// mask's color from the destination color instead, so a partially transparent mask left the
/// color at (dest - maskColor) rather than dest * (1 - alpha), so it disagreed with the lowered alpha.
/// Premultiplied input is authored directly in the mask color (this harness has no FRB shader).
/// </summary>
[Collection(SharedGame.CollectionName)]
public class RenderTargetSubtractAlphaPremultipliedTests : BaseTestClass
{
    private const int CaptureSize = 100;
    private static readonly XnaColor BackdropColor = new XnaColor((byte)70, (byte)70, (byte)90, (byte)255);
    private static readonly XnaColor FillColor = new XnaColor((byte)200, (byte)30, (byte)30, (byte)255);

    [Fact]
    public void PremultipliedHalfAlphaWhiteMask_InRenderTarget_HalvesFillColorAndAlpha()
    {
        Gum.BlendState previous = Renderer.NormalBlendState;
        try
        {
            Renderer.NormalBlendState = Gum.BlendState.AlphaBlend;

            // Premultiplied white at ~50% alpha (color 128, alpha 128). Correct bake: fill * 0.5 with alpha 0.5.
            XnaColor[] pixels = Render(new XnaColor((byte)128, (byte)128, (byte)128, (byte)128), out string diagnostics);

            XnaColor hole = pixels[(50 * CaptureSize) + 50];
            const int tolerance = 6;
            System.Math.Abs(hole.R - 100).ShouldBeLessThanOrEqualTo(tolerance, diagnostics);
            System.Math.Abs(hole.G - 15).ShouldBeLessThanOrEqualTo(tolerance, diagnostics);
            System.Math.Abs(hole.B - 15).ShouldBeLessThanOrEqualTo(tolerance, diagnostics);
            System.Math.Abs(hole.A - 128).ShouldBeLessThanOrEqualTo(tolerance, diagnostics);
        }
        finally
        {
            Renderer.NormalBlendState = previous;
        }
    }

    // #8847: fails rarely on the Mesa CI job with hole.R at 0 or 200 and has not reproduced locally.
    // The message names the baked target per frame and logs every read of it (see below).
    private static XnaColor[] Render(XnaColor premultipliedMaskColor, out string diagnostics)
    {
        System.Text.StringBuilder log = new();
        using MinimalGame game = new();
        game.RunOneFrame();

        GraphicsDevice gd = game.GraphicsDevice;
        SystemManagers managers = SystemManagers.Default;
        Renderer renderer = managers.Renderer;

        ContainerRuntime root = new();
        root.Width = CaptureSize;
        root.Height = CaptureSize;
#pragma warning disable CS0618 // ColoredRectangleRuntime is obsolete; simplest solid fill.
        root.AddChild(new ColoredRectangleRuntime { Width = CaptureSize, Height = CaptureSize, Color = BackdropColor });

        ContainerRuntime renderTarget = new();
        renderTarget.Width = CaptureSize;
        renderTarget.Height = CaptureSize;
        renderTarget.IsRenderTarget = true;
        renderTarget.AddChild(new ColoredRectangleRuntime { Width = CaptureSize, Height = CaptureSize, Color = FillColor });

        ColoredRectangleRuntime mask = new() { X = 20, Y = 20, Width = 60, Height = 60, Color = premultipliedMaskColor };
        mask.BlendState = Gum.BlendState.SubtractAlphaPremultiplied.ToXNA();
        renderTarget.AddChild(mask);
#pragma warning restore CS0618
        root.AddChild(renderTarget);

        root.AddToManagers(managers, null);
        root.UpdateLayout();

        using RenderTarget2D capture = new(gd, CaptureSize, CaptureSize, false, SurfaceFormat.Color,
            DepthFormat.None, 0, RenderTargetUsage.PreserveContents);

        for (int i = 0; i < 2; i++)
        {
            int bakesBefore = renderer.RenderTargetBakeCount;
            gd.SetRenderTarget(capture);
            gd.Clear(XnaColor.Black);
            renderer.Draw(managers);
            log.Append($"frame {i}: bakes +{renderer.RenderTargetBakeCount - bakesBefore}, ")
                .Append($"baked target {Describe(renderer.TryGetBakedRenderTargetFor(renderTarget))}").AppendLine();
        }
        gd.SetRenderTarget(null);

        // #8847 recurred with the hole at 0 while the fill-only pixel read 200 and the capture showed a
        // correctly baked hole composited, so the target was neither discarded nor wrongly baked when
        // drawn. Each read below is logged to tell the remaining causes apart: two reads in a row that
        // differ mean the first read raced pending rendering (a driver sync bug); a wrong read that
        // heals after the device round trip or the capture read points at pending state on the device;
        // every read wrong means the bake itself differs from what the composite sampled.
        RenderTarget2D baked = renderer.TryGetBakedRenderTargetFor(renderTarget)!;
        XnaColor[] pixels = ReadBaked(gd, baked, "read 1", log);
        ReadBaked(gd, baked, "read 2 (again, no draw between)", log);
        gd.SetRenderTarget(capture);
        gd.SetRenderTarget(null);
        ReadBaked(gd, baked, "read 3 (after a SetRenderTarget round trip)", log);

        // The composite-back blit is not asserted: this harness has no FRB shader, so it can't model the
        // premultiplied blit. The baked target is what the blend under test writes.
        XnaColor[] composite = new XnaColor[CaptureSize * CaptureSize];
        capture.GetData(composite);
        log.Append($"capture hole {composite[(50 * CaptureSize) + 50]}, capture fill-only {composite[(5 * CaptureSize) + 5]}").AppendLine();
        ReadBaked(gd, baked, "read 4 (after reading the capture)", log);
        diagnostics = log.ToString();

        root.RemoveFromManagers();
        return pixels;
    }

    private static XnaColor[] ReadBaked(GraphicsDevice gd, RenderTarget2D baked, string label, System.Text.StringBuilder log)
    {
        int boundBefore = gd.GetRenderTargets().Length;
        XnaColor[] pixels = new XnaColor[CaptureSize * CaptureSize];
        baked.GetData(pixels);
        log.Append($"{label}: baked target {Describe(baked)}, targets bound {boundBefore}, ")
            .Append($"hole {pixels[(50 * CaptureSize) + 50]}, fill-only {pixels[(5 * CaptureSize) + 5]}").AppendLine();
        return pixels;
    }

    private static string Describe(RenderTarget2D? target) =>
        target == null
            ? "null"
            : $"#{System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(target)} {target.Width}x{target.Height} " +
              $"{target.RenderTargetUsage} disposed={target.IsDisposed}";

    private sealed class MinimalGame : SharedGameLease
    {
        protected override Microsoft.Xna.Framework.Color ClearColor => XnaColor.Black;

        protected override void OnInitialize() => Gum.GumService.Default.Initialize(Game, DefaultVisualsVersion.V3);

        protected override void OnDispose()
        {
            if (Gum.GumService.Default.IsInitialized)
            {
                Gum.GumService.Default.Uninitialize();
            }
        }
    }
}
