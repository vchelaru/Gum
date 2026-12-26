using Gum;
using SkiaHostTests;
using SkiaSharp;
using Xunit.Abstractions;

[assembly: Xunit.TestFramework("GodotGum.Tests.TestAssemblyInitialize", "GodotGum.Tests")]
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace GodotGum.Tests;

/// <summary>The shared Skia-host bootstrap over a canvas, with no Godot node.</summary>
public class TestAssemblyInitialize : SkiaHostTestFramework
{
    public TestAssemblyInitialize(IMessageSink messageSink) : base(messageSink)
    {
    }

    protected override void InitializeGum(SKCanvas canvas) =>
        GumService.Default.InitializeWithoutNode(canvas, CanvasWidth, CanvasHeight);
}
