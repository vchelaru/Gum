using Gum;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary.Content;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace MonoGameGum.Tests.Hot;

/// <summary>
/// A container's SourceShaderFile is re-assigned when the file it points at changes (#7034). The
/// rule is "a file an element references changed", not a list of extensions, so any extension works
/// and no project reload or tree rebuild happens.
/// </summary>
public class HotReloadShaderFileTests : BaseTestClass
{
    private sealed class FakeEffect : IDisposable
    {
        public bool IsDisposed;
        public void Dispose() => IsDisposed = true;
    }

    private sealed class Harness : IDisposable
    {
        public string Directory = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(), "HotReloadShaderFileTests_" + System.IO.Path.GetRandomFileName());
        public DateTime Now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        public int ProjectReloadCount;
        public List<string> Sequence = new List<string>();
        public int ResolveCount;
        public List<FakeEffect> Effects = new List<FakeEffect>();
        public GumHotReloadManager Manager;
        public string GumxPath = "";
        public List<HotReloadResult> Results = new List<HotReloadResult>();
        // Thrown by the next resolves instead of compiling, as many times as FailCount says.
        public Exception? FailWith;
        public int FailCount = int.MaxValue;
        private readonly bool _previousCacheTextures = LoaderManager.Self.CacheTextures;
        private readonly MissingFileBehavior? _previousMissingFileBehavior = GraphicalUiElement.AssignedMissingFileBehavior;

        public Harness()
        {
            System.IO.Directory.CreateDirectory(Directory);
            string gumxPath = System.IO.Path.Combine(Directory, "Proj.gumx");
            new Gum.DataTypes.GumProjectSave().Save(gumxPath, saveElements: false);

            LoaderManager.Self.CacheTextures = true;
            // What every runtime's Initialize sets.
            GraphicalUiElement.MissingFileBehavior = MissingFileBehavior.ThrowException;
            Gum.Wireframe.CustomSetPropertyOnRenderable.RenderTargetEffectResolver = path =>
            {
                ResolveCount++;
                Sequence.Add("resolve");
                if (FailWith != null && FailCount > 0)
                {
                    FailCount--;
                    throw FailWith;
                }
                // Compiles only the text "shader", the way a real compiler rejects anything else.
                if (File.ReadAllText(path) != "shader")
                {
                    throw new InvalidOperationException($"Could not compile {path}: expected ')'");
                }
                FakeEffect effect = new FakeEffect();
                Effects.Add(effect);
                return effect;
            };

            Manager = new GumHotReloadManager(
                _ => { ProjectReloadCount++; Sequence.Add("reload"); },
                GumAnimationLoader.LoadAnimationsFromProvider,
                path => LoaderManager.Self.Dispose(path),
                () => Now);
            Manager.ReloadFinished += Results.Add;
            GumxPath = gumxPath;
            Manager.Start(gumxPath);
            Manager.Stop();
        }

        public string WriteFile(string name, string content = "shader")
        {
            string path = System.IO.Path.Combine(Directory, name);
            File.WriteAllText(path, content);
            return path;
        }

        public ContainerRuntime ShadedContainer(string shaderPath)
        {
            ContainerRuntime container = new ContainerRuntime();
            container.IsRenderTarget = true;
            container.SourceShaderFile = shaderPath;
            return container;
        }

        public HotReloadIssue SingleFailure()
        {
            HotReloadResult result = Results.ShouldHaveSingleItem();
            HotReloadIssue issue = result.Issues.ShouldHaveSingleItem();
            issue.Kind.ShouldBe(HotReloadIssueKind.ReloadFailed);
            return issue;
        }

        public void ChangeAndUpdate(string path, params GraphicalUiElement[] roots)
        {
            Manager.NotifyFileChanged(path);
            Now = Now.AddMilliseconds(300);
            Manager.Update(roots);
        }

