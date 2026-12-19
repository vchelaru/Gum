using Gum;
using Gum.Renderables;
using GumRuntime;
using Shouldly;

namespace GumAddOns.Tests;

/// <summary>
/// Referencing Gum.Shapes sets it up with no call in game code (#9366). This project imports GumShapes.AutoRegister.targets
/// the way the package's buildTransitive targets do for a game, so its module initializer registered it before any test.
/// </summary>
public class ShapesAutoSetupTests
{
    [Fact]
    public void Initialize_NoSetupCall_InitializesTheShapeRenderer_AndRegistersTheShapeTypes()
    {
        using AddOnDeviceHost host = new AddOnDeviceHost();
        GumService service = new GumService();
        try
        {
            service.Initialize(host.GraphicsDevice);

            ShapeRenderer.Self.IsInitialized.ShouldBeTrue();
            ElementSaveExtensions.IsRegistered("Arc").ShouldBeTrue();
        }
        finally
        {
            Cleanup(service);
        }
    }

    [Fact]
    public void Uninitialize_Last_ReleasesTheShapeRenderer_AndInitializeSetsUpAgain()
    {
        using AddOnDeviceHost host = new AddOnDeviceHost();
        GumService service = new GumService();
        try
        {
            service.Initialize(host.GraphicsDevice);
            ShapeRenderer.Self.IsInitialized.ShouldBeTrue();

            service.Uninitialize();
            ShapeRenderer.Self.IsInitialized.ShouldBeFalse();

            service.Initialize(host.GraphicsDevice);
            ShapeRenderer.Self.IsInitialized.ShouldBeTrue();
            ElementSaveExtensions.IsRegistered("Arc").ShouldBeTrue();
        }
        finally
        {
            Cleanup(service);
        }
    }

    [Fact]
    public void ObsoleteUseShapes_BeforeAndAfterInitialize_DoesNothing()
    {
        using AddOnDeviceHost host = new AddOnDeviceHost();
        GumService service = new GumService();
        try
        {
#pragma warning disable CS0618 // The obsolete call a game may still make.
            service.UseShapes().ShouldBeSameAs(service);
            ShapeRenderer.Self.IsInitialized.ShouldBeFalse();

            service.Initialize(host.GraphicsDevice);
            ShapeRenderer.Self.Uninitialize();
            service.UseShapes();
#pragma warning restore CS0618

            ShapeRenderer.Self.IsInitialized.ShouldBeFalse();
        }
        finally
        {
            Cleanup(service);
        }
    }

    [Fact]
    public void Register_AgainAfterTheModuleInitializer_AddsNoSecondHandler()
    {
        int before = AddOnHookOrderTests.HandlerCount(nameof(GumServiceShapesExtensions));

        GumServiceShapesExtensions.Register();
        GumServiceShapesExtensions.Register();

        before.ShouldBe(3); // Initializing, GraphicsDeviceReady and Uninitializing
        AddOnHookOrderTests.HandlerCount(nameof(GumServiceShapesExtensions)).ShouldBe(before);
    }

    private static void Cleanup(GumService service)
    {
        if (service.IsInitialized)
        {
            service.Uninitialize();
        }
        ShapeRenderer.Self.Uninitialize();
    }
}
