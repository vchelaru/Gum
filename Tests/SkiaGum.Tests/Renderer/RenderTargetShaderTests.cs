using System;
using System.IO;
using Gum;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary;
using Shouldly;
using SkiaGum.Content;
using SkiaSharp;

namespace SkiaGum.Tests.Renderer;

/// <summary>
/// Pixel-readback tests for the SkiaGum render-target post-process shader path (issue #3998). A
/// render-target container carrying a <see cref="ContainerRuntime.RenderTargetEffect"/> (or a
/// <see cref="ContainerRuntime.SourceShaderFile"/> that resolves into one) has that compiled SkSL
/// effect bound as the "SpriteTexture" child for the composite draw, so it post-processes the whole
/// container. Mirrors <c>RaylibGum.Tests.Rendering.RenderTargetShaderTests</c> in shape, but reads
/// pixels directly off the top-level <see cref="SKSurface"/> (Skia's top-level surface is directly
/// readable, unlike raylib's bottom-up render texture).
/// </summary>
public class RenderTargetShaderTests : BaseTestClass
{
    // Contract SkSL fixture (issue #3998): a fixed "SpriteTexture" child shader collapses the sampled
    // color to luma, so a solid-red composite reads back as R ≈ G ≈ B, which a straight blit never
    // would.
    private const string GrayscaleSksl = @"
uniform shader SpriteTexture;
half4 main(float2 coord) {
    half4 texel = SpriteTexture.eval(coord);
    half gray = dot(texel.rgb, half3(0.299, 0.587, 0.114));
    return half4(gray, gray, gray, texel.a);
}
";

    public RenderTargetShaderTests()
    {
        GraphicalUiElement.SetPropertyOnRenderable = CustomSetPropertyOnRenderable.SetPropertyOnRenderable;
    }

    private static SKRuntimeEffect CompileGrayscaleEffect()
    {
        SKRuntimeEffect effect = SKRuntimeEffect.CreateShader(GrayscaleSksl, out string errors);
        string.IsNullOrEmpty(errors).ShouldBeTrue(errors);
        return effect;
    }

    private static ContainerRuntime BuildRedRenderTarget()
    {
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
        return renderTarget;
    }

