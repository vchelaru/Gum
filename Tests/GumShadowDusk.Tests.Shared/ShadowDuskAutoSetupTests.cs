using System;
using System.IO;
using System.Text;
using Gum;
using Gum.Wireframe;
using Shouldly;
using Xunit;

namespace GumShadowDusk.Tests;

/// <summary>
/// Referencing the ShadowDusk package sets it up with no call in game code (#9367). This test project imports
/// GumShadowDusk.AutoRegister.targets the way the package's buildTransitive targets do for a game, so its module
/// initializer has registered ShadowDusk before any test runs. Every test leaves the resolver it found.
/// </summary>
public class ShadowDuskAutoSetupTests
{
    private const string Glsl = "#version 330\nvoid main() { }\n";

    private int _previousCalls;
    private readonly object _previousResult = new object();

    [Fact]
    public void Initialize_NoSetupCall_InstallsShadowDusk_AheadOfTheGameResolver()
    {
        using ShadowDuskDeviceHost host = ShadowDuskDeviceHost.CreateOrSkip();
        Func<ShaderSource, object?> previous = CountingResolver();
        CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver = previous;
        GumService service = new GumService();
        try
        {
            service.Initialize(host.GraphicsDevice);

            GumServiceShadowDuskExtensions.InstalledResolver.ShouldNotBeNull();
            CustomSetPropertyOnRenderable.RenderTargetEffectAddOnResolver.ShouldBeSameAs(GumServiceShadowDuskExtensions.InstalledResolver);
            CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver.ShouldBeSameAs(previous);
            // A shader ShadowDusk does not read reaches the game's resolver.
            ResolveGlsl().ShouldBeSameAs(_previousResult);
            _previousCalls.ShouldBe(1);

            service.Uninitialize();

            CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver.ShouldBeSameAs(previous);
            CustomSetPropertyOnRenderable.RenderTargetEffectAddOnResolver.ShouldBeNull();
            GumServiceShadowDuskExtensions.InstalledResolver.ShouldBeNull();
        }
        finally
        {
            Cleanup(service);
        }
    }

    [Fact]
    public void UninitializeThenInitialize_SetsUpAgain_AndOnlyTheLastUninitializeRemovesIt()
    {
        using ShadowDuskDeviceHost host = ShadowDuskDeviceHost.CreateOrSkip();
        Func<ShaderSource, object?> previous = CountingResolver();
        CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver = previous;
        GumService first = new GumService();
        GumService second = new GumService();
        try
        {
            first.Initialize(host.GraphicsDevice);
            first.Uninitialize();
            first.Initialize(host.GraphicsDevice);
            Func<ShaderSource, Func<ShaderSource, object?>?, object?>? installed = GumServiceShadowDuskExtensions.InstalledResolver;
            installed.ShouldNotBeNull();
            CustomSetPropertyOnRenderable.RenderTargetEffectAddOnResolver.ShouldBeSameAs(installed);

            // A second live service shares the installed resolver.
            second.Initialize(host.GraphicsDevice);
            CustomSetPropertyOnRenderable.RenderTargetEffectAddOnResolver.ShouldBeSameAs(installed);

            first.Uninitialize();
            CustomSetPropertyOnRenderable.RenderTargetEffectAddOnResolver.ShouldBeSameAs(installed);

            second.Uninitialize();
            CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver.ShouldBeSameAs(previous);
            CustomSetPropertyOnRenderable.RenderTargetEffectAddOnResolver.ShouldBeNull();
        }
        finally
        {
            Cleanup(first);
            Cleanup(second);
        }
    }

    [Fact]
    public void ObsoleteUseShadowDusk_BeforeAndAfterInitialize_ChangesNothing()
    {
        using ShadowDuskDeviceHost host = ShadowDuskDeviceHost.CreateOrSkip();
        Func<ShaderSource, object?> previous = CountingResolver();
        CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver = previous;
        GumService service = new GumService();
        try
        {
#pragma warning disable CS0618 // The obsolete call a game may still make.
            service.UseShadowDusk().ShouldBeSameAs(service);
            service.UseShadowDusk();
            CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver.ShouldBeSameAs(previous);

            service.Initialize(host.GraphicsDevice);
            Func<ShaderSource, Func<ShaderSource, object?>?, object?>? installed = GumServiceShadowDuskExtensions.InstalledResolver;
            service.UseShadowDusk();
            service.UseShadowDusk();
#pragma warning restore CS0618

            installed.ShouldNotBeNull();
            CustomSetPropertyOnRenderable.RenderTargetEffectAddOnResolver.ShouldBeSameAs(installed);
            ResolveGlsl().ShouldBeSameAs(_previousResult);
            _previousCalls.ShouldBe(1);

            service.Uninitialize();
            CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver.ShouldBeSameAs(previous);
            CustomSetPropertyOnRenderable.RenderTargetEffectAddOnResolver.ShouldBeNull();
        }
        finally
        {
            Cleanup(service);
        }
    }

    [Fact]
    public void Register_AgainAfterTheModuleInitializer_TheLastUninitializeStillRemovesShadowDusk()
    {
        using ShadowDuskDeviceHost host = ShadowDuskDeviceHost.CreateOrSkip();
        Func<ShaderSource, object?> previous = CountingResolver();
        CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver = previous;
        GumService service = new GumService();
        try
        {
            GumServiceShadowDuskExtensions.Register();
            GumServiceShadowDuskExtensions.Register();

            service.Initialize(host.GraphicsDevice);
            service.Uninitialize();

            // Registered twice, ShadowDusk would install twice and the last Uninitialize could leave one behind.
            CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver.ShouldBeSameAs(previous);
            CustomSetPropertyOnRenderable.RenderTargetEffectAddOnResolver.ShouldBeNull();
        }
        finally
        {
            Cleanup(service);
        }
    }

    private Func<ShaderSource, object?> CountingResolver() => _ =>
    {
        _previousCalls++;
        return _previousResult;
    };

    private static object? ResolveGlsl()
    {
        ShaderSource source = new ShaderSource("shader.glsl", () => new MemoryStream(Encoding.UTF8.GetBytes(Glsl)));
        return CustomSetPropertyOnRenderable.ResolveRenderTargetEffect(source);
    }

    private static void Cleanup(GumService service)
    {
        if (service.IsInitialized)
        {
            service.Uninitialize();
        }
        CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver = null;
    }
}
