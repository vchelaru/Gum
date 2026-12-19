using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Gum;
using Gum.GueDeriving;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using ShadowDusk.Core;
using Shouldly;
using Xunit;
using Color = Microsoft.Xna.Framework.Color;

namespace GumShadowDusk.Tests;

/// <summary>
/// ShadowDusk on a real graphics device (#7053), set up by the package with no call (#9367): the compile target is read from the device, and a
/// .fx or .slang file resolved through it draws. One source file, compiled by the MonoGame WindowsDX, KNI
/// WindowsDX and KNI DesktopGL test projects. The DirectX projects create a device on a window that is never
/// shown, so nothing takes focus.
/// </summary>
public class ShadowDuskDeviceTests
{
#if WINDOWSDX
    private const PlatformTarget ExpectedTarget = PlatformTarget.DirectX;
#else
    private const PlatformTarget ExpectedTarget = PlatformTarget.OpenGL;
#endif

    private const int CaptureSize = ShadowDuskDeviceHost.Size;

    private const string GrayscaleSlang = @"
Texture2D SpriteTexture;
SamplerState SpriteTextureSampler;

struct VertexShaderOutput
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
    float2 TextureCoordinates : TEXCOORD0;
};

[shader(""fragment"")]
float4 MainPS(VertexShaderOutput input) : COLOR0
{
    float4 color = SpriteTexture.Sample(SpriteTextureSampler, input.TextureCoordinates) * input.Color;
    float gray = dot(color.rgb, float3(0.299, 0.587, 0.114));
    return float4(gray, gray, gray, color.a);
}
";

    private const string GrayscaleSksl = "uniform shader SpriteTexture; half4 main(float2 coord) { half4 c = SpriteTexture.eval(coord); half g = dot(c.rgb, half3(0.299, 0.587, 0.114)); return half4(g, g, g, c.a); }";

    // The standard MonoGame header, so one .fx compiles for both OpenGL and DirectX (DirectX refuses ps_3_0).
    private const string GrayscaleFx = @"
#if OPENGL
    #define PS_SHADERMODEL ps_3_0
#else
    #define PS_SHADERMODEL ps_4_0_level_9_1
#endif

Texture2D SpriteTexture;

sampler2D SpriteTextureSampler = sampler_state
{
    Texture = <SpriteTexture>;
};

struct VertexShaderOutput
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
    float2 TextureCoordinates : TEXCOORD0;
};

float4 MainPS(VertexShaderOutput input) : COLOR0
{
    float4 color = tex2D(SpriteTextureSampler, input.TextureCoordinates) * input.Color;
    float gray = dot(color.rgb, float3(0.299, 0.587, 0.114));
    return float4(gray, gray, gray, color.a);
}

