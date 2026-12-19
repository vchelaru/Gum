using Gum;
using GumRuntime;
using Shouldly;

namespace GumAddOns.Tests;

/// <summary>
/// Referencing Gum.Expressions sets it up with no call in game code (#9366): Initialize installs the expression evaluator,
/// and the last Uninitialize clears it with the other registrations.
/// </summary>
public class ExpressionsAutoSetupTests
{
    [Fact]
    public void Initialize_NoSetupCall_InstallsTheEvaluator_AndTheLastUninitializeClearsIt_AndInitializeSetsUpAgain()
    {
        using AddOnDeviceHost host = new AddOnDeviceHost();
        GumService service = new GumService();
        ElementSaveExtensions.CustomEvaluateExpression = null;
        try
        {
            service.Initialize(host.GraphicsDevice);
            ElementSaveExtensions.CustomEvaluateExpression.ShouldNotBeNull();

            service.Uninitialize();
            ElementSaveExtensions.CustomEvaluateExpression.ShouldBeNull();

            service.Initialize(host.GraphicsDevice);
            ElementSaveExtensions.CustomEvaluateExpression.ShouldNotBeNull();
        }
        finally
        {
            if (service.IsInitialized)
            {
                service.Uninitialize();
            }
            ElementSaveExtensions.CustomEvaluateExpression = null;
        }
    }

    [Fact]
    public void ObsoleteUseExpressions_DoesNothing()
    {
        ElementSaveExtensions.CustomEvaluateExpression = null;
        GumService service = new GumService();

#pragma warning disable CS0618 // The obsolete call a game may still make.
        service.UseExpressions().ShouldBeSameAs(service);
#pragma warning restore CS0618

        ElementSaveExtensions.CustomEvaluateExpression.ShouldBeNull();
    }

    [Fact]
    public void Register_AgainAfterTheModuleInitializer_AddsNoSecondHandler()
    {
        int before = AddOnHookOrderTests.HandlerCount(nameof(GumServiceExpressionsExtensions));

        GumServiceExpressionsExtensions.Register();
        GumServiceExpressionsExtensions.Register();

        before.ShouldBe(1); // Initializing
        AddOnHookOrderTests.HandlerCount(nameof(GumServiceExpressionsExtensions)).ShouldBe(before);
    }
}