    [Fact]
    public void Draw_RenderTargetEffect_GraysTheCompositedPixels()
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(64, 64));
        GumService.Default.Initialize(surface.Canvas, 64, 64);

        ContainerRuntime renderTarget = BuildRedRenderTarget();
        GumService.Default.Root.Children.Add(renderTarget);

        // Control: no effect, the composited rectangle reads back clearly red.
        GumService.Default.Draw();
        using (SKImage withoutShaderImage = surface.Snapshot())
        using (SKBitmap withoutShaderBitmap = SKBitmap.FromImage(withoutShaderImage))
        {
            SKColor withoutShader = withoutShaderBitmap.GetPixel(19, 19);
            withoutShader.Red.ShouldBeGreaterThan((byte)200);
            ((int)withoutShader.Red - withoutShader.Green).ShouldBeGreaterThan(80);
        }

        using SKRuntimeEffect effect = CompileGrayscaleEffect();
        renderTarget.RenderTargetEffect = effect;
        GumService.Default.Draw();

        using SKImage withShaderImage = surface.Snapshot();
        using SKBitmap withShaderBitmap = SKBitmap.FromImage(withShaderImage);
        SKColor withShader = withShaderBitmap.GetPixel(19, 19);
        Math.Abs(withShader.Red - withShader.Green).ShouldBeLessThan(20);
        Math.Abs(withShader.Red - withShader.Blue).ShouldBeLessThan(20);
    }

    // #9047: a procedural effect declares no child shader, so there is nothing to bind the image to.
    [Fact]
    public void Draw_EffectWithNoChildShader_DrawsItsOwnColor()
    {
        const string BlueSksl = "half4 main(float2 coord) { return half4(0, 0, 1, 1); }";
        using SKSurface surface = SKSurface.Create(new SKImageInfo(64, 64));
        GumService.Default.Initialize(surface.Canvas, 64, 64);
        using SKRuntimeEffect effect = SKRuntimeEffect.CreateShader(BlueSksl, out string errors);
        string.IsNullOrEmpty(errors).ShouldBeTrue(errors);

        ContainerRuntime renderTarget = BuildRedRenderTarget();
        renderTarget.RenderTargetEffect = effect;
        GumService.Default.Root.Children.Add(renderTarget);
        GumService.Default.Draw();

        using SKImage image = surface.Snapshot();
        using SKBitmap bitmap = SKBitmap.FromImage(image);
        bitmap.GetPixel(19, 19).ShouldBe(new SKColor(0, 0, 255, 255));
    }

    // The pre-#5909 input name: a hand-written effect that still declares `uniform shader inputImage`
    // compiles, but Gum only has the container's image to give, under the name "SpriteTexture".
    [Fact]
    public void Draw_EffectDeclaringInputImage_Throws()
    {
        const string LegacySksl = @"
uniform shader inputImage;
half4 main(float2 coord) {
    return inputImage.eval(coord);
}
";
        using SKSurface surface = SKSurface.Create(new SKImageInfo(64, 64));
        GumService.Default.Initialize(surface.Canvas, 64, 64);

        SKRuntimeEffect effect = SKRuntimeEffect.CreateShader(LegacySksl, out string errors);
        string.IsNullOrEmpty(errors).ShouldBeTrue(errors);
        using SKRuntimeEffect disposableEffect = effect;

        ContainerRuntime renderTarget = BuildRedRenderTarget();
        renderTarget.RenderTargetEffect = effect;
        GumService.Default.Root.Children.Add(renderTarget);

        NotSupportedException thrown =
            Should.Throw<NotSupportedException>(() => GumService.Default.Draw());
        thrown.Message.ShouldContain("inputImage");
        thrown.Message.ShouldContain("SpriteTexture");
    }

    // Two containers share one compiled effect (as SourceShaderFile does through the cache) and each
    // sets its own value for the same uniform, so the value must be applied per container at the
    // composite, not stored on the effect.
    [Fact]
    public void Draw_ShaderParameter_AppliesEachContainersOwnValue()
    {
        const string StrengthSksl = @"
uniform shader SpriteTexture;
uniform float Strength;
half4 main(float2 coord) {
    half4 texel = SpriteTexture.eval(coord);
    return half4(Strength * texel.a, 0, 0, texel.a);
}
";
        using SKSurface surface = SKSurface.Create(new SKImageInfo(120, 64));
        GumService.Default.Initialize(surface.Canvas, 120, 64);

        SKRuntimeEffect effect = SKRuntimeEffect.CreateShader(StrengthSksl, out string errors);
        string.IsNullOrEmpty(errors).ShouldBeTrue(errors);
        using SKRuntimeEffect disposableEffect = effect;

        ContainerRuntime dim = BuildRedRenderTarget();
        dim.RenderTargetEffect = effect;
        dim.SetShaderParameter("Strength", 0.25f);
        ContainerRuntime bright = BuildRedRenderTarget();
        bright.X = 64;
        bright.RenderTargetEffect = effect;
        bright.SetShaderParameter("Strength", 0.75f);
        GumService.Default.Root.Children.Add(dim);
        GumService.Default.Root.Children.Add(bright);

        GumService.Default.Draw();

        using SKImage image = surface.Snapshot();
        using SKBitmap bitmap = SKBitmap.FromImage(image);
        Math.Abs(bitmap.GetPixel(19, 19).Red - 64).ShouldBeLessThan(12);
        Math.Abs(bitmap.GetPixel(79, 19).Red - 191).ShouldBeLessThan(12);
    }

    // The shaded composite turns with a rotated container like the plain one (#6588): the child
    // in the container's top-right corner lands above the container's origin, outside the
    // container's axis-aligned rectangle, and still reads back gray.
    [Fact]
    public void Draw_RenderTargetEffect_OnRotatedContainer_ShadesTheTurnedImage()
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 200));
        GumService.Default.Initialize(surface.Canvas, 200, 200);

        using SKRuntimeEffect effect = CompileGrayscaleEffect();
        ContainerRuntime renderTarget = new()
        {
            X = 60,
            Y = 60,
            Width = 60,
            Height = 60,
            Rotation = 30,
            IsRenderTarget = true,
            RenderTargetEffect = effect,
        };
        renderTarget.Children.Add(new RectangleRuntime
        {
            X = 40,
            Width = 20,
            Height = 20,
            IsFilled = true,
            FillColor = SKColors.Red,
        });
        GumService.Default.Root.Children.Add(renderTarget);

        surface.Canvas.Clear(SKColors.Black);
        GumService.Default.Draw();

        using SKImage image = surface.Snapshot();
        using SKBitmap bitmap = SKBitmap.FromImage(image);
        // Local (50, 10) turned 30 degrees counterclockwise about (60, 60).
        SKColor shaded = bitmap.GetPixel(108, 44);
        shaded.Red.ShouldBeGreaterThan((byte)50);
        Math.Abs(shaded.Red - shaded.Green).ShouldBeLessThan(20);
        Math.Abs(shaded.Red - shaded.Blue).ShouldBeLessThan(20);
    }

    [Fact]
    public void Draw_SourceShaderFile_GraysTheCompositedPixels_WhenResolverRegistered()
    {
        string shaderPath = WriteTempShader(GrayscaleSksl);
        try
        {
            // Stand-in for a consumer's resolver: compile the referenced .sksl file's text.
            CustomSetPropertyOnRenderable.RenderTargetEffectResolver = path =>
                SKRuntimeEffect.CreateShader(File.ReadAllText(path), out _);

            using SKSurface surface = SKSurface.Create(new SKImageInfo(64, 64));
            GumService.Default.Initialize(surface.Canvas, 64, 64);

            ContainerRuntime renderTarget = BuildRedRenderTarget();
            GumService.Default.Root.Children.Add(renderTarget);

            // The .sksl reference resolves through the string property path into RenderTargetEffect.
            renderTarget.SourceShaderFile = shaderPath;
            GumService.Default.Draw();

            using SKImage image = surface.Snapshot();
            using SKBitmap bitmap = SKBitmap.FromImage(image);
            SKColor center = bitmap.GetPixel(19, 19);
            Math.Abs(center.Red - center.Green).ShouldBeLessThan(20);
            Math.Abs(center.Red - center.Blue).ShouldBeLessThan(20);
        }
        finally
        {
            CustomSetPropertyOnRenderable.RenderTargetEffectResolver = SkSlRuntimeEffectLoader.Load;
            File.Delete(shaderPath);
        }
    }

    [Fact]
    public void Draw_SourceShaderFile_IsNoOp_WhenResolverIsCleared()
    {
        try
        {
            // Setting the resolver to null opts out of shader loading entirely.
            CustomSetPropertyOnRenderable.RenderTargetEffectResolver = null;

            using SKSurface surface = SKSurface.Create(new SKImageInfo(64, 64));
            GumService.Default.Initialize(surface.Canvas, 64, 64);

            ContainerRuntime renderTarget = BuildRedRenderTarget();
            GumService.Default.Root.Children.Add(renderTarget);

            // With no resolver the assignment is a graceful no-op (no crash); the container renders
            // unshaded, so the composited pixel stays red.
            renderTarget.SourceShaderFile = "resources/DoesNotMatter.sksl";
            GumService.Default.Draw();

            using SKImage image = surface.Snapshot();
            using SKBitmap bitmap = SKBitmap.FromImage(image);
            SKColor center = bitmap.GetPixel(19, 19);
            center.Red.ShouldBeGreaterThan((byte)200);
            ((int)center.Red - center.Green).ShouldBeGreaterThan(80);
        }
        finally
        {
            CustomSetPropertyOnRenderable.RenderTargetEffectResolver = SkSlRuntimeEffectLoader.Load;
        }
    }

    // No resolver is registered by the test: the built-in .sksl resolver is the default.
    [Fact]
    public void Draw_SourceShaderFile_CompilesSkslFile_WithTheDefaultResolver()
    {
        string shaderPath = WriteTempShader(GrayscaleSksl);
        try
        {
            using SKSurface surface = SKSurface.Create(new SKImageInfo(64, 64));
            GumService.Default.Initialize(surface.Canvas, 64, 64);

            ContainerRuntime renderTarget = BuildRedRenderTarget();
            GumService.Default.Root.Children.Add(renderTarget);

            renderTarget.SourceShaderFile = shaderPath;
            GumService.Default.Draw();

            using SKImage image = surface.Snapshot();
            using SKBitmap bitmap = SKBitmap.FromImage(image);
            SKColor center = bitmap.GetPixel(19, 19);
            Math.Abs(center.Red - center.Green).ShouldBeLessThan(20);
            Math.Abs(center.Red - center.Blue).ShouldBeLessThan(20);
        }
        finally
        {
            File.Delete(shaderPath);
        }
    }

    // Regression for #4001: the real SilkNetGum sample's RT Shader screen bakes a SpriteRuntime
    // (a real texture) into a render target, not a solid-fill RectangleRuntime. The existing
    // BuildRedRenderTarget tests above position the container near the origin (X=4, Y=4) with a
    // uniform-colored fill, which happened to mask a coordinate-mapping bug: CompositeRenderTarget
    // binds the baked image as the effect's "SpriteTexture" child via a plain `image.ToShader()` (no
    // local matrix), so the shader samples using raw absolute canvas coordinates instead of
    // translating into the baked image's own local (0,0) space. At a small offset the sampled
    // pixel merely landed a few pixels off but still inside the same solid-colored fill, so the
    // test still passed. A two-color, fully-opaque texture at a realistic offset exposes it: a
    // pixel that should read back as the texture's left half instead reads the clamped right edge.
    [Fact]
    public void Draw_RenderTargetEffect_WithSpriteTexture_SamplesBakedImageAtCorrectOffset()
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(256, 256));
        GumService.Default.Initialize(surface.Canvas, 256, 256);

        using SKBitmap texture = BuildTwoColorTexture();

        ContainerRuntime renderTarget = new()
        {
            X = 120,
            Y = 90,
            Width = 40,
            Height = 40,
            IsRenderTarget = true,
        };
        renderTarget.Children.Add(new SpriteRuntime
        {
            Texture = texture,
            WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute,
            HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute,
            Width = 40,
            Height = 40,
        });
        GumService.Default.Root.Children.Add(renderTarget);

        using SKRuntimeEffect effect = CompileGrayscaleEffect();
        renderTarget.RenderTargetEffect = effect;
        GumService.Default.Draw();

        using SKImage image = surface.Snapshot();
        using SKBitmap bitmap = SKBitmap.FromImage(image);

        // Absolute (130, 100) is local (10, 10) inside the render target -- solidly within the
        // texture's red left half. Correctly mapped, this reads back as red's grayscale luma
        // (~76); a coordinate-mapping bug instead reads the clamped-to-edge blue half (~29).
        SKColor pixel = bitmap.GetPixel(130, 100);
        Math.Abs(pixel.Red - pixel.Green).ShouldBeLessThan(20);
        Math.Abs(pixel.Red - pixel.Blue).ShouldBeLessThan(20);
        pixel.Red.ShouldBeGreaterThan((byte)60);
    }

    // Regression for #4001: the real SilkNetGum sample loads a .gumx project, so
    // FileManager.RelativeDirectory ends up pointing at the project's own directory (e.g.
    // ".../Content/GumProject/") rather than the app's working directory. A bare SourceShaderFile
    // path ("resources/Grayscale.sksl") that resolves fine relative to the working directory does
    // NOT resolve under that project directory, so AssignSourceShaderFileOnContainer's
    // RelativeDirectory-prefixed candidate misses -- and it never fell back to the original path,
    // so the resolver reported "not found" and the container silently rendered unshaded (the same
    // symptom as no resolver being registered at all). The existing
    // Draw_SourceShaderFile_GraysTheCompositedPixels_WhenResolverRegistered test uses an absolute
    // temp-file path, which bypasses the RelativeDirectory-prefixing branch entirely and so never
    // exercised this gap.
    [Fact]
    public void Draw_SourceShaderFile_FallsBackToOriginalPath_WhenRelativeDirectoryPrefixDoesNotExist()
    {
        string workingDirectory = Directory.GetCurrentDirectory();
        string shaderSubfolder = "ShaderFallbackTest_" + Guid.NewGuid().ToString("N");
        string shaderAbsolutePath = Path.Combine(workingDirectory, shaderSubfolder, "Grayscale.sksl");
        string bareRelativeValue = shaderSubfolder + "/Grayscale.sksl";

        // A project directory that does NOT contain the shader -- mirrors RelativeDirectory
        // pointing at the loaded .gumx's folder, distinct from the working directory the bare
        // path actually resolves against.
        string wrongRelativeDirectory = Path.Combine(workingDirectory, "ProjectTest_" + Guid.NewGuid().ToString("N"), "GumProject")
            + Path.DirectorySeparatorChar;

        string previousRelativeDirectory = ToolsUtilities.FileManager.RelativeDirectory;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(shaderAbsolutePath)!);
            File.WriteAllText(shaderAbsolutePath, GrayscaleSksl);

            ToolsUtilities.FileManager.RelativeDirectory = wrongRelativeDirectory;
            CustomSetPropertyOnRenderable.RenderTargetEffectResolver =
                path => File.Exists(path) ? SKRuntimeEffect.CreateShader(File.ReadAllText(path), out _) : null;

            using SKSurface surface = SKSurface.Create(new SKImageInfo(64, 64));
            GumService.Default.Initialize(surface.Canvas, 64, 64);

            ContainerRuntime renderTarget = BuildRedRenderTarget();
            GumService.Default.Root.Children.Add(renderTarget);

            renderTarget.SourceShaderFile = bareRelativeValue;
            GumService.Default.Draw();

            using SKImage image = surface.Snapshot();
            using SKBitmap bitmap = SKBitmap.FromImage(image);
            SKColor center = bitmap.GetPixel(19, 19);
            Math.Abs(center.Red - center.Green).ShouldBeLessThan(20);
            Math.Abs(center.Red - center.Blue).ShouldBeLessThan(20);
        }
        finally
        {
            CustomSetPropertyOnRenderable.RenderTargetEffectResolver = SkSlRuntimeEffectLoader.Load;
            ToolsUtilities.FileManager.RelativeDirectory = previousRelativeDirectory;
            File.Delete(shaderAbsolutePath);
            Directory.Delete(Path.GetDirectoryName(shaderAbsolutePath)!);
        }
    }

    // #5221: a shader packed in a .gumpkg bundle exists only behind FileManager.CustomGetStreamFromFile.
    // The project-relative candidate must still be chosen, or the resolver gets a bare path that
    // no longer points into the project.
    [Fact]
    public void SourceShaderFile_PassesProjectRelativePathToResolver_WhenShaderIsOnlyReachableThroughTheStreamHook()
    {
        string projectDirectory = Path.Combine(Path.GetTempPath(), "HookShaderTest_" + Guid.NewGuid().ToString("N"))
            + Path.DirectorySeparatorChar;
        string expectedPath = projectDirectory + "Grayscale.sksl";
        string previousRelativeDirectory = ToolsUtilities.FileManager.RelativeDirectory;
        Func<string, Stream>? previousHook = ToolsUtilities.FileManager.CustomGetStreamFromFile;
        string? resolvedPath = null;
        try
        {
            ToolsUtilities.FileManager.RelativeDirectory = projectDirectory;
            ToolsUtilities.FileManager.CustomGetStreamFromFile = requestedPath =>
                requestedPath == expectedPath
                    ? new MemoryStream(System.Text.Encoding.UTF8.GetBytes(GrayscaleSksl))
                    : throw new FileNotFoundException(requestedPath, requestedPath);
            CustomSetPropertyOnRenderable.RenderTargetEffectResolver = path =>
            {
                resolvedPath = path;
                return SKRuntimeEffect.CreateShader(GrayscaleSksl, out _);
            };
            ContainerRuntime container = new() { IsRenderTarget = true };

            container.SourceShaderFile = "Grayscale.sksl";

            resolvedPath.ShouldBe(expectedPath);
        }
        finally
        {
            CustomSetPropertyOnRenderable.RenderTargetEffectResolver = SkSlRuntimeEffectLoader.Load;
            ToolsUtilities.FileManager.CustomGetStreamFromFile = previousHook;
            ToolsUtilities.FileManager.RelativeDirectory = previousRelativeDirectory;
        }
    }

    private static SKBitmap BuildTwoColorTexture()
    {
        SKBitmap bitmap = new(40, 40);
        using (SKCanvas canvas = new(bitmap))
        {
            canvas.Clear(SKColors.Red);
            canvas.DrawRect(new SKRect(20, 0, 40, 40), new SKPaint { Color = SKColors.Blue });
        }
        return bitmap;
    }

    [Fact]
    public void SourceShaderFile_CompilesOnce_WhenReferencedByMultipleContainers()
    {
        string shaderPath = WriteTempShader(GrayscaleSksl);
        int invocationCount = 0;
        try
        {
            CustomSetPropertyOnRenderable.RenderTargetEffectResolver = path =>
            {
                invocationCount++;
                return SKRuntimeEffect.CreateShader(File.ReadAllText(path), out _);
            };

            ContainerRuntime first = new() { IsRenderTarget = true };
            first.SourceShaderFile = shaderPath;

            ContainerRuntime second = new() { IsRenderTarget = true };
            second.SourceShaderFile = shaderPath;

            // The second container referencing the same .sksl must hit the LoaderManager cache.
            invocationCount.ShouldBe(1);
        }
        finally
        {
            CustomSetPropertyOnRenderable.RenderTargetEffectResolver = SkSlRuntimeEffectLoader.Load;
            File.Delete(shaderPath);
        }
    }

    [Fact]
    public void SourceShaderFile_RaisesPropertyAssignmentError_WhenResolverFailsAndConsumingSilently()
    {
        MissingFileBehavior previousBehavior = GraphicalUiElement.MissingFileBehavior;
        string? reportedError = null;
        Action<string> handler = message => reportedError = message;
        try
        {
            GraphicalUiElement.MissingFileBehavior = MissingFileBehavior.ConsumeSilently;
            CustomSetPropertyOnRenderable.PropertyAssignmentError += handler;
            // Resolver registered but unable to produce an effect (missing .sksl / compile failure).
            CustomSetPropertyOnRenderable.RenderTargetEffectResolver = _ => null;

            ContainerRuntime container = new() { IsRenderTarget = true };

            // ConsumeSilently must not throw; it reports through PropertyAssignmentError instead.
            container.SourceShaderFile = "resources/Missing.sksl";

            reportedError.ShouldNotBeNull();
        }
        finally
        {
            CustomSetPropertyOnRenderable.PropertyAssignmentError -= handler;
            CustomSetPropertyOnRenderable.RenderTargetEffectResolver = SkSlRuntimeEffectLoader.Load;
            GraphicalUiElement.MissingFileBehavior = previousBehavior;
        }
    }

    [Fact]
    public void SourceShaderFile_Throws_WhenResolverFailsAndMissingFileBehaviorIsThrow()
    {
        MissingFileBehavior previousBehavior = GraphicalUiElement.MissingFileBehavior;
        try
        {
            GraphicalUiElement.MissingFileBehavior = MissingFileBehavior.ThrowException;
            CustomSetPropertyOnRenderable.RenderTargetEffectResolver = _ => null;

            ContainerRuntime container = new() { IsRenderTarget = true };

            Should.Throw<FileNotFoundException>(() => container.SourceShaderFile = "resources/Missing.sksl");
        }
        finally
        {
            CustomSetPropertyOnRenderable.RenderTargetEffectResolver = SkSlRuntimeEffectLoader.Load;
            GraphicalUiElement.MissingFileBehavior = previousBehavior;
        }
    }

    // ShadowDusk converts a shader that reads the sprite's vertex color (COLOR0) into a
    // `uniform vec4 ShadowDusk_Color` that SkiaGum must set; an unset uniform reads as zero, which
    // would turn the whole container transparent black.
    [Fact]
    public void Draw_EffectDeclaringShadowDuskColor_TintsWithWhite()
    {
        const string tintSksl = @"
uniform shader SpriteTexture;
uniform vec4 ShadowDusk_Color;
half4 main(float2 coord) {
    return half4(SpriteTexture.eval(coord) * ShadowDusk_Color);
}
";
        using SKSurface surface = SKSurface.Create(new SKImageInfo(64, 64));
        GumService.Default.Initialize(surface.Canvas, 64, 64);

        ContainerRuntime renderTarget = BuildRedRenderTarget();
        GumService.Default.Root.Children.Add(renderTarget);

        using SKRuntimeEffect effect = SKRuntimeEffect.CreateShader(tintSksl, out string errors);
        string.IsNullOrEmpty(errors).ShouldBeTrue(errors);
        renderTarget.RenderTargetEffect = effect;
        GumService.Default.Draw();

        using SKImage image = surface.Snapshot();
        using SKBitmap bitmap = SKBitmap.FromImage(image);
        SKColor center = bitmap.GetPixel(19, 19);
        center.Red.ShouldBeGreaterThan((byte)200);
        center.Alpha.ShouldBe((byte)255);
    }

    // A converted shader that does UV arithmetic reads `uniform vec2 ShadowDusk_Resolution`: the
    // pixel size of the element being drawn, which for a render-target container is its own size.
    [Fact]
    public void Draw_EffectDeclaringShadowDuskResolution_ReceivesContainerSize()
    {
        const string resolutionSksl = @"
uniform shader SpriteTexture;
uniform vec2 ShadowDusk_Resolution;
half4 main(float2 coord) {
    return half4(ShadowDusk_Resolution.x / 100.0, ShadowDusk_Resolution.y / 200.0, 0, 1);
}
";
        using SKSurface surface = SKSurface.Create(new SKImageInfo(64, 64));
        GumService.Default.Initialize(surface.Canvas, 64, 64);

        ContainerRuntime renderTarget = BuildRedRenderTarget();
        GumService.Default.Root.Children.Add(renderTarget);

        using SKRuntimeEffect effect = SKRuntimeEffect.CreateShader(resolutionSksl, out string errors);
        string.IsNullOrEmpty(errors).ShouldBeTrue(errors);
        renderTarget.RenderTargetEffect = effect;
        GumService.Default.Draw();

        using SKImage image = surface.Snapshot();
        using SKBitmap bitmap = SKBitmap.FromImage(image);
        SKColor center = bitmap.GetPixel(19, 19);

        // The container is 40 x 40, so red reads 40/100 and green reads 40/200.
        Math.Abs(center.Red - 102).ShouldBeLessThan(4);
        Math.Abs(center.Green - 51).ShouldBeLessThan(4);
    }

    private static string WriteTempShader(string source)
    {
        string path = Path.Combine(Path.GetTempPath(), "GumSkiaShaderTest_" + Guid.NewGuid().ToString("N") + ".sksl");
        File.WriteAllText(path, source);
        return path;
    }
}
