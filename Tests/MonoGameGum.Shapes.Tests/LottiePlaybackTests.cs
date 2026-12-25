using Gum.GueDeriving;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics;
using Shouldly;
#if SKIA_LINKED_TESTS
using SkiaGum.Renderables;
using TestBase = SkiaGum.Tests.BaseTestClass;
#else
using Gum.Renderables;
using TestBase = MonoGameGum.Shapes.Tests.RegistrationIsolatedTest;
#endif

namespace Gum.Lottie.PlaybackTests;

/// <summary>
/// When a LottieAnimation plays and when it stands still. Compiled into the SkiaGum and the MonoGame shape tests, so
/// both runtimes give the same answers.
/// </summary>
public class LottiePlaybackTests : TestBase
{
    // Two seconds long.
    private const string Json = """{"v":"5.5.0","w":200,"h":100,"fr":30,"ip":0,"op":60,"layers":[]}""";

    private readonly bool _wasCaching = LoaderManager.Self.CacheTextures;
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"gum-lottie-{Guid.NewGuid():N}.json");
    private readonly ContainerRuntime _parent = new ContainerRuntime();
    private readonly LottieAnimationRuntime _runtime;

    public LottiePlaybackTests()
    {
        LoaderManager.Self.CacheTextures = false;
        File.WriteAllText(_path, Json);
        _runtime = new LottieAnimationRuntime { SourceFile = _path };
        _parent.Children.Add(_runtime);
    }

    public override void Dispose()
    {
        LoaderManager.Self.CacheTextures = _wasCaching;
        File.Delete(_path);
        base.Dispose();
    }

    private LottieAnimation Renderable => _runtime.RenderableComponent.ShouldBeOfType<LottieAnimation>();

    // Seconds into the file.
    private double Position => Renderable.SecondsIntoFile;

    private bool IsAnimating => ((IAnimatingRenderable)Renderable).IsAnimating;

    [Fact]
    public void Position_ShouldFollowUpdates()
    {
        double beforeAnyUpdate = Position;
        _parent.AnimateSelf(0.5);
        _parent.AnimateSelf(0.25);

        beforeAnyUpdate.ShouldBe(0);
        Position.ShouldBe(0.75);
    }

    [Fact]
    public void Position_ShouldStandStillWhileHidden_AndResumeWhereItWas()
    {
        _parent.AnimateSelf(0.5);
        _runtime.Visible = false;
        _parent.AnimateSelf(1);
        double whileHidden = Position;
        _runtime.Visible = true;
        _parent.AnimateSelf(0.25);

        whileHidden.ShouldBe(0.5);
        Position.ShouldBe(0.75);
    }

    [Fact]
    public void Position_ShouldStandStillUnderAHiddenParent_AndResumeWhereItWas()
    {
        _parent.AnimateSelf(0.5);
        _parent.Visible = false;
        _parent.AnimateSelf(1);
        double whileHidden = Position;
        _parent.Visible = true;
        _parent.AnimateSelf(0.25);

        whileHidden.ShouldBe(0.5);
        Position.ShouldBe(0.75);
    }

    [Fact]
    public void Restart_ShouldGoBackToTheStart()
    {
        _parent.AnimateSelf(1);

        _runtime.Restart();

        Position.ShouldBe(0);
    }

    [Theory]
    [InlineData(true, 0.5)]
    [InlineData(false, 2)]
    public void Loops_ShouldDecideWhatHappensAtTheEnd(bool loops, double expected)
    {
        _runtime.Loops = loops;

        _parent.AnimateSelf(2.5);

        Position.ShouldBe(expected);
        IsAnimating.ShouldBe(loops);
    }
}
