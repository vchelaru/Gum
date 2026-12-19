using System;
using System.Threading;
using System.Threading.Tasks;
using Gum;
using Shouldly;
using ShadowDusk.Compiler;
using ShadowDusk.Core;
using Xunit;

namespace MonoGameGum.IntegrationTests.Rendering;

/// <summary>
/// #7104: the MonoGame/KNI/FNA loader declines input ShadowDusk does not read and throws for a recognized
/// shader that does not compile. Both decisions are made before an Effect exists, so no device is needed.
/// </summary>
public class ShadowDuskLoaderDecisionTests
{
    private const string BrokenFx = @"
float4 MainPS(float4 color : COLOR0) : COLOR0 { return notAFunction(color); }
technique T { pass P0 { PixelShader = compile ps_3_0 MainPS(); } };
";

    private const string Glsl = "#version 330\nin vec2 fragTexCoord;\nout vec4 finalColor;\nvoid main() { finalColor = vec4(1.0); }\n";

    [Fact]
    public void TryLoad_ReturnsNull_WhenShadowDuskReportsTheInputUnsupported_EvenUnderAnFxName()
    {
        ShadowDuskEffectLoader.TryLoad(null!, "shader.fx", Glsl, PlatformTarget.OpenGL).ShouldBeNull();
    }

    [Fact]
    public void TryLoad_Throws_WhenARecognizedShaderDoesNotCompile()
    {
        Should.Throw<InvalidOperationException>(
            () => ShadowDuskEffectLoader.TryLoad(null!, "broken", BrokenFx, PlatformTarget.OpenGL));
    }

    [Fact]
    public void CanLoad_ReadsAnSkslFileByItsName_WhoseTextAloneIsUnrecognized()
    {
        const string sksl = "uniform shader SpriteTexture;\nhalf4 main(float2 c) { return SpriteTexture.eval(c); }";

        ShadowDuskEffectLoader.CanLoad(sksl, "Tint.sksl").ShouldBeTrue();
        ShadowDuskEffectLoader.CanLoad(sksl, "Tint.txt").ShouldBeFalse();
    }

    [Fact]
    public void TryLoad_InTheBrowser_CompilesWithTheBrowserCompiler()
    {
        RecordingCompiler browserCompiler = new RecordingCompiler();
        ShadowDuskEffectLoader.IsBrowser = () => true;
        BrowserShaderCompilation.CompilerOverride = browserCompiler;
        BrowserShaderCompilation.Reset();
        try
        {
            // The recording compiler is ready at once, so the load compiles instead of waiting.
            Should.Throw<InvalidOperationException>(
                () => ShadowDuskEffectLoader.TryLoad(null!, "broken", BrokenFx, PlatformTarget.OpenGL));

            browserCompiler.CompileCount.ShouldBe(1);
        }
        finally
        {
            ShadowDuskEffectLoader.IsBrowser = OperatingSystem.IsBrowser;
            BrowserShaderCompilation.CompilerOverride = null;
            BrowserShaderCompilation.Reset();
        }
    }

    [Fact]
    public void TryLoad_OnDesktop_DoesNotUseTheBrowserCompiler()
    {
        RecordingCompiler browserCompiler = new RecordingCompiler();
        BrowserShaderCompilation.CompilerOverride = browserCompiler;
        BrowserShaderCompilation.Reset();
        try
        {
            Should.Throw<InvalidOperationException>(
                () => ShadowDuskEffectLoader.TryLoad(null!, "broken", BrokenFx, PlatformTarget.OpenGL));

            browserCompiler.CompileCount.ShouldBe(0);
        }
        finally
        {
            BrowserShaderCompilation.CompilerOverride = null;
            BrowserShaderCompilation.Reset();
        }
    }

    /// <summary>The desktop compiler, counting the compiles that reach it.</summary>
    private sealed class RecordingCompiler : IShaderCompiler
    {
        private readonly EffectCompiler _inner = new EffectCompiler();

        public int CompileCount { get; private set; }

        public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Result<CompiledShader, ShaderError[]> Compile(string hlslSource, CompilerOptions options, CancellationToken cancellationToken = default)
        {
            CompileCount++;
            return _inner.Compile(hlslSource, options, cancellationToken);
        }

        public Task<Result<CompiledShader, ShaderError[]>> CompileAsync(string hlslSource, CompilerOptions options, CancellationToken cancellationToken = default) =>
            Task.FromResult(Compile(hlslSource, options, cancellationToken));
    }

    [Fact]
    public void TryLoad_UnsupportedSkSL_ThrowsWithTheShadowDuskCodeTheLineAndTheSupportedForm()
    {
        const string sksl = "uniform shader SpriteTexture;\nhalf4 main(float2 c) {\n    return half4(sk_FragCoord.x);\n}";

        InvalidOperationException error = Should.Throw<InvalidOperationException>(
            () => ShadowDuskEffectLoader.TryLoad(null!, "Bad.sksl", sksl, PlatformTarget.OpenGL));

        error.Message.ShouldContain("Bad.sksl(3,");
        error.Message.ShouldContain("SD0666");
        error.Message.ShouldContain("sk_FragCoord");
        error.Message.ShouldContain("uniform shader SpriteTexture");
    }
}
