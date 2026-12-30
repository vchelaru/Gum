using Gum;
using Gum.GueDeriving;
using Gum.Wireframe;
using KernSmith.Gum;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;

namespace GumAddOns.Tests;

/// <summary>
/// Referencing KernSmith.MonoGameGum sets it up with no call in game code (#9366): Initialize installs a KernSmith font
/// creator on the platform's default rasterizer and turns on automatic font growth, and the last Uninitialize undoes both.
/// </summary>
public class KernSmithAutoSetupTests
{
    [Fact]
    public void Initialize_NoSetupCall_InstallsAKernSmithFontCreator_AndTurnsOnFontGrowth()
    {
        using AddOnDeviceHost host = new AddOnDeviceHost();
        GumService service = new GumService();
        Reset(growth: false);
        try
        {
            service.Initialize(host.GraphicsDevice);

            CustomSetPropertyOnRenderable.InMemoryFontCreator.ShouldBeOfType<KernSmithFontCreator>()
                .ShouldBeSameAs(GumServiceKernSmithExtensions.AutomaticCreator);
            TextRuntime.UseAutomaticFontGrowth.ShouldBeTrue();
            // A font KernSmith generated, not one loaded from disk.
            TextRuntime text = new TextRuntime { FontSize = 31, Text = "KernSmith" };
            ((KernSmithFontCreator)CustomSetPropertyOnRenderable.InMemoryFontCreator!).AtlasPages
                .ShouldContain(text.Typeface!.Texture);
        }
        finally
        {
            Cleanup(service);
        }
    }

    [Fact]
    public void Uninitialize_OnlyTheLast_RemovesTheCreatorAndRestoresFontGrowth_AndInitializeSetsUpAgain()
    {
        using AddOnDeviceHost host = new AddOnDeviceHost();
        GumService first = new GumService();
        GumService second = new GumService();
        Reset(growth: false);
        try
        {
            first.Initialize(host.GraphicsDevice);
            second.Initialize(host.GraphicsDevice);
            KernSmithFontCreator? installed = GumServiceKernSmithExtensions.AutomaticCreator;
            installed.ShouldNotBeNull();

            first.Uninitialize();
            CustomSetPropertyOnRenderable.InMemoryFontCreator.ShouldBeSameAs(installed);

            second.Uninitialize();
            CustomSetPropertyOnRenderable.InMemoryFontCreator.ShouldBeNull();
            TextRuntime.UseAutomaticFontGrowth.ShouldBeFalse();

            first.Initialize(host.GraphicsDevice);
            CustomSetPropertyOnRenderable.InMemoryFontCreator.ShouldBeOfType<KernSmithFontCreator>();
            TextRuntime.UseAutomaticFontGrowth.ShouldBeTrue();
        }
        finally
        {
            Cleanup(first);
            Cleanup(second);
        }
    }

    [Fact]
    public void Initialize_WithACreatorTheGameInstalled_KeepsIt_AndTheLastUninitializeLeavesIt()
    {
        using AddOnDeviceHost host = new AddOnDeviceHost();
        GumService service = new GumService();
        Reset(growth: false);
        try
        {
            service.Initialize(host.GraphicsDevice);
            service.UseKernSmith(KernSmith.RasterizerBackend.StbTrueType);
            IInMemoryFontCreator? own = CustomSetPropertyOnRenderable.InMemoryFontCreator;
            own.ShouldNotBeSameAs(GumServiceKernSmithExtensions.AutomaticCreator);

            service.Uninitialize();

            CustomSetPropertyOnRenderable.InMemoryFontCreator.ShouldBeSameAs(own);
        }
        finally
        {
            Cleanup(service);
        }
    }

    [Fact]
    public void LastUninitialize_EndsTheFallbackFonts_OfACreatorTheGameInstalled()
    {
        using AddOnDeviceHost host = new AddOnDeviceHost();
        GumService service = new GumService();
        Reset(growth: false);
        try
        {
            KernSmithFontCreator.RegisterFont("Ended Fallback", File.ReadAllBytes(Path.GetFullPath(Path.Combine(
                AppContext.BaseDirectory, "..", "..", "..", "..", "..",
                "Integrations", "KernSmith", "KernSmith.GumCommon", "Fonts", "LiberationSans-Regular.ttf"))));
            service.Initialize(host.GraphicsDevice);
            service.UseKernSmith(new KernSmith.IncrementalAtlas(512, 512));
            service.UseFallbackFonts("Ended Fallback");

            service.Uninitialize();
            KernSmithFontCreator.ClearRegisteredFonts();
            service.Initialize(host.GraphicsDevice);
            service.UseKernSmith(new KernSmith.IncrementalAtlas(512, 512));

            CustomSetPropertyOnRenderable.InMemoryFontCreator.ShouldBeOfType<KernSmithFontCreator>().FallbackFonts.ShouldBeEmpty();
        }
        finally
        {
            KernSmithFontCreator.ClearRegisteredFonts();
            Cleanup(service);
        }
    }

