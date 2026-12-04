using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Gum.GueDeriving;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Xunit;

namespace MonoGameGum.Tests.RenderingLibraries;

/// <summary>
/// Measures how long <see cref="HierarchicalOrderer.BuildDrawList(IList{IRenderableIpso}, List{DrawCommand}, ClipBoundsSource)"/>
/// takes on the clipped scene of SkiaGum's <c>SkiaDrawListPerfProbeTests</c>, with the off-screen cull
/// on and off. Runs only when the GUM_PERF_PROBE_OUT environment variable names a file to append the
/// result to; asserts nothing. Run it in Release.
/// </summary>
public class OrdererCullPerfProbeTests : BaseTestClass
{
    static ColoredRectangleRuntime Rect(float x, float y) => new() { X = x, Y = y, Width = 12, Height = 12 };

    internal static ContainerRuntime BuildProbeScene()
    {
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
        scene.UpdateLayout();
        return scene;
    }

    internal static Camera ProbeCamera() => new()
    {
        ClientWidth = 400,
        ClientHeight = 400,
        CameraCenterOnScreen = CameraCenterOnScreen.TopLeft,
    };

    [Fact]
    public void SteadyFrame()
    {
        string? outputPath = Environment.GetEnvironmentVariable("GUM_PERF_PROBE_OUT");
        if (string.IsNullOrEmpty(outputPath))
        {
            return;
        }

        List<IRenderableIpso> roots = new() { BuildProbeScene() };
        List<DrawCommand> commands = new();
        ClipBoundsSource clipBounds = new(ProbeCamera());
        bool previousCull = CameraScissorExtensions.CullOffscreenWhenClipped;

        const int buildsPerSample = 200;
        const int samplesPerBlock = 150;
        const int blocks = 4; // alternating cull on, off, on, off
        List<long>[] ticks = { new(), new() };
        try
        {
            for (int warm = 0; warm < 2000; warm++)
            {
                HierarchicalOrderer.Instance.BuildDrawList(roots, commands, clipBounds);
            }
            Stopwatch sw = new();
            for (int block = 0; block < blocks; block++)
            {
                int mode = block % 2; // 0 = cull on, 1 = cull off
                CameraScissorExtensions.CullOffscreenWhenClipped = mode == 0;
                for (int s = 0; s < samplesPerBlock; s++)
                {
                    sw.Restart();
                    for (int b = 0; b < buildsPerSample; b++)
                    {
                        HierarchicalOrderer.Instance.BuildDrawList(roots, commands, clipBounds);
                    }
                    sw.Stop();
                    ticks[mode].Add(sw.ElapsedTicks);
                }
            }
        }
        finally
        {
            CameraScissorExtensions.CullOffscreenWhenClipped = previousCull;
        }

        double Us(List<long> list, int from, int to)
        {
            long[] slice = list.GetRange(from, to - from).ToArray();
            Array.Sort(slice);
            return slice[slice.Length / 2] * 1_000_000.0 / Stopwatch.Frequency / buildsPerSample;
        }
#if DEBUG
        string cfg = "Debug";
#else
        string cfg = "Release";
#endif
        int n = ticks[0].Count;
        File.AppendAllText(outputPath,
            $"{cfg} commands={commands.Count} median us/build cullOn={Us(ticks[0], 0, n):F3} (h1={Us(ticks[0], 0, n / 2):F3} h2={Us(ticks[0], n / 2, n):F3}) " +
            $"cullOff={Us(ticks[1], 0, n):F3} (h1={Us(ticks[1], 0, n / 2):F3} h2={Us(ticks[1], n / 2, n):F3})\n");
    }

    /// <summary>
    /// Measures one <see cref="HierarchicalOrderer.DrawsNothing"/> call, averaged over every renderable
    /// of the probe scene. Same gate as <see cref="SteadyFrame"/>.
    /// </summary>
    [Fact]
    public void DrawsNothingPerCall()
    {
        string? outputPath = Environment.GetEnvironmentVariable("GUM_PERF_PROBE_OUT");
        if (string.IsNullOrEmpty(outputPath))
        {
            return;
        }

        List<IRenderableIpso> all = new();
        void Collect(IRenderableIpso renderable)
        {
            all.Add(renderable);
            foreach (IRenderableIpso child in renderable.Children) { Collect(child); }
        }
        Collect(BuildProbeScene());
        IRenderableIpso[] items = all.ToArray();

        const int passesPerSample = 500;
        const int samples = 300;
        int drawsNothingCount = 0;
        for (int warm = 0; warm < 5000; warm++)
        {
            foreach (IRenderableIpso item in items) { if (HierarchicalOrderer.DrawsNothing(item)) { drawsNothingCount++; } }
        }
        List<long> ticks = new();
        Stopwatch sw = new();
        for (int s = 0; s < samples; s++)
        {
            sw.Restart();
            for (int p = 0; p < passesPerSample; p++)
            {
                foreach (IRenderableIpso item in items) { if (HierarchicalOrderer.DrawsNothing(item)) { drawsNothingCount++; } }
            }
            sw.Stop();
            ticks.Add(sw.ElapsedTicks);
        }
        double Ns(int from, int to)
        {
            long[] slice = ticks.GetRange(from, to - from).ToArray();
            Array.Sort(slice);
            return slice[slice.Length / 2] * 1_000_000_000.0 / Stopwatch.Frequency / passesPerSample / items.Length;
        }
        File.AppendAllText(outputPath,
            $"DrawsNothing renderables={items.Length} ns/call={Ns(0, samples):F2} (h1={Ns(0, samples / 2):F2} h2={Ns(samples / 2, samples):F2}) count={drawsNothingCount}\n");
    }
}
