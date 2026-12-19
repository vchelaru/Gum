using Gum;
using GumRuntime;
using RenderingLibrary;
using Shouldly;
using SkiaSharp;

namespace SkiaGum.Tests;

/// <summary>
/// Gum.Expressions sets itself up on Skia with no call in game code (#9366): the Skia GumService raises the Initializing
/// hook. This project imports no package targets, so each test registers the package the way its module initializer does
/// and unregisters it after.
/// </summary>
public class ExpressionsAutoSetupTests : BaseTestClass
{
    [Fact]
    public void Initialize_AfterRegister_InstallsTheEvaluator_OnEveryInitialize()
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));
        ElementSaveExtensions.CustomEvaluateExpression = null;
        GumServiceExpressionsExtensions.Register();
        try
        {
            GumService.Default.Initialize(surface.Canvas, 200, 100);
            ElementSaveExtensions.CustomEvaluateExpression.ShouldNotBeNull();

            GumService.Default.Uninitialize();
            ElementSaveExtensions.CustomEvaluateExpression = null;
            GumService.Default.Initialize(surface.Canvas, 200, 100);
            ElementSaveExtensions.CustomEvaluateExpression.ShouldNotBeNull();

            GumServiceExpressionsExtensions.Register();
            GumServiceEvents.DescribeHandlers().Count(line => line.Contains(".GumServiceExpressionsExtensions.")).ShouldBe(1);
        }
        finally
        {
            GumService.Default.Uninitialize();
            GumServiceExpressionsExtensions.UnregisterForTests();
            ElementSaveExtensions.CustomEvaluateExpression = null;
        }
    }
}
