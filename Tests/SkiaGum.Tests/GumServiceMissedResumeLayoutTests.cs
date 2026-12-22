using Gum;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary;
using Shouldly;
using SkiaSharp;

namespace SkiaGum.Tests;

/// <summary>
/// Update runs the work of a SuspendLayout that was never resumed because the caller cleared
/// IsAllLayoutSuspended directly, and stops recording for it.
/// </summary>
public class GumServiceMissedResumeLayoutTests : BaseTestClass
{
    [Fact]
    public void Update_AfterMissedResumeAndFlagClearedDirectly_LaysOutDeferredWork()
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));
        GumService.Default.Initialize(surface.Canvas, 200, 100);
        ContainerRuntime child = new ContainerRuntime { WidthUnits = DimensionUnitType.Absolute, Width = 10 };
        ((IGumService)GumService.Default).SuspendLayout();
        child.Width = 80;
        GraphicalUiElement.IsAllLayoutSuspended = false;
        child.AbsoluteWidth.ShouldBe(10);

        GumService.Default.Update(0);

        child.AbsoluteWidth.ShouldBe(80);
    }
}
