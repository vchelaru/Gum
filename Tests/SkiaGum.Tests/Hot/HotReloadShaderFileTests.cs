using System;
using System.Collections.Generic;
using System.IO;
using Gum;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary.Content;
using Shouldly;
using SkiaGum.Content;
using SkiaSharp;
using Xunit;

namespace SkiaGum.Tests.Hot;

/// <summary>
/// A changed shader file is compiled again by hot reload on Skia. A save that does not compile must not
/// end the game (#8979): it is reported, the container keeps the last effect that loaded, and the next
/// good save applies.
/// </summary>
public class HotReloadShaderFileTests : IDisposable
{
    private const string GraySlang = @"
Texture2D SpriteTexture;
SamplerState SpriteTextureSampler;

struct FragmentInput
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
    float2 UV : TEXCOORD0;
};

[shader(""fragment"")]
float4 MainPS(FragmentInput input) : COLOR0
{
    float4 color = SpriteTexture.Sample(SpriteTextureSampler, input.UV);
    return float4(1.0, 0.0, 0, color.a);
}
";

    private const string GraySksl = @"
uniform shader SpriteTexture;
half4 main(float2 coord) {
    return SpriteTexture.eval(coord);
}
";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "SkiaHotReloadShaderFileTests_" + Path.GetRandomFileName());
    private readonly bool _previousCacheTextures = LoaderManager.Self.CacheTextures;
    private readonly MissingFileBehavior? _previousMissingFileBehavior = GraphicalUiElement.AssignedMissingFileBehavior;
    private readonly List<HotReloadResult> _results = new List<HotReloadResult>();
    private readonly GumHotReloadManager _manager;
    private DateTime _now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public HotReloadShaderFileTests()
    {
        Directory.CreateDirectory(_directory);
        string gumxPath = Path.Combine(_directory, "Proj.gumx");
        new Gum.DataTypes.GumProjectSave().Save(gumxPath, saveElements: false);

        GraphicalUiElement.SetPropertyOnRenderable = CustomSetPropertyOnRenderable.SetPropertyOnRenderable;
        LoaderManager.Self.CacheTextures = true;
        // What every runtime's Initialize sets.
        GraphicalUiElement.MissingFileBehavior = MissingFileBehavior.ThrowException;

        _manager = new GumHotReloadManager(_ => { }, GumAnimationLoader.LoadAnimationsFromProvider,
            path => LoaderManager.Self.Dispose(path), () => _now);
        _manager.ReloadFinished += _results.Add;
        _manager.Start(gumxPath);
        _manager.Stop();
    }

    public void Dispose()
    {
        CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver = SkSlRuntimeEffectLoader.Load;
        GraphicalUiElement.AssignedMissingFileBehavior = _previousMissingFileBehavior;
        ShaderIncludeTracker.Clear();
        LoaderManager.Self.DisposeAndClear();
        LoaderManager.Self.CacheTextures = _previousCacheTextures;
        try { Directory.Delete(_directory, recursive: true); } catch { /* best-effort */ }
    }

    private string Write(string name, string content)
    {
        string path = Path.Combine(_directory, name);
        File.WriteAllText(path, content);
        return path;
    }

    private static ContainerRuntime ShadedContainer(string shaderPath) => new ContainerRuntime
    {
        IsRenderTarget = true,
        SourceShaderFile = shaderPath,
    };

    private static object? EffectOf(ContainerRuntime container) =>
        ((RenderingLibrary.Graphics.InvisibleRenderable)container.RenderableComponent!).RenderTargetEffect;

    private void ChangeAndUpdate(string path, ContainerRuntime container)
    {
        _manager.NotifyFileChanged(path);
        _now = _now.AddMilliseconds(300);
        _manager.Update(new GraphicalUiElement[] { container });
    }

    private HotReloadIssue LastFailure()
    {
        HotReloadIssue issue = _results[^1].Issues.ShouldHaveSingleItem();
        issue.Kind.ShouldBe(HotReloadIssueKind.ReloadFailed);
        return issue;
    }

    // The reported repro: a .slang compiled by ShadowDusk is saved with a syntax error, then fixed.
    [Fact]
    public void Update_KeepsTheLastGoodEffect_WhenASlangSaveDoesNotCompile_AndAppliesTheFixedSave()
    {
        GumService.Default.UseShadowDusk();
        string shaderPath = Write("test.slang", GraySlang);
        ContainerRuntime container = ShadedContainer(shaderPath);
        object good = EffectOf(container).ShouldBeOfType<SKRuntimeEffect>();

        File.WriteAllText(shaderPath, GraySlang.Replace("0.0, 0, color.a", "0..0, 0, color.a"));
        Should.NotThrow(() => ChangeAndUpdate(shaderPath, container));

        LastFailure().Message.ShouldContain("test.slang");
        EffectOf(container).ShouldBeSameAs(good);

        File.WriteAllText(shaderPath, GraySlang);
        ChangeAndUpdate(shaderPath, container);

        _results[^1].IsClean.ShouldBeTrue();
        EffectOf(container).ShouldBeOfType<SKRuntimeEffect>().ShouldNotBeSameAs(good);
    }

    [Theory]
    [InlineData("uniform shader SpriteTexture; half4 main(float2 coord) { return SpriteTexture.eval(coord) }")]
    [InlineData("")]
    [InlineData("\0\u0001ÿþ garbage")]
    public void Update_ReportsInsteadOfThrowing_WhenAnSkslSaveDoesNotCompile(string content)
    {
        string shaderPath = Write("effect.sksl", GraySksl);
        ContainerRuntime container = ShadedContainer(shaderPath);
        object good = EffectOf(container).ShouldBeOfType<SKRuntimeEffect>();
        File.WriteAllText(shaderPath, content);

        Should.NotThrow(() => ChangeAndUpdate(shaderPath, container));

        LastFailure().Message.ShouldContain("effect.sksl");
        EffectOf(container).ShouldBeSameAs(good);
    }

    [Fact]
    public void Update_ReportsInsteadOfThrowing_WhenTheShaderFileIsDeleted()
    {
        string shaderPath = Write("effect.sksl", GraySksl);
        ContainerRuntime container = ShadedContainer(shaderPath);
        object good = EffectOf(container)!;
        File.Delete(shaderPath);

        Should.NotThrow(() => ChangeAndUpdate(shaderPath, container));

        LastFailure().Message.ShouldContain("effect.sksl");
        EffectOf(container).ShouldBeSameAs(good);
    }

    [Theory]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(NotSupportedException))]
    [InlineData(typeof(ArgumentException))]
    public void Update_ReportsInsteadOfThrowing_WhateverTheResolverThrows(Type exceptionType)
    {
        string shaderPath = Write("effect.sksl", GraySksl);
        ContainerRuntime container = ShadedContainer(shaderPath);
        object good = EffectOf(container)!;
        CustomSetPropertyOnRenderable.RenderTargetEffectResolver = _ =>
            throw (Exception)Activator.CreateInstance(exceptionType, "resolver boom")!;

        Should.NotThrow(() => ChangeAndUpdate(shaderPath, container));

        LastFailure().Message.ShouldContain("resolver boom");
        EffectOf(container).ShouldBeSameAs(good);
    }

    // Skia's null resolver is an opt-out (#3998): nothing is compiled and nothing fails.
    [Fact]
    public void Update_LeavesTheEffectAndReportsNothing_WhenTheResolverWasClearedAfterLoad()
    {
        string shaderPath = Write("effect.sksl", GraySksl);
        ContainerRuntime container = ShadedContainer(shaderPath);
        object good = EffectOf(container)!;
        CustomSetPropertyOnRenderable.RenderTargetEffectResolver = null;

        Should.NotThrow(() => ChangeAndUpdate(shaderPath, container));

        EffectOf(container).ShouldBeSameAs(good);
        _results.ShouldAllBe(result => result.IsClean);
    }
}
