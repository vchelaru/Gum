using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Renderables;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics;
using Shouldly;

namespace MonoGameGum.Shapes.Tests;

/// <summary>Issue #9895: LottieAnimation on MonoGame and KNI, up to the point where it draws.</summary>
public class LottieAnimationRuntimeTests : RegistrationIsolatedTest
{
    // Two seconds long: 60 frames at 30 a second.
    private const string TwoSeconds = """{"v":"5.5.0","w":200,"h":100,"fr":30,"ip":0,"op":60,"layers":[]}""";
    private const string WithSkippedFeatures =
        """{"v":"5.5.0","w":200,"h":100,"fr":30,"ip":0,"op":60,"layers":[{"ty":5,"ks":{}},{"ty":2,"ks":{}}]}""";

    private readonly MissingFileBehavior _previousBehavior = GraphicalUiElement.MissingFileBehavior;
    private readonly bool _wasCaching = LoaderManager.Self.CacheTextures;
    private readonly List<string> _errors = new();
    private readonly List<string> _tempFiles = new();

    public LottieAnimationRuntimeTests()
    {
        LoaderManager.Self.CacheTextures = true;
        CustomSetPropertyOnRenderable.PropertyAssignmentError += _errors.Add;
        AposShapeRuntime.RegisterRuntimeTypes();
    }

    public override void Dispose()
    {
        CustomSetPropertyOnRenderable.PropertyAssignmentError -= _errors.Add;
        GraphicalUiElement.MissingFileBehavior = _previousBehavior;
        LoaderManager.Self.DisposeAndClear();
        LoaderManager.Self.CacheTextures = _wasCaching;
        foreach (string file in _tempFiles)
        {
            File.Delete(file);
        }
        base.Dispose();
    }

    private string WriteFile(string? content)
    {
        string path = Path.Combine(Path.GetTempPath(), $"gum-lottie-{Guid.NewGuid():N}.json");
        _tempFiles.Add(path);
        if (content != null)
        {
            File.WriteAllText(path, content);
        }
        return path;
    }

    private static LottieAnimation RenderableOf(GraphicalUiElement runtime) =>
        runtime.RenderableComponent.ShouldBeOfType<LottieAnimation>();

    [Fact]
    public void SourceFile_ShouldBeParsedOnce_AndPlayedByEachInstanceAtItsOwnTime()
    {
        string path = WriteFile(TwoSeconds);
        LottieAnimationRuntime first = new LottieAnimationRuntime { SourceFile = path };
        LottieAnimationRuntime second = new LottieAnimationRuntime { SourceFile = path };

        first.AnimateSelf(0.5);
        second.AnimateSelf(1);

        RenderableOf(first).File.ShouldNotBeNull();
        RenderableOf(second).File.ShouldBeSameAs(RenderableOf(first).File);
        RenderableOf(first).Frame.ShouldBe(15);
        RenderableOf(second).Frame.ShouldBe(30);
    }

    [Theory]
    [InlineData(true, 15)]
    [InlineData(false, 60)]
    public void Loops_ShouldDecideWhatHappensAtTheEnd(bool loops, float expectedFrame)
    {
        LottieAnimationRuntime runtime = new LottieAnimationRuntime { SourceFile = WriteFile(TwoSeconds), Loops = loops };

        runtime.AnimateSelf(2.5);

        RenderableOf(runtime).Frame.ShouldBe(expectedFrame);
        ((IAnimatingRenderable)RenderableOf(runtime)).IsAnimating.ShouldBe(loops);
    }

    [Fact]
    public void Restart_ShouldGoBackToTheStart()
    {
        LottieAnimationRuntime runtime = new LottieAnimationRuntime { SourceFile = WriteFile(TwoSeconds) };
        runtime.AnimateSelf(1);

        runtime.Restart();

        RenderableOf(runtime).Frame.ShouldBe(0);
    }

    [Fact]
    public void Time_ShouldStandStill_WhileHidden()
    {
        LottieAnimationRuntime runtime = new LottieAnimationRuntime { SourceFile = WriteFile(TwoSeconds), Visible = false };

        runtime.AnimateSelf(1);

        RenderableOf(runtime).Frame.ShouldBe(0);
    }

    [Fact]
    public void Clone_ShouldPlayTheSameFileOnItsOwn()
    {
        LottieAnimationRuntime runtime = new LottieAnimationRuntime { SourceFile = WriteFile(TwoSeconds) };
        LottieAnimationRuntime clone = (LottieAnimationRuntime)runtime.Clone();

        clone.AnimateSelf(1);
        clone.Loops = false;

        runtime.Loops.ShouldBeTrue();
        clone.SourceFile.ShouldBe(runtime.SourceFile);
        RenderableOf(clone).File.ShouldBeSameAs(RenderableOf(runtime).File);
        RenderableOf(clone).Frame.ShouldBe(30);
        RenderableOf(runtime).Frame.ShouldBe(0);
    }

