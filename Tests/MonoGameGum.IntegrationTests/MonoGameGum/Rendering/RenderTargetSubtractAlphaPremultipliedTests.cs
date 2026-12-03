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
            XnaColor[] pixels = Render(new XnaColor((byte)128, (byte)128, (byte)128, (byte)128));

            XnaColor hole = pixels[(50 * CaptureSize) + 50];
            XnaColor corner = pixels[(5 * CaptureSize) + 5];
            string diag = $"DIAG8846 hole={hole} corner={corner} | {_diag}";
            TestContext.Current.TestOutputHelper?.WriteLine(diag);
            const int tolerance = 6;
            System.Math.Abs(hole.R - 100).ShouldBeLessThanOrEqualTo(tolerance, diag);
            System.Math.Abs(hole.G - 15).ShouldBeLessThanOrEqualTo(tolerance);
            System.Math.Abs(hole.B - 15).ShouldBeLessThanOrEqualTo(tolerance);
            System.Math.Abs(hole.A - 128).ShouldBeLessThanOrEqualTo(tolerance);
        }
        finally
        {
            Renderer.NormalBlendState = previous;
        }
    }

    private static XnaColor[] Render(XnaColor premultipliedMaskColor)
    {
        using MinimalGame game = new();
        _diag = "beforeFrame: " + DescribeState(game.GraphicsDevice, SystemManagers.Default?.Renderer);
        game.RunOneFrame();

        GraphicsDevice gd = game.GraphicsDevice;
        SystemManagers managers = SystemManagers.Default;
        Renderer renderer = managers.Renderer;
        _diag += " || afterFrame: " + DescribeState(gd, renderer);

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
            gd.SetRenderTarget(capture);
            gd.Clear(XnaColor.Black);
            renderer.Draw(managers);
        }
        gd.SetRenderTarget(null);

        XnaColor[] pixels = new XnaColor[CaptureSize * CaptureSize];
        // The composite-back blit is not read: this harness has no FRB shader, so it can't model the
        // premultiplied blit. The baked target is what the blend under test writes.
        RenderTarget2D baked = renderer.TryGetBakedRenderTargetFor(renderTarget)!;
        baked.GetData(pixels);
        _diag += " || afterDraw: " + DescribeState(gd, renderer) + $" baked={baked.Width}x{baked.Height} fmt={baked.Format} usage={baked.RenderTargetUsage}";

        root.RemoveFromManagers();
        return pixels;
    }

    // TEMP #8846 diagnostics.
    private static string _diag = "";

    private static string DescribeState(GraphicsDevice gd, Renderer? renderer)
    {
        System.Text.StringBuilder sb = new();
        sb.Append($"dev scissor={gd.ScissorRectangle} rsScissor={gd.RasterizerState?.ScissorTestEnable} cull={gd.RasterizerState?.CullMode} blend={gd.BlendState?.Name}/{gd.BlendState?.ColorSourceBlend}/{gd.BlendState?.ColorDestinationBlend} vp={gd.Viewport.Bounds} rts={gd.GetRenderTargets().Length} samp0={gd.SamplerStates[0]?.Name}/{gd.SamplerStates[0]?.Filter} tex0={gd.Textures[0]?.GetType().Name};");
        sb.Append($" normalBlend={Renderer.NormalBlendState} cullOff={CameraScissorExtensions.CullOffscreenWhenClipped} hier={Renderer.RenderUsingHierarchy};");
        if (renderer != null)
        {
            System.Reflection.BindingFlags f = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            foreach (string name in new[] { "_immediateBoundsClip", "_bakedContainer", "_isBakingRenderTarget" })
            {
                sb.Append($" {name}={typeof(Renderer).GetField(name, f)?.GetValue(renderer) ?? "null"}");
            }
            object? stack = typeof(Renderer).GetField("_clipScopeStack", f)?.GetValue(renderer);
            sb.Append($" clipStack={(stack as System.Collections.ICollection)?.Count}");
            object? rsv = typeof(Renderer).GetField("mRenderStateVariables", f)?.GetValue(renderer);
            if (rsv != null)
            {
                foreach (System.Reflection.PropertyInfo p in rsv.GetType().GetProperties())
                {
                    sb.Append($" rsv.{p.Name}={p.GetValue(rsv)}");
                }
                foreach (System.Reflection.FieldInfo fi in rsv.GetType().GetFields())
                {
                    sb.Append($" rsv.{fi.Name}={fi.GetValue(rsv)}");
                }
            }
            sb.Append($" cam={renderer.Camera.X},{renderer.Camera.Y},z{renderer.Camera.Zoom} layers={renderer.Layers.Count}");
        }
        return sb.ToString();
    }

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
