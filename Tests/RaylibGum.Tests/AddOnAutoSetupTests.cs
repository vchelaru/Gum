using Gum;
using Gum.Forms;
using Gum.Wireframe;
using GumRuntime;
using KernSmith.Gum;
using RaylibGum.Renderables;
using RenderingLibrary;
using Shouldly;

namespace RaylibGum.Tests;

/// <summary>
/// KernSmith.RaylibGum and Gum.Expressions set themselves up on raylib with no call in game code (#9366): the raylib
/// GumService raises the package hooks. This project imports no package targets, so each test registers the packages the
/// way their module initializers do and unregisters them after.
/// </summary>
public class AddOnAutoSetupTests
{
    [Fact]
    public void Initialize_AfterRegister_InstallsKernSmithAndTheEvaluator_TheLastUninitializeRemovesThem_AndInitializeSetsUpAgain()
    {
        Run(() =>
        {
            GumService.Default.Initialize(DefaultVisualsVersion.V3);
            CustomSetPropertyOnRenderable.InMemoryFontCreator.ShouldBeOfType<KernSmithRaylibFontCreator>()
                .ShouldBeSameAs(GumServiceKernSmithExtensions.AutomaticCreator);
            ElementSaveExtensions.CustomEvaluateExpression.ShouldNotBeNull();

            GumService.Default.Uninitialize();
            CustomSetPropertyOnRenderable.InMemoryFontCreator.ShouldBeNull();
            ElementSaveExtensions.CustomEvaluateExpression.ShouldBeNull();

            GumService.Default.Initialize(DefaultVisualsVersion.V3);
            CustomSetPropertyOnRenderable.InMemoryFontCreator.ShouldBeOfType<KernSmithRaylibFontCreator>();
            ElementSaveExtensions.CustomEvaluateExpression.ShouldNotBeNull();
        });
    }

    [Fact]
    public void ObsoleteUseCalls_DoNothing()
    {
        Run(() =>
        {
            GumService.Default.Initialize(DefaultVisualsVersion.V3);
            CustomSetPropertyOnRenderable.InMemoryFontCreator = null;
            ElementSaveExtensions.CustomEvaluateExpression = null;

#pragma warning disable CS0618 // The obsolete calls a game may still make.
            GumService.Default.UseKernSmith().UseExpressions().ShouldBeSameAs(GumService.Default);
#pragma warning restore CS0618

            CustomSetPropertyOnRenderable.InMemoryFontCreator.ShouldBeNull();
            ElementSaveExtensions.CustomEvaluateExpression.ShouldBeNull();
        });
    }

    [Fact]
    public void Register_Twice_AddsNoSecondHandler()
    {
        Run(() =>
        {
            GumServiceKernSmithExtensions.Register();
            GumServiceExpressionsExtensions.Register();

            HandlerCount(nameof(GumServiceKernSmithExtensions)).ShouldBe(2);
            HandlerCount(nameof(GumServiceExpressionsExtensions)).ShouldBe(1);
        });
    }

    private static int HandlerCount(string extensionsClassName) =>
        GumServiceEvents.DescribeHandlers().Count(line => line.Contains("." + extensionsClassName + "."));

    private static void Run(Action test)
    {
        GumService.Default.Uninitialize();
        CustomSetPropertyOnRenderable.InMemoryFontCreator = null;
        ElementSaveExtensions.CustomEvaluateExpression = null;
        GumServiceKernSmithExtensions.Register();
        GumServiceExpressionsExtensions.Register();
        try
        {
            test();
        }
        finally
        {
            GumService.Default.Uninitialize();
            GumServiceKernSmithExtensions.UnregisterForTests();
            GumServiceExpressionsExtensions.UnregisterForTests();
            CustomSetPropertyOnRenderable.InMemoryFontCreator = null;
            ElementSaveExtensions.CustomEvaluateExpression = null;
            TestAssemblyInitialize.ApplyDefaultTestState();
        }
    }
}
