using System.Diagnostics;
using Gum;
using Gum.GueDeriving;
using Gum.Wireframe;
using MonoGameGum.TestsCommon;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using SkiaSharp;

namespace SkiaGum.Tests.Renderer;

/// <summary>
/// Measures steady-frame draw time and allocation of a clipped scene (#8853). Runs only when the
/// GUM_PERF_PROBE_OUT environment variable names a file to append the result to; asserts nothing.
/// Run it in Release.
/// </summary>
public class SkiaDrawListPerfProbeTests
{
    public SkiaDrawListPerfProbeTests()
    {
        GraphicalUiElement.SetPropertyOnRenderable = CustomSetPropertyOnRenderable.SetPropertyOnRenderable;
    }

    static RectangleRuntime Rect(float x, float y) => new()
    { X = x, Y = y, Width = 12, Height = 12, IsFilled = true, FillColor = SKColors.Red };

    [Fact]
    public void SteadyFrame()
    {
        string? outputPath = Environment.GetEnvironmentVariable("GUM_PERF_PROBE_OUT");
        if (string.IsNullOrEmpty(outputPath))
        {
            return;
        }

        using SKSurface surface = SKSurface.Create(new SKImageInfo(400, 400));
        GumService.Default.Initialize(surface.Canvas, 400, 400);
        ContainerRuntime scene = new() { Width = 400, Height = 400 };
        for (int c = 0; c < 4; c++)
        {
            ContainerRuntime clip = new() { X = c * 95, Y = 10, Width = 90, Height = 180, ClipsChildren = true };
            if (c == 3) { clip.ClipMode = ClipMode.Bounds; }
            for (int i = 0; i < 20; i++) { clip.Children.Add(Rect((i % 5) * 20, (i / 5) * 50)); }
            ContainerRuntime nested = new() { X = 5, Y = 120, Width = 60, Height = 40, ClipsChildren = true };
            for (int i = 0; i < 5; i++) { nested.Children.Add(Rect(i * 15, 5)); }
            clip.Children.Add(nested);
            scene.Children.Add(clip);
        }
        ContainerRuntime rt = new() { X = 20, Y = 220, Width = 150, Height = 150, IsRenderTarget = true };
        for (int i = 0; i < 25; i++) { rt.Children.Add(Rect((i % 5) * 25, (i / 5) * 25)); }
        scene.Children.Add(rt);
        GumService.Default.Root.Children.Add(scene);
        try
        {
            for (int i = 0; i < 200; i++) { GumService.Default.Draw(); }
            const int frames = 600;
            long[] ticks = new long[frames];
            AllocationMeasurer.Drain();
            long allocated = 0;
            Stopwatch sw = new();
            for (int i = 0; i < frames; i++)
            {
                long before = AllocationMeasurer.ThreadBytes;
                sw.Restart();
                GumService.Default.Draw();
                sw.Stop();
                allocated += AllocationMeasurer.ThreadBytes - before;
                ticks[i] = sw.ElapsedTicks;
            }
            double Ms(int from, int to)
            {
                long[] slice = ticks[from..to];
                System.Array.Sort(slice);
                return slice[slice.Length / 2] * 1000.0 / Stopwatch.Frequency;
            }
#if DEBUG
            string cfg = "Debug";
#else
            string cfg = "Release";
#endif
            File.AppendAllText(outputPath,
                $"{cfg} alloc={allocated}B/{frames} frames; median ms all={Ms(0, frames):F4} h1={Ms(0, frames / 2):F4} h2={Ms(frames / 2, frames):F4}\n");
        }
        finally { GumService.Default.Root.Children.Remove(scene); }
    }
}
