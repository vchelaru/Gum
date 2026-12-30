using Apos.Shapes;
using Gum;
using Gum.GueDeriving;
using Gum.Renderables;
using GumRuntime;
using Microsoft.Xna.Framework.Graphics;
using Shouldly;
using Color = Microsoft.Xna.Framework.Color;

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

    // KNI's Reach device refuses Apos.Shapes' 32-bit indices with a NotSupportedException.
    [Fact]
    public void InitializeShapeRenderer_NotSupportedOnReach_ThrowsTheHiDefMessage_ButPassesThroughOnHiDef()
    {
        NotSupportedException reachFailure = new NotSupportedException("Reach profile does not support 32 bit indices");

        InvalidOperationException translated = Should.Throw<InvalidOperationException>(() =>
            GumServiceShapesExtensions.InitializeShapeRenderer(
                Microsoft.Xna.Framework.Graphics.GraphicsProfile.Reach, () => throw reachFailure));

        translated.Message.ShouldContain("_graphics.GraphicsProfile = GraphicsProfile.HiDef;");
        translated.InnerException.ShouldBeSameAs(reachFailure);
        Should.Throw<NotSupportedException>(() =>
            GumServiceShapesExtensions.InitializeShapeRenderer(
                Microsoft.Xna.Framework.Graphics.GraphicsProfile.HiDef, () => throw reachFailure))
            .ShouldBeSameAs(reachFailure);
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ShapeRendererInitialize_AfterAutomaticSetup_KeepsTheBatch_AndShapesStillDraw(bool passDevice)
    {
        using AddOnDeviceHost host = new AddOnDeviceHost();
        GumService service = new GumService();
        try
        {
            service.Initialize(host.GraphicsDevice);
            ShapeBatch automaticBatch = ShapeRenderer.Self.ShapeBatch;

            InitializeShapeRenderer(host, passDevice);

            ShapeRenderer.Self.ShapeBatch.ShouldBeSameAs(automaticBatch);
            DrawCircleAndReadCenter(service, host.GraphicsDevice).ShouldBe(Color.Red);
        }
        finally
        {
            Cleanup(service);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ShapeRendererInitialize_AfterUninitialize_SetsUpAgain_AndShapesDraw(bool passDevice)
    {
        using AddOnDeviceHost host = new AddOnDeviceHost();
        GumService service = new GumService();
        try
        {
            service.Initialize(host.GraphicsDevice);
            ShapeRenderer.Self.Uninitialize();

            InitializeShapeRenderer(host, passDevice);
            InitializeShapeRenderer(host, passDevice);

            ShapeRenderer.Self.IsInitialized.ShouldBeTrue();
            DrawCircleAndReadCenter(service, host.GraphicsDevice).ShouldBe(Color.Red);
        }
        finally
        {
            Cleanup(service);
        }
    }

    [Fact]
    public void ShapeRendererInitialize_OnAnotherDevice_ThrowsSayingToUninitialize_AndThatWorks()
    {
        try
        {
            using (AddOnDeviceHost firstHost = new AddOnDeviceHost())
            {
                InitializeShapeRenderer(firstHost, passDevice: true);
            }
            using AddOnDeviceHost secondHost = new AddOnDeviceHost();

            InvalidOperationException exception = Should.Throw<InvalidOperationException>(() =>
                InitializeShapeRenderer(secondHost, passDevice: true));
            exception.Message.ShouldContain("ShapeRenderer.Self.Uninitialize()");

            ShapeRenderer.Self.Uninitialize();
            InitializeShapeRenderer(secondHost, passDevice: true);

            ShapeRenderer.Self.ShapeBatch.GraphicsDevice.ShouldBeSameAs(secondHost.GraphicsDevice);
        }
        finally
        {
            ShapeRenderer.Self.Uninitialize();
        }
    }

    private static void InitializeShapeRenderer(AddOnDeviceHost host, bool passDevice)
    {
        if (passDevice)
        {
            ShapeRenderer.Self.Initialize(host.GraphicsDevice, null!);
        }
        else
        {
#pragma warning disable CS0618 // The obsolete call a game may still make.
            ShapeRenderer.Self.Initialize();
#pragma warning restore CS0618
        }
    }

    // A filled circle draws only through the shape renderer.
    private static Color DrawCircleAndReadCenter(GumService service, GraphicsDevice graphicsDevice)
    {
        CircleRuntime circle = new CircleRuntime { Width = 40, Height = 40, IsFilled = true, FillColor = Color.Red };
        service.Root.Children.Add(circle);
        using RenderTarget2D target = new RenderTarget2D(graphicsDevice, 64, 64);
        graphicsDevice.SetRenderTarget(target);
        graphicsDevice.Clear(Color.Black);
        service.Draw();
        graphicsDevice.SetRenderTarget(null);

        Color[] pixels = new Color[64 * 64];
        target.GetData(pixels);
        return pixels[20 * 64 + 20];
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