        public void Dispose()
        {
            Gum.Wireframe.CustomSetPropertyOnRenderable.RenderTargetEffectResolver = null;
            GraphicalUiElement.AssignedMissingFileBehavior = _previousMissingFileBehavior;
            ShaderIncludeTracker.Clear();
            LoaderManager.Self.DisposeAndClear();
            LoaderManager.Self.CacheTextures = _previousCacheTextures;
            try { System.IO.Directory.Delete(Directory, recursive: true); } catch { /* best-effort */ }
        }
    }

    [Theory]
    [InlineData("effect.fx")]
    [InlineData("effect.slang")]
    [InlineData("effect.customshader")]
    public void Update_ReassignsSourceShaderFile_WhenTheReferencedFileChanges(string fileName)
    {
        using Harness harness = new Harness();
        string shaderPath = harness.WriteFile(fileName);

        ContainerRuntime container = new ContainerRuntime();
        container.IsRenderTarget = true;
        container.SourceShaderFile = shaderPath;
        harness.ResolveCount.ShouldBe(1);

        harness.ChangeAndUpdate(shaderPath, container);

        harness.ResolveCount.ShouldBe(2);
    }

    [Fact]
    public void Update_GivesTheContainerTheFreshlyResolvedEffect_AndDisposesTheStaleOne()
    {
        using Harness harness = new Harness();
        string shaderPath = harness.WriteFile("effect.fx");

        ContainerRuntime child = new ContainerRuntime();
        child.IsRenderTarget = true;
        child.SourceShaderFile = shaderPath;
        ContainerRuntime root = new ContainerRuntime();
        root.AddChild(child);

        harness.ChangeAndUpdate(shaderPath, root);

        FakeEffect assigned = (FakeEffect)((RenderingLibrary.Graphics.InvisibleRenderable)child.RenderableComponent)
            .RenderTargetEffect!;
        assigned.ShouldBeSameAs(harness.Effects[1]);
        harness.Effects[0].IsDisposed.ShouldBeTrue();
        harness.ProjectReloadCount.ShouldBe(0, "no project reload is needed for a shader edit");
    }

    [Fact]
    public void Update_LeavesContainersAlone_WhenAnUnreferencedFileChanges()
    {
        using Harness harness = new Harness();
        string shaderPath = harness.WriteFile("effect.fx");
        string otherPath = harness.WriteFile("other.fx");

        ContainerRuntime container = new ContainerRuntime();
        container.IsRenderTarget = true;
        container.SourceShaderFile = shaderPath;

        harness.ChangeAndUpdate(otherPath, container);

        harness.ResolveCount.ShouldBe(1);
        harness.Effects[0].IsDisposed.ShouldBeFalse();
        harness.ProjectReloadCount.ShouldBe(0);
    }

    [Fact]
    public void Update_ReassignsOnlyContainersUsingTheChangedFile()
    {
        using Harness harness = new Harness();
        string firstPath = harness.WriteFile("first.fx");
        string secondPath = harness.WriteFile("second.fx");

        ContainerRuntime first = new ContainerRuntime();
        first.IsRenderTarget = true;
        first.SourceShaderFile = firstPath;
        ContainerRuntime second = new ContainerRuntime();
        second.IsRenderTarget = true;
        second.SourceShaderFile = secondPath;

        harness.ChangeAndUpdate(firstPath, first, second);

        harness.ResolveCount.ShouldBe(3);
        harness.Effects[1].IsDisposed.ShouldBeFalse();
    }

    [Fact]
    public void Update_StillReloadsAfterTheDebounce_WhenAnUnrelatedFileChangesInTheMeantime()
    {
        using Harness harness = new Harness();

        harness.Manager.NotifyFileChanged(harness.GumxPath);
        harness.Now = harness.Now.AddMilliseconds(150);
        harness.Manager.NotifyFileChanged(Path.Combine(harness.Directory, "editor-swap.tmp"));
        harness.Now = harness.Now.AddMilliseconds(60);
        harness.Manager.Update(Array.Empty<GraphicalUiElement>());

        harness.ProjectReloadCount.ShouldBe(1, "the project change is 210 ms old; the temp file must not restart its debounce");
    }

    [Fact]
    public void Update_ReassignsShadersThenReloads_WhenAProjectFileAndAShaderChangeInOneBurst()
    {
        using Harness harness = new Harness();
        string shaderPath = harness.WriteFile("effect.fx");

        ContainerRuntime container = new ContainerRuntime();
        container.IsRenderTarget = true;
        container.SourceShaderFile = shaderPath;
        harness.Sequence.Clear();

        harness.Manager.NotifyFileChanged(Path.Combine(harness.Directory, "Screen.gusx"));
        harness.Manager.NotifyFileChanged(shaderPath);
        harness.Now = harness.Now.AddMilliseconds(300);
        harness.Manager.Update(new GraphicalUiElement[] { container });

        harness.Sequence.ShouldBe(new[] { "resolve", "reload" });
    }

    [Fact]
    public void Update_ReassignsSourceShaderFile_WhenAFileTheShaderIncludesChanges()
    {
        using Harness harness = new Harness();
        string shaderPath = harness.WriteFile("effect.fx");
        string includePath = harness.WriteFile("common.fxh");
        ShaderIncludeTracker.Record(shaderPath, new[] { includePath });

        ContainerRuntime container = new ContainerRuntime();
        container.IsRenderTarget = true;
        container.SourceShaderFile = shaderPath;

        harness.ChangeAndUpdate(includePath, container);

        harness.ResolveCount.ShouldBe(2);
        harness.Effects[0].IsDisposed.ShouldBeTrue();
        harness.ProjectReloadCount.ShouldBe(0);
    }

    [Fact]
    public void Update_LeavesContainersAlone_WhenAnIncludeOfAnotherShaderChanges()
    {
        using Harness harness = new Harness();
        string shaderPath = harness.WriteFile("effect.fx");
        string otherShaderPath = harness.WriteFile("other.fx");
        string includePath = harness.WriteFile("common.fxh");
        ShaderIncludeTracker.Record(otherShaderPath, new[] { includePath });

        ContainerRuntime container = new ContainerRuntime();
        container.IsRenderTarget = true;
        container.SourceShaderFile = shaderPath;

        harness.ChangeAndUpdate(includePath, container);

        harness.ResolveCount.ShouldBe(1);
    }

    [Fact]
    public void Update_LeavesContainersAlone_WhenAnIncludeThatWasRecordedBeforeTheLatestCompileChanges()
    {
        using Harness harness = new Harness();
        string shaderPath = harness.WriteFile("effect.fx");
        string oldInclude = harness.WriteFile("old.fxh");
        ShaderIncludeTracker.Record(shaderPath, new[] { oldInclude });
        ShaderIncludeTracker.Record(shaderPath, new[] { harness.WriteFile("new.fxh") });

        ContainerRuntime container = new ContainerRuntime();
        container.IsRenderTarget = true;
        container.SourceShaderFile = shaderPath;

        harness.ChangeAndUpdate(oldInclude, container);

        harness.ResolveCount.ShouldBe(1);
    }

    private static object? EffectOf(ContainerRuntime container) =>
        ((RenderingLibrary.Graphics.InvisibleRenderable)container.RenderableComponent!).RenderTargetEffect;

    // #8979: a save that does not compile must not end the game; it is a hot reload issue.
    [Theory]
    [InlineData("float4 MainPS() : COLOR0 { return float4(1.0, 0..0, 0, 1); }")]
    [InlineData("")]
    [InlineData("\0\u0001ÿþ garbage")]
    public void Update_ReportsTheFileInsteadOfThrowing_WhenTheChangedShaderDoesNotCompile(string content)
    {
        using Harness harness = new Harness();
        string shaderPath = harness.WriteFile("effect.slang");
        ContainerRuntime container = harness.ShadedContainer(shaderPath);
        File.WriteAllText(shaderPath, content);

        Should.NotThrow(() => harness.ChangeAndUpdate(shaderPath, container));

        harness.SingleFailure().Message.ShouldContain("effect.slang");
    }

    [Fact]
    public void Update_PrintsTheFileAndTheCompilerError_WhenTheChangedShaderDoesNotCompile()
    {
        using Harness harness = new Harness();
        string shaderPath = harness.WriteFile("effect.slang");
        ContainerRuntime container = harness.ShadedContainer(shaderPath);
        File.WriteAllText(shaderPath, "broken");
        TextWriter originalError = Console.Error;
        StringWriter captured = new StringWriter();
        Console.SetError(captured);
        try
        {
            harness.ChangeAndUpdate(shaderPath, container);
        }
        finally
        {
            Console.SetError(originalError);
        }

        // The message spans lines; the "[Gum] " prefix starts its first one.
        string output = captured.ToString();
        int start = output.IndexOf("[Gum] Hot reload could not load the changed shader", StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, output);
        string printed = output.Substring(start);
        printed.Split('\n')[0].ShouldContain("effect.slang");
        printed.ShouldContain("expected ')'");
    }

    [Theory]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(NotSupportedException))]
    [InlineData(typeof(ArgumentException))]
    [InlineData(typeof(IOException))]
    public void Update_ReportsInsteadOfThrowing_WhateverTheResolverThrows(Type exceptionType)
    {
        using Harness harness = new Harness();
        string shaderPath = harness.WriteFile("effect.fx");
        ContainerRuntime container = harness.ShadedContainer(shaderPath);
        harness.FailWith = (Exception)Activator.CreateInstance(exceptionType, "resolver boom")!;

        Should.NotThrow(() => harness.ChangeAndUpdate(shaderPath, container));

        harness.SingleFailure().Message.ShouldContain("resolver boom");
        EffectOf(container).ShouldBeSameAs(harness.Effects[0]);
    }

    [Fact]
    public void Update_KeepsTheLastGoodEffectUndisposedAndCached_WhenTheChangedShaderDoesNotCompile()
    {
        using Harness harness = new Harness();
        string shaderPath = harness.WriteFile("effect.fx");
        ContainerRuntime container = harness.ShadedContainer(shaderPath);
        File.WriteAllText(shaderPath, "broken");

        harness.ChangeAndUpdate(shaderPath, container);

        EffectOf(container).ShouldBeSameAs(harness.Effects[0]);
        harness.Effects[0].IsDisposed.ShouldBeFalse();
        LoaderManager.Self.GetDisposable(shaderPath).ShouldBeSameAs(harness.Effects[0],
            "a container assigned the file later gets the last good effect too");
    }

    [Fact]
    public void Update_AppliesTheFixedShader_WhenTheFileIsSavedAgainAfterAFailedSave()
    {
        using Harness harness = new Harness();
        string shaderPath = harness.WriteFile("effect.fx");
        ContainerRuntime container = harness.ShadedContainer(shaderPath);
        File.WriteAllText(shaderPath, "broken");
        harness.ChangeAndUpdate(shaderPath, container);

        File.WriteAllText(shaderPath, "shader");
        harness.ChangeAndUpdate(shaderPath, container);

        EffectOf(container).ShouldBeSameAs(harness.Effects[1]);
        harness.Effects[0].IsDisposed.ShouldBeTrue();
        harness.Results.Count.ShouldBe(2);
        harness.Results[1].IsClean.ShouldBeTrue();
    }

    [Fact]
    public void Update_KeepsReportingAndKeepsTheEffect_WhenTwoSavesInARowDoNotCompile()
    {
        using Harness harness = new Harness();
        string shaderPath = harness.WriteFile("effect.fx");
        ContainerRuntime container = harness.ShadedContainer(shaderPath);

        File.WriteAllText(shaderPath, "broken");
        harness.ChangeAndUpdate(shaderPath, container);
        File.WriteAllText(shaderPath, "still broken");
        harness.ChangeAndUpdate(shaderPath, container);

        harness.Results.Count.ShouldBe(2);
        harness.Results[1].Issues.ShouldHaveSingleItem().Kind.ShouldBe(HotReloadIssueKind.ReloadFailed);
        EffectOf(container).ShouldBeSameAs(harness.Effects[0]);
        harness.Effects[0].IsDisposed.ShouldBeFalse();
    }

    [Fact]
    public void Update_KeepsTheEffectAndReports_WhenTheShaderFileIsDeleted()
    {
        using Harness harness = new Harness();
        string shaderPath = harness.WriteFile("effect.fx");
        ContainerRuntime container = harness.ShadedContainer(shaderPath);
        File.Delete(shaderPath);

        Should.NotThrow(() => harness.ChangeAndUpdate(shaderPath, container));

        harness.SingleFailure().Message.ShouldContain("effect.fx");
        EffectOf(container).ShouldBeSameAs(harness.Effects[0]);
    }

    [Fact]
    public void Update_AppliesTheShader_WhenAFileRenamedAwayIsRenamedBack()
    {
        using Harness harness = new Harness();
        string shaderPath = harness.WriteFile("effect.fx");
        string movedPath = Path.Combine(harness.Directory, "moved.fx");
        ContainerRuntime container = harness.ShadedContainer(shaderPath);
        File.Move(shaderPath, movedPath);
        harness.ChangeAndUpdate(shaderPath, container);

        File.Move(movedPath, shaderPath);
        harness.ChangeAndUpdate(shaderPath, container);

        EffectOf(container).ShouldBeSameAs(harness.Effects[1]);
    }

    [Fact]
    public void Update_ReportsAndAppliesOnTheNextSave_WhenTheShaderFileIsLockedByTheEditor()
    {
        using Harness harness = new Harness();
        string shaderPath = harness.WriteFile("effect.fx");
        ContainerRuntime container = harness.ShadedContainer(shaderPath);
        using (FileStream locked = new FileStream(shaderPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Should.NotThrow(() => harness.ChangeAndUpdate(shaderPath, container));
        }
        EffectOf(container).ShouldBeSameAs(harness.Effects[0]);

        harness.ChangeAndUpdate(shaderPath, container);

        EffectOf(container).ShouldBeSameAs(harness.Effects[1]);
    }

    [Fact]
    public void Update_ReportsASharedShaderOnce_AndEveryContainerKeepsTheLastGoodEffect()
    {
        using Harness harness = new Harness();
        string shaderPath = harness.WriteFile("effect.fx");
        ContainerRuntime first = harness.ShadedContainer(shaderPath);
        ContainerRuntime second = harness.ShadedContainer(shaderPath);
        harness.Effects.Count.ShouldBe(1, "the second container gets the cached effect");
        File.WriteAllText(shaderPath, "broken");

        harness.ChangeAndUpdate(shaderPath, first, second);

        harness.SingleFailure();
        EffectOf(first).ShouldBeSameAs(harness.Effects[0]);
        EffectOf(second).ShouldBeSameAs(harness.Effects[0]);
    }

    [Fact]
    public void Update_StillAppliesAnotherChangedShader_WhenOneShaderInTheBurstFails()
    {
        using Harness harness = new Harness();
        string brokenPath = harness.WriteFile("broken.fx");
        string goodPath = harness.WriteFile("good.fx");
        ContainerRuntime broken = harness.ShadedContainer(brokenPath);
        ContainerRuntime good = harness.ShadedContainer(goodPath);
        File.WriteAllText(brokenPath, "broken");

        harness.Manager.NotifyFileChanged(brokenPath);
        harness.Manager.NotifyFileChanged(goodPath);
        harness.Now = harness.Now.AddMilliseconds(300);
        harness.Manager.Update(new GraphicalUiElement[] { broken, good });

        EffectOf(good).ShouldBeSameAs(harness.Effects[2]);
        EffectOf(broken).ShouldBeSameAs(harness.Effects[0]);
        harness.SingleFailure().Message.ShouldContain("broken.fx");
    }

    [Fact]
    public void Update_GivesTheOtherContainerTheNewEffect_WhenOnlyOneReapplyOfASharedShaderFails()
    {
        using Harness harness = new Harness();
        string shaderPath = harness.WriteFile("effect.fx");
        ContainerRuntime first = harness.ShadedContainer(shaderPath);
        ContainerRuntime second = harness.ShadedContainer(shaderPath);
        harness.FailWith = new InvalidOperationException("device lost");
        harness.FailCount = 1;

        harness.ChangeAndUpdate(shaderPath, first, second);

        EffectOf(first).ShouldBeSameAs(harness.Effects[0]);
        EffectOf(second).ShouldBeSameAs(harness.Effects[1]);
        harness.Effects[0].IsDisposed.ShouldBeFalse("the first container still draws with it");
    }

    [Fact]
    public void Update_DisposesAnEffectOnlyAFailedContainerKept_OnceALaterSaveMovesItOff()
    {
        using Harness harness = new Harness();
        string shaderPath = harness.WriteFile("effect.fx");
        ContainerRuntime first = harness.ShadedContainer(shaderPath);
        ContainerRuntime second = harness.ShadedContainer(shaderPath);
        harness.FailWith = new InvalidOperationException("device lost");
        harness.FailCount = 1;
        harness.ChangeAndUpdate(shaderPath, first, second);

        harness.ChangeAndUpdate(shaderPath, first, second);

        EffectOf(first).ShouldNotBeSameAs(harness.Effects[0]);
        harness.Effects[0].IsDisposed.ShouldBeTrue("no container draws with it anymore");
    }

    [Fact]
    public void Update_ReportsInsteadOfThrowing_WhenTheResolverWasRemovedAfterLoad()
    {
        using Harness harness = new Harness();
        string shaderPath = harness.WriteFile("effect.fx");
        ContainerRuntime container = harness.ShadedContainer(shaderPath);
        Gum.Wireframe.CustomSetPropertyOnRenderable.RenderTargetEffectResolver = null;

        Should.NotThrow(() => harness.ChangeAndUpdate(shaderPath, container));

        harness.SingleFailure();
        EffectOf(container).ShouldBeSameAs(harness.Effects[0]);
    }

    [Fact]
    public void Update_KeepsTheLastGoodEffectAndReports_WhenMissingFileBehaviorIsConsumeSilently()
    {
        using Harness harness = new Harness();
        GraphicalUiElement.MissingFileBehavior = MissingFileBehavior.ConsumeSilently;
        string shaderPath = harness.WriteFile("effect.fx");
        ContainerRuntime container = harness.ShadedContainer(shaderPath);
        File.WriteAllText(shaderPath, "broken");

        harness.ChangeAndUpdate(shaderPath, container);

        EffectOf(container).ShouldBeSameAs(harness.Effects[0]);
        harness.SingleFailure().Message.ShouldContain("effect.fx");
    }

    [Theory]
    [InlineData(null)]
    [InlineData(MissingFileBehavior.ThrowException)]
    [InlineData(MissingFileBehavior.ConsumeSilently)]
    public void Update_LeavesMissingFileBehaviorAsItWas_AfterAFailedReapply(MissingFileBehavior? assigned)
    {
        using Harness harness = new Harness();
        string shaderPath = harness.WriteFile("effect.fx");
        ContainerRuntime container = harness.ShadedContainer(shaderPath);
        File.WriteAllText(shaderPath, "broken");
        GraphicalUiElement.AssignedMissingFileBehavior = assigned;

        harness.ChangeAndUpdate(shaderPath, container);

        GraphicalUiElement.AssignedMissingFileBehavior.ShouldBe(assigned);
    }

    [Fact]
    public void Update_AppliesTheShader_WhenItDidNotCompileAtLoadAndIsThenFixed()
    {
        using Harness harness = new Harness();
        GraphicalUiElement.MissingFileBehavior = MissingFileBehavior.ConsumeSilently;
        string shaderPath = harness.WriteFile("effect.fx", "broken");
        ContainerRuntime container = harness.ShadedContainer(shaderPath);
        EffectOf(container).ShouldBeNull();

        File.WriteAllText(shaderPath, "shader");
        harness.ChangeAndUpdate(shaderPath, container);

        EffectOf(container).ShouldBeSameAs(harness.Effects[0]);
        harness.Results.ShouldHaveSingleItem().IsClean.ShouldBeTrue();
    }

    [Fact]
    public void Update_ReportsInsteadOfThrowing_WhenAnEditedIncludeBreaksTheShader()
    {
        using Harness harness = new Harness();
        string shaderPath = harness.WriteFile("effect.fx");
        string includePath = harness.WriteFile("common.fxh");
        ShaderIncludeTracker.Record(shaderPath, new[] { includePath });
        ContainerRuntime container = harness.ShadedContainer(shaderPath);
        harness.FailWith = new InvalidOperationException("common.fxh(3,1): unexpected token");

        Should.NotThrow(() => harness.ChangeAndUpdate(includePath, container));

        harness.SingleFailure().Message.ShouldContain("unexpected token");
        EffectOf(container).ShouldBeSameAs(harness.Effects[0]);
    }

    [Fact]
    public void Update_ReportsTheFailedShader_WhenAProjectFileChangesInTheSameBurst()
    {
        using Harness harness = new Harness();
        string shaderPath = harness.WriteFile("effect.fx");
        ContainerRuntime container = harness.ShadedContainer(shaderPath);
        File.WriteAllText(shaderPath, "broken");

        harness.Manager.NotifyFileChanged(harness.GumxPath);
        harness.Manager.NotifyFileChanged(shaderPath);
        harness.Now = harness.Now.AddMilliseconds(300);
        Should.NotThrow(() => harness.Manager.Update(new GraphicalUiElement[] { container }));

        harness.ProjectReloadCount.ShouldBe(1, "the project still reloads");
        harness.SingleFailure().Message.ShouldContain("effect.fx");
    }

    // Not hot reload: a SourceShaderFile set in code honors MissingFileBehavior (documented in gum-monogame-rendering).
    [Fact]
    public void SettingSourceShaderFileInCode_Throws_WhenTheShaderDoesNotCompileUnderThrowException()
    {
        using Harness harness = new Harness();
        string shaderPath = harness.WriteFile("effect.fx", "broken");
        ContainerRuntime container = new ContainerRuntime();
        container.IsRenderTarget = true;

        Should.Throw<FileNotFoundException>(() => container.SourceShaderFile = shaderPath);
    }
}
