using System;
using System.IO;
using Gum;
using Gum.GueDeriving;
using Shouldly;
using SkiaGum;
using SkiaGum.Content;
using SkiaSharp;

namespace SkiaGum.Tests.ShadowDusk;

/// <summary>
/// End-to-end tests for <c>GumService.UseShadowDusk()</c> (issue #5659): a render-target
/// container's <c>SourceShaderFile</c> pointing at an <c>.fx</c> or <c>.slang</c> file is converted
/// to SkSL by ShadowDusk and post-processes the container's pixels.
/// </summary>
public class UseShadowDuskTests : IDisposable
{
    // The same shaders the MonoGame sample ships, so one file runs on both runtimes.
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

    public UseShadowDuskTests()
    {
        Gum.Wireframe.GraphicalUiElement.SetPropertyOnRenderable = CustomSetPropertyOnRenderable.SetPropertyOnRenderable;
        Gum.GumServiceShadowDuskExtensions.Install();
    }

    public void Dispose()
    {
        CustomSetPropertyOnRenderable.RenderTargetEffectResolver = SkSlRuntimeEffectLoader.Load;
        Gum.GumServiceShadowDuskExtensions.Uninstall();
    }

    private static string WriteTempFile(string extension, string text)
    {
        string path = Path.Combine(Path.GetTempPath(), "GumShadowDuskTest_" + Guid.NewGuid().ToString("N") + extension);
        File.WriteAllText(path, text);
        return path;
    }

