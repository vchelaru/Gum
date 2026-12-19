using System;
using System.IO;
using System.Linq;
using System.Text;
using Gum;
using Gum.Forms;
using RaylibGum.Renderables;
using RenderingLibrary;
using Shouldly;

namespace RaylibGum.Tests.Rendering;

/// <summary>
/// Gum.raylib.ShadowDusk sets itself up with no call in game code (#9366): the raylib GumService raises the package hooks.
/// This project imports no package targets, so each test registers the package the way its module initializer does and
/// unregisters it after.
/// </summary>
public class ShadowDuskAutoSetupTests
{
    private const string Glsl = "#version 330\nvoid main() { }\n";

    private int _previousCalls;
    private readonly object _previousResult = new object();

    [Fact]
    public void Initialize_AfterRegister_InstallsAheadOfTheGameResolver_TheLastUninitializeRemovesIt_AndInitializeSetsUpAgain()
    {
        Func<ShaderSource, object?> previous = CountingResolver();
        Run(previous, () =>
        {
            Gum.GumService.Default.Initialize(DefaultVisualsVersion.V3);

            GumServiceShadowDuskExtensions.InstalledResolver.ShouldNotBeNull();
            CustomSetPropertyOnRenderable.RenderTargetEffectAddOnResolver.ShouldBeSameAs(GumServiceShadowDuskExtensions.InstalledResolver);
            // A shader ShadowDusk does not read reaches the game's resolver.
            ResolveGlsl().ShouldBeSameAs(_previousResult);
            _previousCalls.ShouldBe(1);

            Gum.GumService.Default.Uninitialize();
            CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver.ShouldBeSameAs(previous);
            CustomSetPropertyOnRenderable.RenderTargetEffectAddOnResolver.ShouldBeNull();
            GumServiceShadowDuskExtensions.InstalledResolver.ShouldBeNull();

            Gum.GumService.Default.Initialize(DefaultVisualsVersion.V3);
            GumServiceShadowDuskExtensions.InstalledResolver.ShouldNotBeNull();
            CustomSetPropertyOnRenderable.RenderTargetEffectAddOnResolver.ShouldBeSameAs(GumServiceShadowDuskExtensions.InstalledResolver);
        });
    }

    [Fact]
    public void ObsoleteUseShadowDusk_BeforeAndAfterInitialize_ChangesNothing()
    {
        Func<ShaderSource, object?> previous = CountingResolver();
        Run(previous, () =>
        {
#pragma warning disable CS0618 // The obsolete call a game may still make.
            Gum.GumService.Default.UseShadowDusk().ShouldBeSameAs(Gum.GumService.Default);
            CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver.ShouldBeSameAs(previous);

            Gum.GumService.Default.Initialize(DefaultVisualsVersion.V3);
            Func<ShaderSource, Func<ShaderSource, object?>?, object?>? installed = GumServiceShadowDuskExtensions.InstalledResolver;
            Gum.GumService.Default.UseShadowDusk();
#pragma warning restore CS0618

            installed.ShouldNotBeNull();
            CustomSetPropertyOnRenderable.RenderTargetEffectAddOnResolver.ShouldBeSameAs(installed);
            ResolveGlsl().ShouldBeSameAs(_previousResult);
            _previousCalls.ShouldBe(1);
        });
    }

    [Fact]
    public void Register_Twice_AddsEachHandlerOnce()
    {
        Run(CountingResolver(), () =>
        {
            GumServiceShadowDuskExtensions.Register();

            // One GraphicsDeviceReady and one Uninitializing handler.
            GumServiceEvents.DescribeHandlers().Count(line => line.Contains(".GumServiceShadowDuskExtensions.")).ShouldBe(2);
        });
    }

    [Fact]
    public void Initialize_AfterRegister_FxSourceShaderFile_GraysTheCompositedPixels()
    {
        string shaderPath = RenderTargetShaderTests.WriteTempShader(RenderTargetShaderTests.GrayscaleFx, ".fx");
        try
        {
            Run(previous: null, () =>
            {
                Gum.GumService.Default.Initialize(DefaultVisualsVersion.V3);

                RenderTargetShaderTests.AssertCenterIsGray(shaderPath);
            });
        }
        finally
        {
            File.Delete(shaderPath);
        }
    }

    // A game's own resolver, assigned before or after Initialize, neither replaces ShadowDusk nor is replaced by it (#9381).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GameResolver_AssignedBeforeOrAfterInitialize_FxGrays_TheGameResolverLoadsItsOwnFile_AndStaysAfterUninitialize(bool assignAfterInitialize)
    {
        string fxPath = RenderTargetShaderTests.WriteTempShader(RenderTargetShaderTests.GrayscaleFx, ".fx");
        string glslPath = RenderTargetShaderTests.WriteTempShader(RenderTargetShaderTests.GrayscaleFragmentShader, ".fs");
        Func<ShaderSource, object?> gameResolver = source =>
            source.Name.EndsWith(".fs") ? Raylib_cs.Raylib.LoadShader(null, source.Name) : null;
        try
        {
            Run(assignAfterInitialize ? null : gameResolver, () =>
            {
                Gum.GumService.Default.Initialize(DefaultVisualsVersion.V3);
                if (assignAfterInitialize)
                {
                    CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver = gameResolver;
                }

                RenderTargetShaderTests.AssertCenterIsGray(fxPath);
                RenderTargetShaderTests.AssertCenterIsGray(glslPath);

                Gum.GumService.Default.Uninitialize();
                CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver.ShouldBeSameAs(gameResolver);
            });
        }
        finally
        {
            File.Delete(fxPath);
            File.Delete(glslPath);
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

    private static void Run(Func<ShaderSource, object?>? previous, Action test)
    {
        Gum.GumService.Default.Uninitialize();
        CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver = previous;
        GumServiceShadowDuskExtensions.Register();
        try
        {
            test();
        }
        finally
        {
            Gum.GumService.Default.Uninitialize();
            GumServiceShadowDuskExtensions.UnregisterForTests();
            CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver = null;
            TestAssemblyInitialize.ApplyDefaultTestState();
        }
    }
}
