using Gum;
using RenderingLibrary;

namespace GodotGum.Tests;

/// <summary>What every Skia host's GumService promises; the cases live in the shared base.</summary>
public class GumServiceContractTests : SkiaHostTests.GumServiceContractTestsBase
{
    protected override object? ConcreteCursor => GumService.Default.Cursor;

    protected override object? ConcreteKeyboard => GumService.Default.Keyboard;

    protected override IGumService ConcreteService => GumService.Default;
}