    [Fact]
    public void UseKernSmith_WithAnAtlas_AfterTheAutomaticSetup_ReplacesIt_AndFontsPackIntoThatAtlas()
    {
        using AddOnDeviceHost host = new AddOnDeviceHost();
        GumService service = new GumService();
        Reset(growth: false);
        try
        {
            service.Initialize(host.GraphicsDevice);
            KernSmith.IncrementalAtlas atlas = new KernSmith.IncrementalAtlas(512, 512);

            service.UseKernSmith(atlas, backend: KernSmith.RasterizerBackend.StbTrueType);

            KernSmithFontCreator own = CustomSetPropertyOnRenderable.InMemoryFontCreator.ShouldBeOfType<KernSmithFontCreator>();
            own.ShouldNotBeSameAs(GumServiceKernSmithExtensions.AutomaticCreator);
            own.Atlas.ShouldBeSameAs(atlas);
            TextRuntime text = new TextRuntime { FontSize = 29, Text = "Atlas" };
            own.AtlasPages.ShouldContain(text.Typeface!.Texture);
        }
        finally
        {
            Cleanup(service);
        }
    }

    [Fact]
    public void UseKernSmith_NullableBackendHoldingNull_KeepsTheAutomaticCreator()
    {
        using AddOnDeviceHost host = new AddOnDeviceHost();
        GumService service = new GumService();
        Reset(growth: false);
        try
        {
            service.Initialize(host.GraphicsDevice);
            KernSmith.RasterizerBackend? backend = null;

            service.UseKernSmith(backend).ShouldBeSameAs(service);

            CustomSetPropertyOnRenderable.InMemoryFontCreator.ShouldNotBeNull()
                .ShouldBeSameAs(GumServiceKernSmithExtensions.AutomaticCreator);
            TextRuntime.UseAutomaticFontGrowth.ShouldBeTrue();
        }
        finally
        {
            Cleanup(service);
        }
    }

    [Fact]
    public void UseKernSmith_WithABackend_ReplacesTheAutomaticCreatorWithOneOnThatBackend()
    {
        using AddOnDeviceHost host = new AddOnDeviceHost();
        GumService service = new GumService();
        Reset(growth: false);
        try
        {
            service.Initialize(host.GraphicsDevice);
            KernSmithFontCreator automatic = GumServiceKernSmithExtensions.AutomaticCreator.ShouldNotBeNull();
            automatic.Backend.ShouldNotBe(KernSmith.RasterizerBackend.StbTrueType);

            service.UseKernSmith(KernSmith.RasterizerBackend.StbTrueType);

            KernSmithFontCreator own = CustomSetPropertyOnRenderable.InMemoryFontCreator.ShouldBeOfType<KernSmithFontCreator>();
            own.ShouldNotBeSameAs(automatic);
            own.Backend.ShouldBe(KernSmith.RasterizerBackend.StbTrueType);
        }
        finally
        {
            Cleanup(service);
        }
    }

    // A bare call binds to the obsolete overload, which needs no graphics device; the backend overload would throw here.
    [Fact]
    public void ObsoleteUseKernSmith_DoesNothing()
    {
        using AddOnDeviceHost host = new AddOnDeviceHost();
        GumService service = new GumService();
        Reset(growth: false);
        try
        {
#pragma warning disable CS0618 // The obsolete call a game may still make.
            service.UseKernSmith().ShouldBeSameAs(service);
            CustomSetPropertyOnRenderable.InMemoryFontCreator.ShouldBeNull();

            service.Initialize(host.GraphicsDevice);
            IInMemoryFontCreator? installed = CustomSetPropertyOnRenderable.InMemoryFontCreator;
            service.UseKernSmith();
#pragma warning restore CS0618

            CustomSetPropertyOnRenderable.InMemoryFontCreator.ShouldBeSameAs(installed);
        }
        finally
        {
            Cleanup(service);
        }
    }

    [Fact]
    public void Register_AgainAfterTheModuleInitializer_AddsNoSecondHandler()
    {
        int before = AddOnHookOrderTests.HandlerCount(nameof(GumServiceKernSmithExtensions));

        GumServiceKernSmithExtensions.Register();
        GumServiceKernSmithExtensions.Register();

        before.ShouldBe(2); // GraphicsDeviceReady and Uninitializing
        AddOnHookOrderTests.HandlerCount(nameof(GumServiceKernSmithExtensions)).ShouldBe(before);
    }

    private static void Reset(bool growth)
    {
        CustomSetPropertyOnRenderable.InMemoryFontCreator = null;
        TextRuntime.UseAutomaticFontGrowth = growth;
    }

    private static void Cleanup(GumService service)
    {
        if (service.IsInitialized)
        {
            service.Uninitialize();
        }
        Reset(growth: false);
    }
}