    private static SKColor DrawRedContainerWithShader(string shaderPath)
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(64, 64));
        GumService.Default.Initialize(surface.Canvas, 64, 64);

        ContainerRuntime renderTarget = new()
        {
            X = 4,
            Y = 4,
            Width = 40,
            Height = 40,
            IsRenderTarget = true,
        };
        renderTarget.Children.Add(new RectangleRuntime
        {
            Width = 30,
            Height = 30,
            IsFilled = true,
            FillColor = SKColors.Red,
        });
        GumService.Default.Root.Children.Add(renderTarget);

        renderTarget.SourceShaderFile = shaderPath;
        GumService.Default.Draw();

        using SKImage image = surface.Snapshot();
        using SKBitmap bitmap = SKBitmap.FromImage(image);
        return bitmap.GetPixel(19, 19);
    }

    [Fact]
    public void SourceShaderFile_RecordsTheFilesTheShaderIncludes_ForHotReload()
    {
        string folder = Path.Combine(Path.GetTempPath(), "GumShadowDuskInclude_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string includePath = Path.Combine(folder, "gray.fxh");
            File.WriteAllText(includePath, "float Gray(float3 c) { return dot(c, float3(0.299, 0.587, 0.114)); }");
            string shaderPath = Path.Combine(folder, "effect.fx");
            File.WriteAllText(shaderPath, GrayscaleFx
                .Replace("float4 MainPS", "#include \"gray.fxh\"\nfloat4 MainPS")
                .Replace("dot(color.rgb, float3(0.299, 0.587, 0.114))", "Gray(color.rgb)"));

            SKColor center = DrawRedContainerWithShader(shaderPath);

            center.Alpha.ShouldBe((byte)255);
            ShaderIncludeTracker.GetIncludedFiles(shaderPath).ShouldContain(
                ToolsUtilities.FileManager.Standardize(includePath, preserveCase: false, makeAbsolute: true));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
            ShaderIncludeTracker.Clear();
        }
    }

    [Theory]
    [InlineData(".slang", GrayscaleSlang)]
    [InlineData(".fx", GrayscaleFx)]
    public void SourceShaderFile_FxOrSlang_GraysTheCompositedPixels(string extension, string source)
    {
        string path = WriteTempFile(extension, source);
        try
        {
            SKColor center = DrawRedContainerWithShader(path);

            Math.Abs(center.Red - center.Green).ShouldBeLessThan(20);
            Math.Abs(center.Red - center.Blue).ShouldBeLessThan(20);
            // Gray, not the black an unset ShadowDusk_Color would produce.
            center.Red.ShouldBeGreaterThan((byte)40);
            center.Alpha.ShouldBe((byte)255);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void SourceShaderFile_Sksl_StillLoadsAfterUseShadowDusk()
    {
        string path = WriteTempFile(".sksl", GrayscaleSksl);
        try
        {
            SKColor center = DrawRedContainerWithShader(path);

            Math.Abs(center.Red - center.Green).ShouldBeLessThan(20);
            Math.Abs(center.Red - center.Blue).ShouldBeLessThan(20);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Resolver_SlangWithDifferentTextureName_ThrowsNamingTheExpectedName()
    {
        string path = WriteTempFile(".slang", GrayscaleSlang.Replace("SpriteTexture", "MyTexture"));
        try
        {
            NotSupportedException exception = Should.Throw<NotSupportedException>(
                () => CustomSetPropertyOnRenderable.ResolveRenderTargetEffect(Gum.ShaderSource.FromFile(path)));

            exception.Message.ShouldContain("SpriteTexture");
            exception.Message.ShouldContain("MyTexture");
        }
        finally
        {
            File.Delete(path);
        }
    }

    // #9047: a fully procedural shader samples no texture, as on MonoGame.
    [Fact]
    public void SourceShaderFile_SlangSamplingNoTexture_DrawsItsOwnColor()
    {
        const string BlueSlang = @"
struct VertexShaderOutput
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
    float2 TextureCoordinates : TEXCOORD0;
};

[shader(""fragment"")]
float4 MainPS(VertexShaderOutput input) : COLOR0
{
    return float4(0, 0, 1, 1);
}
";
        string path = WriteTempFile(".slang", BlueSlang);
        try
        {
            SKColor center = DrawRedContainerWithShader(path);

            center.ShouldBe(new SKColor(0, 0, 255, 255));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Resolver_SlangWithTwoTextures_ThrowsNamingBoth()
    {
        string twoTextures = GrayscaleSlang
            .Replace("SamplerState SpriteTextureSampler;", "SamplerState SpriteTextureSampler;\nTexture2D OtherTexture;")
            .Replace("* input.Color;", "* input.Color * OtherTexture.Sample(SpriteTextureSampler, input.TextureCoordinates);");
        string path = WriteTempFile(".slang", twoTextures);
        try
        {
            NotSupportedException exception = Should.Throw<NotSupportedException>(
                () => CustomSetPropertyOnRenderable.ResolveRenderTargetEffect(Gum.ShaderSource.FromFile(path)));

            exception.Message.ShouldContain("SpriteTexture");
            exception.Message.ShouldContain("OtherTexture");
            exception.Message.ShouldContain("one texture");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Resolver_InvalidSlang_ThrowsWithTheConverterErrors()
    {
        string path = WriteTempFile(".slang", "this is not a shader");
        try
        {
            InvalidOperationException exception = Should.Throw<InvalidOperationException>(
                () => CustomSetPropertyOnRenderable.ResolveRenderTargetEffect(Gum.ShaderSource.FromFile(path)));

            exception.Message.ShouldContain(path);
            exception.Message.ShouldContain("SD");
        }
        finally
        {
            File.Delete(path);
        }
    }

    // #7104: ShadowDusk decides from the text, so the file name plays no part.
    [Theory]
    [InlineData(".shader", GrayscaleFx)]
    [InlineData(".txt", GrayscaleSlang)]
    [InlineData("", GrayscaleFx)]
    public void SourceShaderFile_FxOrSlangUnderAnyName_GraysTheCompositedPixels(string extension, string source)
    {
        string path = WriteTempFile(extension, source);
        try
        {
            SKColor center = DrawRedContainerWithShader(path);

            Math.Abs(center.Red - center.Green).ShouldBeLessThan(20);
            center.Red.ShouldBeGreaterThan((byte)40);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void SourceResolver_ConvertsAStreamWithNoFileBehindIt()
    {
        ShaderSource source = new ShaderSource(
            "bundle/shader", () => new MemoryStream(System.Text.Encoding.UTF8.GetBytes(GrayscaleFx)));

        SKRuntimeEffect? effect = CustomSetPropertyOnRenderable.ResolveRenderTargetEffect(source);

        effect.ShouldNotBeNull();
    }

    [Fact]
    public void SourceResolver_DeclinesToThePreviousResolver_WhenShadowDuskReportsTheInputUnsupported()
    {
        SKRuntimeEffect? sksl = SKRuntimeEffect.CreateShader(GrayscaleSksl, out string _);
        sksl.ShouldNotBeNull();
        CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver = _ => sksl;
        Gum.GumServiceShadowDuskExtensions.Install();
        ShaderSource source = new ShaderSource(
            "bundle/shader", () => new MemoryStream(System.Text.Encoding.UTF8.GetBytes(GrayscaleSksl)));

        SKRuntimeEffect? effect = CustomSetPropertyOnRenderable.ResolveRenderTargetEffect(source);

        effect.ShouldBeSameAs(sksl);
    }

    [Fact]
    public void SourceResolver_ThrowsRatherThanFallingThrough_WhenARecognizedShaderDoesNotCompile()
    {
        CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver = _ => throw new Xunit.Sdk.XunitException("fell through");
        Gum.GumServiceShadowDuskExtensions.Install();
        ShaderSource source = new ShaderSource(
            "broken", () => new MemoryStream(System.Text.Encoding.UTF8.GetBytes(GrayscaleFx.Replace("dot(", "notAFunction("))));

        Should.Throw<InvalidOperationException>(() => CustomSetPropertyOnRenderable.ResolveRenderTargetEffect(source));
    }

    private const string GlslText = "#version 330\nin vec2 fragTexCoord;\nout vec4 finalColor;\nvoid main() { finalColor = vec4(1.0); }\n";

    // An extension-based check would send this to ShadowDusk because of the .fx name and fail.
    [Fact]
    public void SourceResolver_GlslUnderAnFxName_FallsThroughToThePreviousResolver()
    {
        SKRuntimeEffect? sksl = SKRuntimeEffect.CreateShader(GrayscaleSksl, out string _);
        sksl.ShouldNotBeNull();
        CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver = _ => sksl;
        Gum.GumServiceShadowDuskExtensions.Install();
        ShaderSource source = new ShaderSource(
            "shader.fx", () => new MemoryStream(System.Text.Encoding.UTF8.GetBytes(GlslText)));

        CustomSetPropertyOnRenderable.ResolveRenderTargetEffect(source).ShouldBeSameAs(sksl);
    }

    // ShadowDusk cannot decide about bytes it cannot read, so the previous resolver (which may report or
    // handle the missing file its own way) gets the source, as it did when the check was by extension.
    [Fact]
    public void SourceResolver_UnreadableSource_GoesToThePreviousResolver()
    {
        SKRuntimeEffect? sksl = SKRuntimeEffect.CreateShader(GrayscaleSksl, out string _);
        sksl.ShouldNotBeNull();
        CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver = _ => sksl;
        Gum.GumServiceShadowDuskExtensions.Install();
        ShaderSource source = ShaderSource.FromFile(
            Path.Combine(Path.GetTempPath(), "GumMissing_" + Guid.NewGuid().ToString("N") + ".custom"));

        CustomSetPropertyOnRenderable.ResolveRenderTargetEffect(source).ShouldBeSameAs(sksl);
    }
}
