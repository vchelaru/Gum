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
            Gum.GumService.Default.Initialize(DefaultVisualsVersion.V3);
            CustomSetPropertyOnRenderable.InMemoryFontCreator.ShouldBeOfType<KernSmithRaylibFontCreator>()
                .ShouldBeSameAs(GumServiceKernSmithExtensions.AutomaticCreator);
            ElementSaveExtensions.CustomEvaluateExpression.ShouldNotBeNull();

            Gum.GumService.Default.Uninitialize();
            CustomSetPropertyOnRenderable.InMemoryFontCreator.ShouldBeNull();
            ElementSaveExtensions.CustomEvaluateExpression.ShouldBeNull();

            Gum.GumService.Default.Initialize(DefaultVisualsVersion.V3);
            CustomSetPropertyOnRenderable.InMemoryFontCreator.ShouldBeOfType<KernSmithRaylibFontCreator>();
            ElementSaveExtensions.CustomEvaluateExpression.ShouldNotBeNull();
        });
    }

    [Fact]
    public void LastUninitialize_ClearsTheFallbackFonts_AndLeavesGrowthAlone()
    {
        Run(() =>
        {
            Gum.GumService.Default.Initialize(DefaultVisualsVersion.V3);
            KernSmithRaylibFontCreator own = new KernSmithRaylibFontCreator();
            CustomSetPropertyOnRenderable.InMemoryFontCreator = own;
            Gum.GumService.Default.UseFallbackFonts("Liberation Sans").UseFallbackFonts("Liberation Sans");
            own.FallbackFonts.ShouldNotBeEmpty();

            Gum.GumService.Default.Uninitialize();

            own.FallbackFonts.ShouldBeEmpty();
            Gum.GueDeriving.TextRuntime.UseAutomaticFontGrowth.ShouldBeTrue();
        });
    }

    [Fact]
    public void LastUninitialize_StopsRetryingTheTextsOfThatRun()
    {
        Run(() =>
        {
            Gum.GumService.Default.Initialize(DefaultVisualsVersion.V3);
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();
            Gum.GumService.Default.UseFallbackFonts("Liberation Sans");
            Gum.GueDeriving.TextRuntime text = new() { Font = "Liberation Sans", FontSize = 24, Text = "A\U00012000" };
            Gum.GueDeriving.TextRuntime.IsWaitingForRetry(text).ShouldBeTrue();

            Gum.GumService.Default.Uninitialize();

            Gum.GueDeriving.TextRuntime.IsWaitingForRetry(text).ShouldBeFalse();
        });
    }

    [Fact]
    public void UseKernSmith_NullableBackendHoldingNull_KeepsTheAutomaticCreator()
    {
        Run(() =>
        {
            Gum.GumService.Default.Initialize(DefaultVisualsVersion.V3);
            KernSmith.RasterizerBackend? backend = null;

            Gum.GumService.Default.UseKernSmith(backend).ShouldBeSameAs(Gum.GumService.Default);

            CustomSetPropertyOnRenderable.InMemoryFontCreator.ShouldNotBeNull()
                .ShouldBeSameAs(GumServiceKernSmithExtensions.AutomaticCreator);
        });
    }

    [Fact]
    public void ObsoleteUseCalls_DoNothing()
    {
        Run(() =>
        {
            Gum.GumService.Default.Initialize(DefaultVisualsVersion.V3);
            CustomSetPropertyOnRenderable.InMemoryFontCreator = null;
            ElementSaveExtensions.CustomEvaluateExpression = null;

#pragma warning disable CS0618 // The obsolete calls a game may still make.
            Gum.GumService.Default.UseKernSmith().UseExpressions().ShouldBeSameAs(Gum.GumService.Default);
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
        bool savedGrowth = Gum.GueDeriving.TextRuntime.UseAutomaticFontGrowth;
        Gum.GueDeriving.TextRuntime.UseAutomaticFontGrowth = false;
        Gum.GumService.Default.Uninitialize();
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
            Gum.GumService.Default.Uninitialize();
            GumServiceKernSmithExtensions.UnregisterForTests();
            GumServiceExpressionsExtensions.UnregisterForTests();
            CustomSetPropertyOnRenderable.InMemoryFontCreator = null;
            ElementSaveExtensions.CustomEvaluateExpression = null;
            Gum.GueDeriving.TextRuntime.UseAutomaticFontGrowth = savedGrowth;
            TestAssemblyInitialize.ApplyDefaultTestState();
        }
    }
}