    [Fact]
    public void SourceFile_SetToNull_ShouldClearTheAnimation()
    {
        LottieAnimationRuntime runtime = new LottieAnimationRuntime { SourceFile = WriteFile(TwoSeconds) };

        runtime.SourceFile = null;

        runtime.SourceFile.ShouldBeNull();
        RenderableOf(runtime).File.ShouldBeNull();
        _errors.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("this is not json")]
    [InlineData("{}")]
    public void SourceFile_BadFile_ShouldThrowFileNotFoundNamingIt(string? content)
    {
        GraphicalUiElement.MissingFileBehavior = MissingFileBehavior.ThrowException;
        string path = WriteFile(content);
        LottieAnimationRuntime runtime = new LottieAnimationRuntime();

        FileNotFoundException exception = Should.Throw<FileNotFoundException>(() => runtime.SourceFile = path);

        exception.Message.ShouldContain(Path.GetFileName(path));
        exception.Message.ShouldContain("Lottie");
    }

    [Fact]
    public void SourceFile_BadFileConsumedSilently_ShouldBeReported_AndLoadOnceFixed()
    {
        GraphicalUiElement.MissingFileBehavior = MissingFileBehavior.ConsumeSilently;
        string path = WriteFile("{}");
        LottieAnimationRuntime runtime = new LottieAnimationRuntime { SourceFile = path };
        _errors.ShouldHaveSingleItem().ShouldContain(Path.GetFileName(path));

        File.WriteAllText(path, TwoSeconds);
        runtime.SourceFile = path;

        RenderableOf(runtime).File.ShouldNotBeNull();
    }

    [Fact]
    public void SkippedFeatures_ShouldBeReportedOnce_NamingTheFileAndEachFeature()
    {
        GraphicalUiElement.MissingFileBehavior = MissingFileBehavior.ThrowException;
        string path = WriteFile(WithSkippedFeatures);

        LottieAnimationRuntime first = new LottieAnimationRuntime { SourceFile = path };
        LottieAnimationRuntime second = new LottieAnimationRuntime { SourceFile = path };

        RenderableOf(first).File.ShouldNotBeNull();
        RenderableOf(second).File.ShouldNotBeNull();
        string error = _errors.ShouldHaveSingleItem();
        error.ShouldContain(Path.GetFileName(path));
        error.ShouldContain("image layer, text layer");
    }

    [Fact]
    public void ProjectInstance_ShouldBecomeALottieAnimationRuntime_AndTakeItsVariables()
    {
        string path = WriteFile(TwoSeconds);
        ComponentSave element = new ComponentSave { Name = "LottieAnimation" };

        GraphicalUiElement visual = ElementSaveExtensions.CreateGueForElement(element);
        visual.SetProperty("SourceFile", path);
        visual.SetProperty("Blend", Gum.RenderingLibrary.Blend.Additive);
        visual.SetProperty("Loops", false);

        LottieAnimationRuntime runtime = visual.ShouldBeOfType<LottieAnimationRuntime>();
        runtime.SourceFile.ShouldBe(path);
        runtime.Loops.ShouldBeFalse();
        RenderableOf(runtime).File.ShouldNotBeNull();
        RenderableOf(runtime).Blend.ShouldBe(Gum.RenderingLibrary.Blend.Additive);
    }

    // The Gum tool turns the runtime off so its canvas keeps drawing through the Skia plugin.
    [Fact]
    public void ProjectInstance_ShouldBeLeftToOtherRuntimes_WhenDisabled()
    {
        AposShapeRuntime.IsLottieAnimationRuntimeEnabled = false;

        ElementSaveExtensions.CreateGueForElement(new ComponentSave { Name = "LottieAnimation" })
            .ShouldNotBeOfType<LottieAnimationRuntime>();
        AposShapeRuntime.CombineGetDefaultState(existing: null)("LottieAnimation").ShouldBeNull();
    }

    [Fact]
    public void GetDefaultState_ShouldKnowLottieAnimation()
    {
        StateSave? state = AposShapeRuntime.CombineGetDefaultState(existing: null)("LottieAnimation");

        state.ShouldNotBeNull().Variables.ShouldContain(variable => variable.Name == "SourceFile");
    }
}