technique SpriteDrawing
{
    pass P0
    {
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
};
";

    [Fact]
    public void Detect_RealDevice_ReportsItsBackend()
    {
        using ShadowDuskDeviceHost host = ShadowDuskDeviceHost.CreateOrSkip();

        ShadowDuskTargetDetector.Detect(host.GraphicsDevice).ShouldBe(ExpectedTarget);
    }

    // No setup call: the test project imports GumShadowDusk.AutoRegister.targets, as the package does for a game.
    // The obsolete UseShadowDusk() call a game may still make changes nothing.
    [Theory]
    [InlineData(".fx", GrayscaleFx, false)]
    [InlineData(".slang", GrayscaleSlang, false)]
    [InlineData(".sksl", GrayscaleSksl, false)]
    [InlineData(".fx", GrayscaleFx, true)]
    public void SourceShaderFile_GraysThePixels(string extension, string source, bool callObsoleteUseShadowDusk)
    {
        using ShadowDuskDeviceHost host = ShadowDuskDeviceHost.CreateOrSkip();
        GumService service = new GumService();
        string shaderPath = Path.Combine(Path.GetTempPath(), "GumShadowDuskDevice_" + Guid.NewGuid().ToString("N") + extension);
        File.WriteAllText(shaderPath, source);
        try
        {
            service.Initialize(host.GraphicsDevice);
            if (callObsoleteUseShadowDusk)
            {
                GumServiceShadowDuskExtensions.UseShadowDusk(service);
            }

            ContainerRuntime container = new();
            container.Width = 64;
            container.Height = 64;
            container.IsRenderTarget = true;
#pragma warning disable CS0618
            ColoredRectangleRuntime red = new();
#pragma warning restore CS0618
            red.Width = 64;
            red.Height = 64;
            red.Color = Color.Red;
            container.AddChild(red);
            container.AddToManagers(service.SystemManagers, null);
            container.UpdateLayout();

            container.SourceShaderFile = shaderPath;
            container.RenderTargetEffect.ShouldNotBeNull();

            Color pixel = RenderAndSample(host.GraphicsDevice, service);

            Math.Abs(pixel.R - pixel.G).ShouldBeLessThan(25);
            Math.Abs(pixel.R - pixel.B).ShouldBeLessThan(25);
            // Gray, not the black an unbound shader would draw.
            pixel.R.ShouldBeGreaterThan((byte)40);
        }
        finally
        {
            File.Delete(shaderPath);
            if (service.IsInitialized)
            {
                service.Uninitialize();
            }
        }
    }

    // A game's own resolver, assigned before or after Initialize, neither replaces ShadowDusk nor is replaced by it (#9381).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GameResolver_AssignedBeforeOrAfterInitialize_FxGrays_TheGameResolverLoadsItsOwnFile_AndStaysAfterUninitialize(bool assignAfterInitialize)
    {
        using ShadowDuskDeviceHost host = ShadowDuskDeviceHost.CreateOrSkip();
        GumService service = new GumService();
        string fxPath = WriteGrayscaleFx();
        string glslPath = Path.Combine(Path.GetTempPath(), "GumShadowDuskGame_" + Guid.NewGuid().ToString("N") + ".glsl");
        File.WriteAllText(glslPath, "#version 330\nvoid main() { }\n");
        object gameEffect = new object();
        Func<ShaderSource, object?> gameResolver = source => source.Name.EndsWith(".glsl") ? gameEffect : null;
        try
        {
            if (!assignAfterInitialize)
            {
                Gum.Wireframe.CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver = gameResolver;
            }
            service.Initialize(host.GraphicsDevice);
            if (assignAfterInitialize)
            {
                Gum.Wireframe.CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver = gameResolver;
            }

            ContainerRuntime shaded = CreateRedContainer(service);
            shaded.SourceShaderFile = fxPath;
            ShouldBeGray(RenderAndSample(host.GraphicsDevice, service));

            ContainerRuntime gameShaded = CreateRedContainer();
            gameShaded.SourceShaderFile = glslPath;
            (gameShaded.RenderableComponent as RenderingLibrary.Graphics.IRenderTargetRenderable)!.RenderTargetEffect.ShouldBeSameAs(gameEffect);

            service.Uninitialize();
            Gum.Wireframe.CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver.ShouldBeSameAs(gameResolver);
        }
        finally
        {
            File.Delete(fxPath);
            File.Delete(glslPath);
            if (service.IsInitialized)
            {
                service.Uninitialize();
            }
            Gum.Wireframe.CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver = null;
        }
    }

    // In the browser the compiler loads its WASM modules asynchronously (#9370). A desktop compiler whose
    // initialization the test finishes by hand stands in for it.
    [Fact]
    public void InTheBrowser_AShaderLoadedBeforeTheCompilerIsReady_DrawsUnshadedThenGray()
    {
        using ShadowDuskDeviceHost host = ShadowDuskDeviceHost.CreateOrSkip();
        GumService service = new GumService();
        string shaderPath = Path.Combine(Path.GetTempPath(), "GumShadowDuskBrowser_" + Guid.NewGuid().ToString("N") + ".fx");
        File.WriteAllText(shaderPath, GrayscaleFx);
        DelayedCompiler compiler = new DelayedCompiler();
        ShadowDuskEffectLoader.IsBrowser = () => true;
        BrowserShaderCompilation.CompilerOverride = compiler;
        BrowserShaderCompilation.Reset();
        try
        {
            service.Initialize(host.GraphicsDevice);
            ContainerRuntime container = CreateRedContainer(service);

            container.SourceShaderFile = shaderPath;
            Color before = RenderAndSample(host.GraphicsDevice, service);
            object? standIn = container.RenderTargetEffect;
            compiler.FinishInitialization();
            // Off a thread-pool thread (the DirectX projects) the continuation is queued rather than run inline.
            SpinWait.SpinUntil(() => !ReferenceEquals(container.RenderTargetEffect, standIn), TimeSpan.FromSeconds(10));
            Color after = RenderAndSample(host.GraphicsDevice, service);

            before.R.ShouldBeGreaterThan((byte)200);
            before.G.ShouldBeLessThan((byte)50);
            Math.Abs(after.R - after.G).ShouldBeLessThan(25);
            Math.Abs(after.R - after.B).ShouldBeLessThan(25);
            after.R.ShouldBeGreaterThan((byte)40);
        }
        finally
        {
            ShadowDuskEffectLoader.IsBrowser = OperatingSystem.IsBrowser;
            BrowserShaderCompilation.CompilerOverride = null;
            BrowserShaderCompilation.Reset();
            Gum.Wireframe.CustomSetPropertyOnRenderable.RenderTargetEffectResolver = null;
            File.Delete(shaderPath);
            if (service.IsInitialized)
            {
                service.Uninitialize();
            }
        }
    }

    // The compiled effect reaches every container that drew with the stand-in, wherever it is when the compiler
    // becomes ready: here, not yet added to any layer.
    [Fact]
    public void InTheBrowser_AContainerAddedToTheLayersAfterTheCompilerIsReady_DrawsGray()
    {
        using ShadowDuskDeviceHost host = ShadowDuskDeviceHost.CreateOrSkip();
        GumService service = new GumService();
        string shaderPath = WriteGrayscaleFx();
        DelayedCompiler compiler = BeginBrowserCompile();
        try
        {
            service.Initialize(host.GraphicsDevice);
            ContainerRuntime container = CreateRedContainer();
            container.SourceShaderFile = shaderPath;
            object? standIn = container.RenderTargetEffect;

            compiler.FinishInitialization();
            SpinWait.SpinUntil(() => !ReferenceEquals(container.RenderTargetEffect, standIn), TimeSpan.FromSeconds(5));
            container.AddToManagers(service.SystemManagers, null);
            container.UpdateLayout();
            Color after = RenderAndSample(host.GraphicsDevice, service);

            ShouldBeGray(after);
        }
        finally
        {
            EndBrowserCompile(shaderPath);
            if (service.IsInitialized)
            {
                service.Uninitialize();
            }
        }
    }

    // Here, in the layers of a SystemManagers other than SystemManagers.Default.
    [Fact]
    public void InTheBrowser_AContainerInAnotherSystemManagers_DrawsGrayOnceTheCompilerIsReady()
    {
        using ShadowDuskDeviceHost host = ShadowDuskDeviceHost.CreateOrSkip();
        GumService service = new GumService();
        string shaderPath = WriteGrayscaleFx();
        DelayedCompiler compiler = BeginBrowserCompile();
        try
        {
            service.Initialize(host.GraphicsDevice);
            SystemManagers other = new SystemManagers();
            other.Initialize(host.GraphicsDevice);
            ContainerRuntime container = CreateRedContainer();
            container.AddToManagers(other, null);
            container.UpdateLayout();
            container.SourceShaderFile = shaderPath;
            object? standIn = container.RenderTargetEffect;

            compiler.FinishInitialization();
            SpinWait.SpinUntil(() => !ReferenceEquals(container.RenderTargetEffect, standIn), TimeSpan.FromSeconds(5));
            Color after = RenderAndSample(host.GraphicsDevice, other);

            ShouldBeGray(after);
        }
        finally
        {
            EndBrowserCompile(shaderPath);
            if (service.IsInitialized)
            {
                service.Uninitialize();
            }
        }
    }

    private static void ShouldBeGray(Color color)
    {
        Math.Abs(color.R - color.G).ShouldBeLessThan(25);
        Math.Abs(color.R - color.B).ShouldBeLessThan(25);
        color.R.ShouldBeGreaterThan((byte)40);
    }

    private static string WriteGrayscaleFx()
    {
        string shaderPath = Path.Combine(Path.GetTempPath(), "GumShadowDuskBrowser_" + Guid.NewGuid().ToString("N") + ".fx");
        File.WriteAllText(shaderPath, GrayscaleFx);
        return shaderPath;
    }

    private static DelayedCompiler BeginBrowserCompile()
    {
        DelayedCompiler compiler = new DelayedCompiler();
        ShadowDuskEffectLoader.IsBrowser = () => true;
        BrowserShaderCompilation.CompilerOverride = compiler;
        BrowserShaderCompilation.Reset();
        return compiler;
    }

    private static void EndBrowserCompile(string shaderPath)
    {
        ShadowDuskEffectLoader.IsBrowser = OperatingSystem.IsBrowser;
        BrowserShaderCompilation.CompilerOverride = null;
        BrowserShaderCompilation.Reset();
        Gum.Wireframe.CustomSetPropertyOnRenderable.RenderTargetEffectResolver = null;
        File.Delete(shaderPath);
    }

    private static ContainerRuntime CreateRedContainer(GumService service)
    {
        ContainerRuntime container = CreateRedContainer();
        container.AddToManagers(service.SystemManagers, null);
        container.UpdateLayout();
        return container;
    }

    private static ContainerRuntime CreateRedContainer()
    {
        ContainerRuntime container = new();
        container.Width = 64;
        container.Height = 64;
        container.IsRenderTarget = true;
#pragma warning disable CS0618
        ColoredRectangleRuntime red = new();
#pragma warning restore CS0618
        red.Width = 64;
        red.Height = 64;
        red.Color = Color.Red;
        container.AddChild(red);
        return container;
    }

    /// <summary>The desktop compiler, ready only once the test says so.</summary>
    private sealed class DelayedCompiler : IShaderCompiler
    {
        private readonly ShadowDusk.Compiler.EffectCompiler _inner = new ShadowDusk.Compiler.EffectCompiler();
        private readonly TaskCompletionSource<bool> _initialized = new TaskCompletionSource<bool>();

        public void FinishInitialization() => _initialized.SetResult(true);

        public Task InitializeAsync(CancellationToken cancellationToken = default) => _initialized.Task;

        public Result<CompiledShader, ShaderError[]> Compile(string hlslSource, CompilerOptions options, CancellationToken cancellationToken = default) =>
            _inner.Compile(hlslSource, options, cancellationToken);

        public Task<Result<CompiledShader, ShaderError[]>> CompileAsync(string hlslSource, CompilerOptions options, CancellationToken cancellationToken = default) =>
            _inner.CompileAsync(hlslSource, options, cancellationToken);
    }

    // KNI 4.3 prints this when it loads an effect container older than its own, which is what ShadowDusk writes
    // for OpenGL unless the KNIFX version KNI loads is asked for (#8137).
    [Theory]
    [InlineData(".fx", GrayscaleFx)]
    [InlineData(".slang", GrayscaleSlang)]
    [InlineData(".sksl", GrayscaleSksl)]
    public void SourceShaderFile_PrintsNoOlderVersionWarning(string extension, string source)
    {
        // ShadowDusk has no KNIFX profile for DirectX, so KNI WindowsDX keeps printing it.
        Assert.SkipWhen(
            ExpectedTarget == PlatformTarget.DirectX && typeof(GraphicsDevice).Assembly.GetName().Name == "Xna.Framework.Graphics",
            "No KNIFX profile exists for DirectX.");
        using ShadowDuskDeviceHost host = ShadowDuskDeviceHost.CreateOrSkip();
        GumService service = new GumService();
        string shaderPath = Path.Combine(Path.GetTempPath(), "GumShadowDuskWarn_" + Guid.NewGuid().ToString("N") + extension);
        File.WriteAllText(shaderPath, source);
        TextWriter originalOut = Console.Out;
        TextWriter originalError = Console.Error;
        StringWriter captured = new StringWriter();
        System.Diagnostics.TextWriterTraceListener listener = new System.Diagnostics.TextWriterTraceListener(captured);
        try
        {
            service.Initialize(host.GraphicsDevice);

            ContainerRuntime container = new();
            container.IsRenderTarget = true;
            container.AddToManagers(service.SystemManagers, null);

            Console.SetOut(captured);
            Console.SetError(captured);
            System.Diagnostics.Trace.Listeners.Add(listener);
            container.SourceShaderFile = shaderPath;
            container.RenderTargetEffect.ShouldNotBeNull();
        }
        finally
        {
            System.Diagnostics.Trace.Listeners.Remove(listener);
            Console.SetOut(originalOut);
            Console.SetError(originalError);
            File.Delete(shaderPath);
            if (service.IsInitialized)
            {
                service.Uninitialize();
            }
        }

        listener.Flush();
        captured.ToString().ShouldNotContain("older version");
    }

    private static Color RenderAndSample(GraphicsDevice graphicsDevice, GumService service) =>
        RenderAndSample(graphicsDevice, service.SystemManagers);

    private static Color RenderAndSample(GraphicsDevice graphicsDevice, SystemManagers managers)
    {
        using RenderTarget2D capture = new(graphicsDevice, CaptureSize, CaptureSize, false, SurfaceFormat.Color,
            DepthFormat.None, 0, RenderTargetUsage.PreserveContents);

        // The first draw does one-time render-target setup, so draw twice.
        for (int i = 0; i < 2; i++)
        {
            graphicsDevice.SetRenderTarget(capture);
            graphicsDevice.Clear(Color.Black);
            managers.Renderer.Draw(managers);
        }
        graphicsDevice.SetRenderTarget(null);

        Color[] data = new Color[CaptureSize * CaptureSize];
        capture.GetData(data);
        return data[(20 * CaptureSize) + 20];
    }
}
