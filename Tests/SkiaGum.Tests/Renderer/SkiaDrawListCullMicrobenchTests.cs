using System.Diagnostics;
using System.Reflection;
using Gum;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using SkiaSharp;

namespace SkiaGum.Tests.Renderer;

/// <summary>
/// Times each piece of the Skia draw-list build over the perf probe's scene (#8853). Runs only when
/// GUM_PERF_PROBE_OUT names a file to append the ns-per-call table to; asserts nothing. Run it in Release.
/// </summary>
public class SkiaDrawListCullMicrobenchTests
{
    private delegate System.Drawing.Rectangle PixelRectFn(float left, float top, float right, float bottom);

    public SkiaDrawListCullMicrobenchTests()
    {
        GraphicalUiElement.SetPropertyOnRenderable = CustomSetPropertyOnRenderable.SetPropertyOnRenderable;
    }

    static RectangleRuntime Rect(float x, float y) => new()
    { X = x, Y = y, Width = 12, Height = 12, IsFilled = true, FillColor = SKColors.Red };

    static void CollectInsideClips(IRenderableIpso renderable, bool insideClip, List<IRenderableIpso> destination)
    {
        if (insideClip)
        {
            destination.Add(renderable);
        }
        bool childrenInside = insideClip || renderable.ClipsChildren;
        if (renderable.IsRenderTarget)
        {
            return;
        }
        foreach (IRenderableIpso child in renderable.Children)
        {
            CollectInsideClips(child, childrenInside, destination);
        }
    }

    [Fact]
    public void PiecesOfTheBuild()
    {
        string? outputPath = Environment.GetEnvironmentVariable("GUM_PERF_PROBE_OUT");
        if (string.IsNullOrEmpty(outputPath))
        {
            return;
        }

        using SKSurface surface = SKSurface.Create(new SKImageInfo(400, 400));
        GumService.Default.Initialize(surface.Canvas, 400, 400);
        ContainerRuntime scene = new() { Width = 400, Height = 400 };
        List<IRenderableIpso> clippers = new();
        for (int c = 0; c < 4; c++)
        {
            ContainerRuntime clip = new() { X = c * 95, Y = 10, Width = 90, Height = 180, ClipsChildren = true };
            if (c == 3) { clip.ClipMode = ClipMode.Bounds; }
            for (int i = 0; i < 20; i++) { clip.Children.Add(Rect((i % 5) * 20, (i / 5) * 50)); }
            ContainerRuntime nested = new() { X = 5, Y = 120, Width = 60, Height = 40, ClipsChildren = true };
            for (int i = 0; i < 5; i++) { nested.Children.Add(Rect(i * 15, 5)); }
            clip.Children.Add(nested);
            scene.Children.Add(clip);
            clippers.Add(clip);
            clippers.Add(nested);
        }
        GumService.Default.Root.Children.Add(scene);
        try
        {
            GumService.Default.Draw();
            RenderingLibrary.Graphics.Renderer renderer = SystemManagers.Default.Renderer;
            List<IRenderableIpso> inside = new();
            CollectInsideClips(scene, false, inside);
            List<IRenderableIpso> roots = new() { scene };

            BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic;
            Type type = typeof(RenderingLibrary.Graphics.Renderer);
            var getCull = (PlacedRectangleMapping)type.GetField("_getCullTestBounds", flags)!.GetValue(renderer)!;
            var getScissor = (PlacedRectangleMapping)type.GetField("_getScissorRectangle", flags)!.GetValue(renderer)!;
            var toPixel = (PixelRectFn)Delegate.CreateDelegate(typeof(PixelRectFn), type.GetMethod("ToPixelRectangle", flags)!);
            Func<IRenderableIpso, System.Drawing.Rectangle> emptyDelegate = r => default;
            PlacedRectangleMapping emptyPlaced = (r, x, y, rotation) => default;

            List<DrawCommand> commands = new();
            ClipBoundsSource skiaSource = new(getScissor, getCull);
            const int iterations = 2000;
            double scale = 1e9 / Stopwatch.Frequency;
            List<string> lines = new();

            double Time(string name, int callsPerIteration, Action iteration)
            {
                for (int i = 0; i < 200; i++) { iteration(); }
                long best = long.MaxValue;
                for (int round = 0; round < 5; round++)
                {
                    long start = Stopwatch.GetTimestamp();
                    for (int i = 0; i < iterations; i++) { iteration(); }
                    best = Math.Min(best, Stopwatch.GetTimestamp() - start);
                }
                double ns = best * scale / iterations / callsPerIteration;
                lines.Add($"{name,-44} calls/iter={callsPerIteration,4}  ns/call={ns,8:F1}");
                return ns;
            }

            int n = inside.Count;
            Time("BuildDrawList, skia delegates (per build)", 1, () => HierarchicalOrderer.Instance.BuildDrawList(roots, commands, skiaSource));
            Time("BuildDrawList, empty placed delegates (per build)", 1, () => HierarchicalOrderer.Instance.BuildDrawList(roots, commands, new ClipBoundsSource(emptyPlaced, emptyPlaced)));
            Time("BuildDrawList, no mapping (per build)", 1, () => HierarchicalOrderer.Instance.BuildDrawList(roots, commands, default));
            Time("GetCullTestBounds via placed delegate", n, () => { foreach (var r in inside) getCull(r, 10, 20, 0); });
            Time("GetScissorRectangle via placed delegate", clippers.Count, () => { foreach (var r in clippers) getScissor(r, 10, 20, 0); });
            Time("GetAbsoluteX+Y+Rotation (3 parent walks)", n, () => { foreach (var r in inside) { _ = r.GetAbsoluteX() + r.GetAbsoluteY() + r.GetAbsoluteRotation(); } });
            Time("ExpandWorldTopBottomForWrappedTextExcess", n, () => { foreach (var r in inside) { float t = 0, b = 12; CameraScissorExtensions.ExpandWorldTopBottomForWrappedTextExcess(r, ref t, ref b); } });
            Time("ToPixelRectangle (4 rounds + Rectangle)", n, () => { foreach (var r in inside) toPixel(1.3f, 2.6f, 13.3f, 14.6f); });
            Time("DrawsNothing", n, () => { foreach (var r in inside) HierarchicalOrderer.DrawsNothing(r); });
            Time("interface reads X,Y,Rotation,Parent,Width,Height", n, () => { foreach (var r in inside) { _ = r.X + r.Y + r.Rotation + r.Width + r.Height; _ = r.Parent; } });
            Time("empty delegate call", n, () => { foreach (var r in inside) emptyDelegate(r); });
            Time("IsFullyOutside", n, () => { var a = new System.Drawing.Rectangle(1, 2, 10, 10); var c = new System.Drawing.Rectangle(0, 0, 90, 180); foreach (var r in inside) CameraScissorExtensions.IsFullyOutside(a, c, 15); });

#if DEBUG
            string cfg = "Debug";
#else
            string cfg = "Release";
#endif
            File.AppendAllText(outputPath, $"--- microbench {cfg}, {n} renderables inside clips, {clippers.Count} clippers\n" + string.Join("\n", lines) + "\n");
        }
        finally { GumService.Default.Root.Children.Remove(scene); }
    }
}
