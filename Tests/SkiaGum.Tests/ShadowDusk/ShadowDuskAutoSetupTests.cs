using System;
using System.IO;
using System.Linq;
using System.Text;
using Gum;
using Gum.GueDeriving;
using RenderingLibrary;
using Shouldly;
using SkiaGum.Content;
using SkiaSharp;

namespace SkiaGum.Tests.ShadowDusk;

/// <summary>
/// Gum.SkiaSharp.ShadowDusk sets itself up with no call in game code (#9366): the Skia GumService raises Initializing and
/// Uninitializing. This project imports no package targets, so each test registers the package the way its module
/// initializer does and unregisters it after.
/// </summary>
public class ShadowDuskAutoSetupTests : BaseTestClass
{
    private const string GlslText = "#version 330\nin vec2 fragTexCoord;\nout vec4 finalColor;\nvoid main() { finalColor = vec4(1.0); }\n";

    private const string GrayscaleFx = @"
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
        PixelShader = compile ps_3_0 MainPS();
    }
};
";

    private const string GrayscaleSksl = @"
uniform shader SpriteTexture;
half4 main(float2 coord) {
    half4 texel = SpriteTexture.eval(coord);
    half gray = dot(texel.rgb, half3(0.299, 0.587, 0.114));
    return half4(gray, gray, gray, texel.a);
}
";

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

    private readonly SKSurface _surface = SKSurface.Create(new SKImageInfo(64, 64));
    private int _previousCalls;

    public ShadowDuskAutoSetupTests()
    {
        GumService.Default.Uninitialize();
        Gum.Wireframe.GraphicalUiElement.SetPropertyOnRenderable = CustomSetPropertyOnRenderable.SetPropertyOnRenderable;
        GumServiceShadowDuskExtensions.Register();
    }

    public override void Dispose()
    {
        GumService.Default.Uninitialize();
        GumServiceShadowDuskExtensions.UnregisterForTests();
        CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver = SkSlRuntimeEffectLoader.Load;
        _surface.Dispose();
        base.Dispose();
    }

    [Fact]
    public void Initialize_AfterRegister_InstallsAheadOfTheGameResolver_UninitializeRemovesIt_AndInitializeSetsUpAgain()
    {
        SKRuntimeEffect previousResult = SKRuntimeEffect.CreateShader(GrayscaleSksl, out _)!;
        Func<ShaderSource, SKRuntimeEffect?> previous = _ =>
        {
            _previousCalls++;
            return previousResult;
        };
        CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver = previous;

        GumService.Default.Initialize(_surface.Canvas, 64, 64);

        GumServiceShadowDuskExtensions.InstalledResolver.ShouldNotBeNull();
        CustomSetPropertyOnRenderable.RenderTargetEffectAddOnResolver.ShouldBeSameAs(GumServiceShadowDuskExtensions.InstalledResolver);
        // A shader ShadowDusk does not read reaches the game's resolver.
        ResolveGlsl().ShouldBeSameAs(previousResult);
        _previousCalls.ShouldBe(1);

        // A second Initialize with no Uninitialize between keeps the installed resolver.
        Func<ShaderSource, Func<ShaderSource, SKRuntimeEffect?>?, SKRuntimeEffect?>? installed = GumServiceShadowDuskExtensions.InstalledResolver;
        GumService.Default.Initialize(_surface.Canvas, 64, 64);
        CustomSetPropertyOnRenderable.RenderTargetEffectAddOnResolver.ShouldBeSameAs(installed);

        GumService.Default.Uninitialize();
        CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver.ShouldBeSameAs(previous);
        CustomSetPropertyOnRenderable.RenderTargetEffectAddOnResolver.ShouldBeNull();
        GumServiceShadowDuskExtensions.InstalledResolver.ShouldBeNull();

        GumService.Default.Initialize(_surface.Canvas, 64, 64);
        GumServiceShadowDuskExtensions.InstalledResolver.ShouldNotBeNull();
        CustomSetPropertyOnRenderable.RenderTargetEffectAddOnResolver.ShouldBeSameAs(GumServiceShadowDuskExtensions.InstalledResolver);
    }

    [Fact]
    public void ObsoleteUseShadowDusk_BeforeAndAfterInitialize_ChangesNothing()
    {
        Func<ShaderSource, SKRuntimeEffect?> previous = _ => null;
        CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver = previous;

#pragma warning disable CS0618 // The obsolete call a game may still make.
        GumService.Default.UseShadowDusk().ShouldBeSameAs(GumService.Default);
        CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver.ShouldBeSameAs(previous);

        GumService.Default.Initialize(_surface.Canvas, 64, 64);
        Func<ShaderSource, Func<ShaderSource, SKRuntimeEffect?>?, SKRuntimeEffect?>? installed = GumServiceShadowDuskExtensions.InstalledResolver;
        GumService.Default.UseShadowDusk();
#pragma warning restore CS0618

        installed.ShouldNotBeNull();
        CustomSetPropertyOnRenderable.RenderTargetEffectAddOnResolver.ShouldBeSameAs(installed);
    }

    [Fact]
    public void Register_Twice_AddsEachHandlerOnce()
    {
        GumServiceShadowDuskExtensions.Register();

        // One Initializing and one Uninitializing handler.
        GumServiceEvents.DescribeHandlers().Count(line => line.Contains(".GumServiceShadowDuskExtensions.")).ShouldBe(2);
    }

    // ShadowDusk installs first on the Initialize side and uninstalls last, as on MonoGame.
    [Fact]
    public void Register_WithExpressions_RunsShadowDuskFirstOnInitialize()
    {
        GumServiceExpressionsExtensions.Register();
        try
        {
            GumServiceEvents.DescribeHandlers().Where(line => line.Contains("Extensions.")).ShouldBe(new[]
            {
                "Initializing: Gum.GumServiceShadowDuskExtensions.OnInitializing",
                "Initializing: Gum.GumServiceExpressionsExtensions.OnInitializing",
                "Uninitializing: Gum.GumServiceShadowDuskExtensions.OnUninitializing",
            });
        }
        finally
        {
            GumServiceExpressionsExtensions.UnregisterForTests();
        }
    }

    [Fact]
    public void Uninitialize_RaisesUninitializingOnlyForAnInitializedService()
    {
        int raised = 0;
        Action<IGumService, bool> handler = (_, isLastService) =>
        {
            isLastService.ShouldBeTrue();
            raised++;
        };
        GumServiceEvents.AddUninitializing(0, handler);
        try
        {
            GumService.Default.Uninitialize();
            raised.ShouldBe(0);

            GumService.Default.Initialize(_surface.Canvas, 64, 64);
            GumService.Default.Uninitialize();
            raised.ShouldBe(1);
        }
        finally
        {
            GumServiceEvents.Remove(handler);
        }
    }

    // The auto-registered resolver reads .fx itself and chains to SkiaGum's own SkSL loader for .sksl.
    [Theory]
    [InlineData(".fx", GrayscaleFx)]
    [InlineData(".sksl", GrayscaleSksl)]
    public void Initialize_AfterRegister_SourceShaderFile_GraysTheRedContainer(string extension, string source)
    {
        string path = Path.Combine(Path.GetTempPath(), "GumShadowDuskAuto_" + Guid.NewGuid().ToString("N") + extension);
        File.WriteAllText(path, source);
        try
        {
            // SkiaGum's default resolver, the one a game starts with.
            CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver = SkSlRuntimeEffectLoader.Load;
            GumService.Default.Initialize(_surface.Canvas, 64, 64);
            ContainerRuntime renderTarget = new() { X = 4, Y = 4, Width = 40, Height = 40, IsRenderTarget = true };
            renderTarget.Children.Add(new RectangleRuntime { Width = 30, Height = 30, IsFilled = true, FillColor = SKColors.Red });
            GumService.Default.Root.Children.Add(renderTarget);

            renderTarget.SourceShaderFile = path;
            GumService.Default.Draw();

            using SKImage image = _surface.Snapshot();
            using SKBitmap bitmap = SKBitmap.FromImage(image);
            SKColor center = bitmap.GetPixel(19, 19);
            Math.Abs(center.Red - center.Green).ShouldBeLessThan(20);
            Math.Abs(center.Red - center.Blue).ShouldBeLessThan(20);
            // Gray, not the black an unbound shader would draw.
            center.Red.ShouldBeGreaterThan((byte)40);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // A game's own resolver, assigned before or after Initialize, neither replaces ShadowDusk nor is replaced by it (#9381).
    // Here it wraps SkiaGum's SkSL loader, so .sksl still loads through the game's resolver.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GameResolver_AssignedBeforeOrAfterInitialize_FxGrays_TheGameResolverLoadsItsOwnFile_AndStaysAfterUninitialize(bool assignAfterInitialize)
    {
        string fxPath = Path.Combine(Path.GetTempPath(), "GumShadowDuskGame_" + Guid.NewGuid().ToString("N") + ".fx");
        string skslPath = Path.Combine(Path.GetTempPath(), "GumShadowDuskGame_" + Guid.NewGuid().ToString("N") + ".sksl");
        File.WriteAllText(fxPath, GrayscaleFx);
        File.WriteAllText(skslPath, GrayscaleSksl);
        Func<ShaderSource, SKRuntimeEffect?> gameResolver = source =>
        {
            _previousCalls++;
            return SkSlRuntimeEffectLoader.Load(source);
        };
        try
        {
            if (!assignAfterInitialize)
            {
                CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver = gameResolver;
            }
            GumService.Default.Initialize(_surface.Canvas, 64, 64);
            if (assignAfterInitialize)
            {
                CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver = gameResolver;
            }

            AssertSourceShaderFileGrays(fxPath);
            _previousCalls.ShouldBe(0);
            AssertSourceShaderFileGrays(skslPath);
            _previousCalls.ShouldBe(1);

            GumService.Default.Uninitialize();
            CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver.ShouldBeSameAs(gameResolver);
        }
        finally
        {
            File.Delete(fxPath);
            File.Delete(skslPath);
        }
    }

    private void AssertSourceShaderFileGrays(string path)
    {
        ContainerRuntime renderTarget = new() { X = 4, Y = 4, Width = 40, Height = 40, IsRenderTarget = true };
        renderTarget.Children.Add(new RectangleRuntime { Width = 30, Height = 30, IsFilled = true, FillColor = SKColors.Red });
        GumService.Default.Root.Children.Clear();
        GumService.Default.Root.Children.Add(renderTarget);

        renderTarget.SourceShaderFile = path;
        GumService.Default.Draw();

        using SKImage image = _surface.Snapshot();
        using SKBitmap bitmap = SKBitmap.FromImage(image);
        SKColor center = bitmap.GetPixel(19, 19);
        Math.Abs(center.Red - center.Green).ShouldBeLessThan(20);
        Math.Abs(center.Red - center.Blue).ShouldBeLessThan(20);
        // Gray, not the black an unbound shader would draw.
        center.Red.ShouldBeGreaterThan((byte)40);
    }

    // A loaded .gumx points RelativeDirectory at the project folder, while a shader can sit loose outside it.
    // SkiaGum falls back to the path relative to the working directory (#4001); the auto-installed resolver opens
    // the file itself, so it must be handed that path, not the one under RelativeDirectory.
    [Theory]
    [InlineData(".slang", GrayscaleSlang)]
    [InlineData(".sksl", GrayscaleSksl)]
    public void SourceShaderFile_RelativeToWorkingDirectory_WithRelativeDirectoryElsewhere_GraysTheRedContainer(string extension, string source)
    {
        string workingDirectory = Directory.GetCurrentDirectory();
        string shaderSubfolder = "ShadowDuskAutoFallback_" + Guid.NewGuid().ToString("N");
        string shaderAbsolutePath = Path.Combine(workingDirectory, shaderSubfolder, "Grayscale" + extension);
        Directory.CreateDirectory(Path.GetDirectoryName(shaderAbsolutePath)!);
        File.WriteAllText(shaderAbsolutePath, source);
        try
        {
            CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver = SkSlRuntimeEffectLoader.Load;
            GumService.Default.Initialize(_surface.Canvas, 64, 64);
            ToolsUtilities.FileManager.RelativeDirectory =
                Path.Combine(workingDirectory, "Project_" + Guid.NewGuid().ToString("N"), "GumProject") + Path.DirectorySeparatorChar;
            ContainerRuntime renderTarget = new() { X = 4, Y = 4, Width = 40, Height = 40, IsRenderTarget = true };
            renderTarget.Children.Add(new RectangleRuntime { Width = 30, Height = 30, IsFilled = true, FillColor = SKColors.Red });
            GumService.Default.Root.Children.Add(renderTarget);

            renderTarget.SourceShaderFile = shaderSubfolder + "/Grayscale" + extension;
            GumService.Default.Draw();

            using SKImage image = _surface.Snapshot();
            using SKBitmap bitmap = SKBitmap.FromImage(image);
            SKColor center = bitmap.GetPixel(19, 19);
            Math.Abs(center.Red - center.Green).ShouldBeLessThan(20);
            Math.Abs(center.Red - center.Blue).ShouldBeLessThan(20);
            center.Red.ShouldBeGreaterThan((byte)40);
        }
        finally
        {
            File.Delete(shaderAbsolutePath);
            Directory.Delete(Path.GetDirectoryName(shaderAbsolutePath)!);
        }
    }

    // #9384: a game launched from a shortcut or an IDE runs with another working directory, so a shader shipped next
    // to the executable must be found through the executable's folder, not the working directory.
    [Theory]
    [InlineData(".slang", GrayscaleSlang)]
    [InlineData(".sksl", GrayscaleSksl)]
    public void SourceShaderFile_NextToExecutable_WithWorkingDirectoryAndRelativeDirectoryElsewhere_GraysTheRedContainer(string extension, string source)
    {
        string shaderSubfolder = "ShadowDuskExeFolder_" + Guid.NewGuid().ToString("N");
        string shaderAbsolutePath = Path.Combine(AppContext.BaseDirectory, shaderSubfolder, "Grayscale" + extension);
        string otherWorkingDirectory = Path.Combine(Path.GetTempPath(), "ShadowDuskWorkingDir_" + Guid.NewGuid().ToString("N"));
        string previousWorkingDirectory = Directory.GetCurrentDirectory();
        Directory.CreateDirectory(Path.GetDirectoryName(shaderAbsolutePath)!);
        Directory.CreateDirectory(otherWorkingDirectory);
        File.WriteAllText(shaderAbsolutePath, source);
        try
        {
            Directory.SetCurrentDirectory(otherWorkingDirectory);
            CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver = SkSlRuntimeEffectLoader.Load;
            GumService.Default.Initialize(_surface.Canvas, 64, 64);
            ToolsUtilities.FileManager.RelativeDirectory =
                Path.Combine(Path.GetTempPath(), "Project_" + Guid.NewGuid().ToString("N"), "GumProject") + Path.DirectorySeparatorChar;
            ContainerRuntime renderTarget = new() { X = 4, Y = 4, Width = 40, Height = 40, IsRenderTarget = true };
            renderTarget.Children.Add(new RectangleRuntime { Width = 30, Height = 30, IsFilled = true, FillColor = SKColors.Red });
            GumService.Default.Root.Children.Add(renderTarget);

            renderTarget.SourceShaderFile = shaderSubfolder + "/Grayscale" + extension;
            GumService.Default.Draw();

            using SKImage image = _surface.Snapshot();
            using SKBitmap bitmap = SKBitmap.FromImage(image);
            SKColor center = bitmap.GetPixel(19, 19);
            Math.Abs(center.Red - center.Green).ShouldBeLessThan(20);
            Math.Abs(center.Red - center.Blue).ShouldBeLessThan(20);
            center.Red.ShouldBeGreaterThan((byte)40);
        }
        finally
        {
            Directory.SetCurrentDirectory(previousWorkingDirectory);
            Directory.Delete(otherWorkingDirectory);
            File.Delete(shaderAbsolutePath);
            Directory.Delete(Path.GetDirectoryName(shaderAbsolutePath)!);
        }
    }

    private static SKRuntimeEffect? ResolveGlsl()
    {
        ShaderSource source = new ShaderSource("shader.fx", () => new MemoryStream(Encoding.UTF8.GetBytes(GlslText)));
        return CustomSetPropertyOnRenderable.ResolveRenderTargetEffect(source);
    }
}
