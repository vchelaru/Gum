using System.Runtime.CompilerServices;
using GumTestSupport;

// RaylibScreenshotService drives process-wide statics (a single hidden raylib window,
// GumService.Default, SystemManagers.Default). Disable parallel execution so concurrent
// screenshot tests don't stomp on that shared state — mirrors
// Gum.ProjectServices.SkiaGum.Tests' TestAssemblyInitialize.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

internal static class TestAssemblyInitialize
{
    // These tests run on xunit v2, which has no Main of ours to do this in.
    [ModuleInitializer]
    internal static void Initialize() => BackgroundTestProcess.KeepInBackground();
}
