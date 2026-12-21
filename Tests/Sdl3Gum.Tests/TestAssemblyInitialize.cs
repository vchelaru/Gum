using Gum;
using SkiaHostTests;
using SkiaSharp;
using Xunit.Abstractions;

[assembly: Xunit.TestFramework("Sdl3Gum.Tests.TestAssemblyInitialize", "Sdl3Gum.Tests")]
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Sdl3Gum.Tests;

/// <summary>The shared Skia-host bootstrap over a canvas, with no SDL window or renderer.</summary>
public class TestAssemblyInitialize : SkiaHostTestFramework
{
    public TestAssemblyInitialize(IMessageSink messageSink) : base(messageSink)
    {
    }

    protected override void InitializeGum(SKCanvas canvas) =>
        GumService.Default.InitializeWithoutRenderer(canvas, CanvasWidth, CanvasHeight);
}
