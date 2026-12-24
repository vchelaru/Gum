using EditorTabPlugin_XNA.Services;
using Gum.Managers;
using System.IO;
using RenderingLibrary;
using ShadowDusk.Core;
using ToolsUtilities;
using Shouldly;

namespace Gum.Avalonia.Tests;

/// <summary>
/// The shared render-target shader resolver both heads register: it compiles a .fx for the
/// target the head's device accepts (OpenGL here) and explains every failure.
/// </summary>
public class RenderTargetShaderResolverTests
{
    private const string GrayscaleFx = """
        #if OPENGL
            #define VS_SHADERMODEL vs_3_0
            #define PS_SHADERMODEL ps_3_0
        #else
            #define VS_SHADERMODEL vs_4_0_level_9_1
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
        """;

    [Fact]
    public void Compile_ProducesOpenGlBytecode_ForTheAvaloniaHeadsDevice()
    {
        byte[] bytecode = RenderTargetShaderResolver.Compile(GrayscaleFx, PlatformTarget.OpenGL, "Grayscale.fx");

        bytecode.Length.ShouldBeGreaterThan(0);
    }

    // #7955: a .sksl file is read by ShadowDusk's SkSL frontend; the text alone does not identify it.
    [Fact]
    public void Compile_SkslFile_ProducesOpenGlBytecode()
    {
        const string sksl = "uniform shader SpriteTexture;\nhalf4 main(float2 coord) { return SpriteTexture.eval(coord); }";

        byte[] bytecode = RenderTargetShaderResolver.Compile(sksl, PlatformTarget.OpenGL, "Tint.sksl");

        bytecode.Length.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void Compile_SkslWithFragCoord_ThrowsNamingSkFragCoord()
    {
        const string sksl = "half4 main(float2 coord) { return half4(sk_FragCoord.x); }";

        string message = Should.Throw<InvalidOperationException>(
            () => RenderTargetShaderResolver.Compile(sksl, PlatformTarget.OpenGL, "Bad.sksl")).Message;

        message.ShouldContain("sk_FragCoord");
        message.ShouldContain("SD0666");
        message.ShouldContain("Bad.sksl(1,");
        message.ShouldContain("uniform shader SpriteTexture");
    }

    // What the Output tab shows for a .sksl file that does not compile: the dispatcher's report around the
    // compiler's own text, with no advice to check that the file exists. Uses the dispatcher's message builder
    // directly, not the static PropertyAssignmentError event: earlier tests leave tool plugins subscribed to it,
    // and their Output handler waits on a UI thread that no longer pumps (a hang on Linux CI).
    [Fact]
    public void SkslThatDoesNotCompile_IsReportedAsACompileFailure_WithTheCodeLineAndSupportedForm()
    {
        InvalidOperationException failure = Should.Throw<InvalidOperationException>(
            () => RenderTargetShaderResolver.Compile("half4 main(float2 coord) { return half4(sk_FragCoord.x); }", PlatformTarget.OpenGL, "Bad.sksl"));

        global::RenderingLibrary.Graphics.ShaderResolverRequirement.IsCompileFailure(failure).ShouldBeTrue();
        string output = global::RenderingLibrary.Graphics.ShaderResolverRequirement.BuildCompileFailureMessage("Bad.sksl", "Box", failure);

        output.ShouldStartWith("Could not compile the SourceShaderFile Bad.sksl on Container in Box:");
        output.ShouldContain("SD0666");
        output.ShouldContain("Bad.sksl(1,");
        output.ShouldContain("uniform shader SpriteTexture");
        output.ShouldNotContain("Check if the file exists");
    }

    // A file that cannot be read is still a missing file, whatever the extension.
    [Fact]
    public void AMissingShaderFile_IsNotReportedAsACompileFailure()
    {
        global::RenderingLibrary.Graphics.ShaderResolverRequirement.IsCompileFailure(new FileNotFoundException("x")).ShouldBeFalse();
    }

    // Order independence: nothing above may leave the static dispatcher state changed for the next test.
    [Fact]
    public void TheSkslTests_LeaveTheDispatcherStateAsTheyFoundIt()
    {
        Func<string, object?>? resolver = Gum.Wireframe.CustomSetPropertyOnRenderable.RenderTargetEffectResolver;
        Gum.Wireframe.MissingFileBehavior behavior = Gum.Wireframe.GraphicalUiElement.MissingFileBehavior;

        Should.Throw<InvalidOperationException>(
            () => RenderTargetShaderResolver.Compile("half4 main(float2 coord) { return half4(sk_FragCoord.x); }", PlatformTarget.OpenGL, "Bad.sksl"));

        Gum.Wireframe.CustomSetPropertyOnRenderable.RenderTargetEffectResolver.ShouldBe(resolver);
        Gum.Wireframe.GraphicalUiElement.MissingFileBehavior.ShouldBe(behavior);
    }


    // #7104: ShadowDusk tells Slang from .fx by the text, so a Slang shader compiles under any name.
    private const string GrayscaleSlang = """
        Texture2D SpriteTexture;
        SamplerState SpriteTextureSampler;

        struct VertexShaderOutput
        {
            float4 Position : SV_POSITION;
            float4 Color : COLOR0;
            float2 TextureCoordinates : TEXCOORD0;
        };

        [shader("fragment")]
        float4 MainPS(VertexShaderOutput input) : COLOR0
        {
            return SpriteTexture.Sample(SpriteTextureSampler, input.TextureCoordinates) * input.Color;
        }
        """;

    [Theory]
    [InlineData("Grayscale.slang")]
    [InlineData("Grayscale.shader")]
    [InlineData("Grayscale")]
    public void Compile_CompilesSlangUnderAnyFileName(string name)
    {
        byte[] bytecode = RenderTargetShaderResolver.Compile(GrayscaleSlang, PlatformTarget.OpenGL, name);

        bytecode.Length.ShouldBeGreaterThan(0);
    }

    private const string LumaHlsli = """
        static const float3 LumaWeights = float3(0.299, 0.587, 0.114);
        """;

    // GrayscaleFx with the luma weights moved into an #included file.
    private static string GrayscaleFxIncluding(string includeName) =>
        GrayscaleFx
            .Replace("float3(0.299, 0.587, 0.114)", "LumaWeights")
            .Replace("Texture2D SpriteTexture;", "#include \"" + includeName + "\"\n\nTexture2D SpriteTexture;");

    [Fact]
    public void Compile_ResolvesAnIncludeNextToTheShader()
    {
        string folder = Path.Combine(Path.GetTempPath(), "Gum7034i_" + Path.GetRandomFileName());
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(Path.Combine(folder, "Luma.hlsli"), LumaHlsli);
            string shaderPath = Path.Combine(folder, "Grayscale.fx");

            byte[] bytecode = RenderTargetShaderResolver.Compile(
                GrayscaleFxIncluding("Luma.hlsli"), PlatformTarget.OpenGL, shaderPath);

            bytecode.Length.ShouldBeGreaterThan(0);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Compile_ReportsEveryIncludedFile_NestedOnesToo()
    {
        string folder = Path.Combine(Path.GetTempPath(), "Gum7034i_" + Path.GetRandomFileName());
        Directory.CreateDirectory(Path.Combine(folder, "lib"));
        try
        {
            // Luma.hlsli includes lib/Weights.hlsli, which is found next to Luma.hlsli rather than the shader.
            File.WriteAllText(Path.Combine(folder, "Luma.hlsli"), "#include \"lib/Weights.hlsli\"\n");
            File.WriteAllText(Path.Combine(folder, "lib", "Weights.hlsli"), LumaHlsli);
            List<string> included = new List<string>();

            RenderTargetShaderResolver.Compile(
                GrayscaleFxIncluding("Luma.hlsli"), PlatformTarget.OpenGL, Path.Combine(folder, "Grayscale.fx"), included.Add);

            included.Select(Path.GetFullPath).ShouldBe(
                new[] { Path.Combine(folder, "Luma.hlsli"), Path.Combine(folder, "lib", "Weights.hlsli") },
                ignoreOrder: true);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void CompileFile_RecordsTheIncludesInTheMap_AgainstTheShadersPath()
    {
        string folder = Path.Combine(Path.GetTempPath(), "Gum7034i_" + Path.GetRandomFileName());
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(Path.Combine(folder, "Luma.hlsli"), LumaHlsli);
            string shaderPath = Path.Combine(folder, "Grayscale.fx");
            File.WriteAllText(shaderPath, GrayscaleFxIncluding("Luma.hlsli"));
            ShaderIncludeMap includes = new ShaderIncludeMap();

            RenderTargetShaderResolver.CompileFile(shaderPath, PlatformTarget.OpenGL, includes);

            includes.GetShadersIncluding(new FilePath(Path.Combine(folder, "Luma.hlsli")))
                .ShouldBe(new[] { new FilePath(shaderPath) });
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void CompileFile_StillRecordsTheIncludes_WhenTheShaderDoesNotCompile()
    {
        string folder = Path.Combine(Path.GetTempPath(), "Gum7034i_" + Path.GetRandomFileName());
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(Path.Combine(folder, "Luma.hlsli"), "this is not hlsl");
            string shaderPath = Path.Combine(folder, "Grayscale.fx");
            File.WriteAllText(shaderPath, GrayscaleFxIncluding("Luma.hlsli"));
            ShaderIncludeMap includes = new ShaderIncludeMap();

            Should.Throw<InvalidOperationException>(
                () => RenderTargetShaderResolver.CompileFile(shaderPath, PlatformTarget.OpenGL, includes));

            // Fixing the include has to reload the shader that kept its last good version.
            includes.IsIncluded(new FilePath(Path.Combine(folder, "Luma.hlsli"))).ShouldBeTrue();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static string NewFolder()
    {
        string folder = Path.Combine(Path.GetTempPath(), "Gum7034i_" + Path.GetRandomFileName());
        Directory.CreateDirectory(Path.Combine(folder, "lib"));
        return folder;
    }

    [Fact]
    public void CompileFile_RecordsAnIncludeThatIsMissing_SoCreatingItLaterReloadsTheShader()
    {
        string folder = NewFolder();
        try
        {
            string shaderPath = Path.Combine(folder, "Grayscale.fx");
            File.WriteAllText(shaderPath, GrayscaleFxIncluding("Luma.hlsli"));
            ShaderIncludeMap includes = new ShaderIncludeMap();

            InvalidOperationException error = Should.Throw<InvalidOperationException>(
                () => RenderTargetShaderResolver.CompileFile(shaderPath, PlatformTarget.OpenGL, includes));

            error.Message.ShouldContain("Cannot find include");
            includes.GetShadersIncluding(new FilePath(Path.Combine(folder, "Luma.hlsli")))
                .ShouldBe(new[] { new FilePath(shaderPath) });
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void CompileFile_RecordsAMissingNestedInclude_NextToTheIncludeThatNamesIt()
    {
        string folder = NewFolder();
        try
        {
            File.WriteAllText(Path.Combine(folder, "Luma.hlsli"), "#include \"lib/Weights.hlsli\"\n");
            string shaderPath = Path.Combine(folder, "Grayscale.fx");
            File.WriteAllText(shaderPath, GrayscaleFxIncluding("Luma.hlsli"));
            ShaderIncludeMap includes = new ShaderIncludeMap();

            Should.Throw<InvalidOperationException>(
                () => RenderTargetShaderResolver.CompileFile(shaderPath, PlatformTarget.OpenGL, includes));

            includes.IsIncluded(new FilePath(Path.Combine(folder, "Luma.hlsli"))).ShouldBeTrue();
            includes.IsIncluded(new FilePath(Path.Combine(folder, "lib", "Weights.hlsli"))).ShouldBeTrue();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void CompileFile_KeepsTheIncludesOfAShaderWhoseIncludeWasDeleted()
    {
        string folder = NewFolder();
        try
        {
            File.WriteAllText(Path.Combine(folder, "Luma.hlsli"), "#include \"lib/Weights.hlsli\"\n");
            File.WriteAllText(Path.Combine(folder, "lib", "Weights.hlsli"), LumaHlsli);
            string shaderPath = Path.Combine(folder, "Grayscale.fx");
            File.WriteAllText(shaderPath, GrayscaleFxIncluding("Luma.hlsli"));
            ShaderIncludeMap includes = new ShaderIncludeMap();
            RenderTargetShaderResolver.CompileFile(shaderPath, PlatformTarget.OpenGL, includes);
            File.Delete(Path.Combine(folder, "lib", "Weights.hlsli"));

            Should.Throw<InvalidOperationException>(
                () => RenderTargetShaderResolver.CompileFile(shaderPath, PlatformTarget.OpenGL, includes));

            // Creating the file again has to reload the shader.
            includes.IsIncluded(new FilePath(Path.Combine(folder, "lib", "Weights.hlsli"))).ShouldBeTrue();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void CompileFile_ForgetsAnInclude_OnceTheShaderCompilesWithoutIt()
    {
        string folder = NewFolder();
        try
        {
            File.WriteAllText(Path.Combine(folder, "Luma.hlsli"), LumaHlsli);
            string shaderPath = Path.Combine(folder, "Grayscale.fx");
            File.WriteAllText(shaderPath, GrayscaleFxIncluding("Luma.hlsli"));
            ShaderIncludeMap includes = new ShaderIncludeMap();
            RenderTargetShaderResolver.CompileFile(shaderPath, PlatformTarget.OpenGL, includes);

            File.WriteAllText(shaderPath, GrayscaleFx.Replace("float3(0.299, 0.587, 0.114)", "float3(1, 0, 0)"));
            RenderTargetShaderResolver.CompileFile(shaderPath, PlatformTarget.OpenGL, includes);

            includes.IsIncluded(new FilePath(Path.Combine(folder, "Luma.hlsli"))).ShouldBeFalse();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // #8137: plain OpenGL output is MGFX v10, which KNI 4.3 reports as an older version; the head asks for the
    // KNIFX version the KNI it loads takes.
    [Fact]
    public void KniOpenGlProfile_IsTheKnifxVersionTheReferencedKniLoads()
    {
        CapabilityProfile? profile = RenderTargetShaderResolver.KniOpenGlProfile();

        profile.ShouldNotBeNull();
        profile.GraphicsTarget.ShouldBe(PlatformTarget.OpenGL);
        profile.KnifxVersion.ShouldBe((short)12);
    }

    // KNI 4.2 loads plain OpenGL silently and 4.1 and older cannot read KNIFX at all, so only 4.3 and later get it.
    [Theory]
    [InlineData("4.0.9001.0", false)]
    [InlineData("4.1.9001.0", false)]
    [InlineData("4.2.9001.0", false)]
    [InlineData("4.3.9001.0", true)]
    [InlineData("4.4.0.0", true)]
    [InlineData("5.0.0.0", true)]
    public void KniOpenGlProfile_OnlyForKni43AndLater(string version, bool expectsProfile)
    {
        (RenderTargetShaderResolver.KniOpenGlProfile(new Version(version)) != null).ShouldBe(expectsProfile);
    }

    [Fact]
    public void KniOpenGlProfile_UnknownVersion_IsPlainOpenGl()
    {
        RenderTargetShaderResolver.KniOpenGlProfile(null).ShouldBeNull();
    }

    [Fact]
    public void Compile_WithTheKniProfile_WritesKnifxV12_InsteadOfMgfx()
    {
        byte[] knifx = RenderTargetShaderResolver.Compile(
            GrayscaleFx, PlatformTarget.OpenGL, "Grayscale.fx", profile: RenderTargetShaderResolver.KniOpenGlProfile());
        byte[] mgfx = RenderTargetShaderResolver.Compile(GrayscaleFx, PlatformTarget.OpenGL, "Grayscale.fx");

        System.Text.Encoding.ASCII.GetString(knifx, 0, 4).ShouldBe("KNIF");
        BitConverter.ToInt16(knifx, 4).ShouldBe((short)12);
        System.Text.Encoding.ASCII.GetString(mgfx, 0, 4).ShouldNotBe("KNIF");
    }

    [Fact]
    [NeedsDisplay]
    public void KniLoadsTheHeadsBytecode_WithoutTheOlderVersionMessage()
    {
        Assert.SkipUnless(
            TestEnvironment.CanCreateDeviceInProcess("GUM_RUN_CANVAS_DEVICE_TESTS"),
            "needs a display and a GL driver, and not macOS; set GUM_RUN_CANVAS_DEVICE_TESTS=1 to run on CI");

        string defaultOutput = "";
        string profileOutput = "";
        DeviceTestThread.Run(() =>
        {
            using Gum.Avalonia.Canvas.GameRenderDeviceHost host = new Gum.Avalonia.Canvas.GameRenderDeviceHost();
            byte[] mgfx = RenderTargetShaderResolver.Compile(GrayscaleFx, PlatformTarget.OpenGL, "Grayscale.fx");
            byte[] knifx = RenderTargetShaderResolver.Compile(
                GrayscaleFx, PlatformTarget.OpenGL, "Grayscale.fx", profile: RenderTargetShaderResolver.KniOpenGlProfile());

            // The plain MGFX is the control: it proves the capture sees the message at all.
            defaultOutput = CaptureConsole(() => new Microsoft.Xna.Framework.Graphics.Effect(host.GraphicsDevice, mgfx).Dispose());
            profileOutput = CaptureConsole(() => new Microsoft.Xna.Framework.Graphics.Effect(host.GraphicsDevice, knifx).Dispose());
        });

        defaultOutput.ShouldContain("older version of KNI");
        profileOutput.ShouldNotContain("older version");
    }

    private static string CaptureConsole(Action action)
    {
        TextWriter originalOut = Console.Out;
        TextWriter originalError = Console.Error;
        StringWriter captured = new StringWriter();
        Console.SetOut(captured);
        Console.SetError(captured);
        try
        {
            action();
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);
        }
        return captured.ToString();
    }

    [Fact]
    public void Compile_NamesTheFileAndTheErrors_WhenTheShaderIsInvalid()
    {
        InvalidOperationException error = Should.Throw<InvalidOperationException>(
            () => RenderTargetShaderResolver.Compile("this is not a shader", PlatformTarget.OpenGL, "Broken.fx"));

        error.Message.ShouldContain("Broken.fx");
    }

    [Fact]
    public void Resolve_ExplainsAMissingDevice_InsteadOfReturningNull()
    {
        Func<string, object?> resolver = RenderTargetShaderResolver.For(PlatformTarget.OpenGL);
        // A canvas scenario earlier in the run leaves the editor's renderer, and its device, in place.
        SystemManagers systemManagers = SystemManagers.Default;
        SystemManagers.Default = null!;
        try
        {
            Should.Throw<InvalidOperationException>(() => resolver("Grayscale.fx")).Message.ShouldContain("GraphicsDevice");
        }
        finally
        {
            SystemManagers.Default = systemManagers;
        }
    }
}
