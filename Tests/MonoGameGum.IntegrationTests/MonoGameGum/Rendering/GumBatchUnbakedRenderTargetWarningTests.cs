using Gum;
using Gum.GueDeriving;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Rendering;

/// <summary>
/// Issue #9410: GumBatch cannot bake render targets, so an IsRenderTarget container drawn through it
/// without <see cref="Renderer.PreRenderRoots"/> draws empty. Gum reports that once, naming
/// PreRenderRoots, through PropertyAssignmentError.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class GumBatchUnbakedRenderTargetWarningTests : BaseTestClass
{
    private const int Size = 64;

    private static double _hostTime;

    [Fact]
    public void GumBatchDraw_UnbakedRenderTarget_WarnsOnce()
    {
        using MinimalGame game = new();
        game.RunOneFrame();

        List<string> warnings = DrawThroughGumBatch(nested: false, preRender: false, Renderer.GumBatchDrawMode.Immediate);

        warnings.Count.ShouldBe(1);
        warnings[0].ShouldContain("Renderer.PreRenderRoots");
    }

    [Fact]
    public void GumBatchDraw_UnbakedNestedRenderTarget_DeferredMode_WarnsOnce()
    {
        using MinimalGame game = new();
        game.RunOneFrame();

        DrawThroughGumBatch(nested: true, preRender: false, Renderer.GumBatchDrawMode.Deferred).Count.ShouldBe(1);
    }

    [Fact]
    public void GumBatchDraw_AfterPreRenderRoots_DoesNotWarn()
    {
        using MinimalGame game = new();
        game.RunOneFrame();

        DrawThroughGumBatch(nested: false, preRender: true, Renderer.GumBatchDrawMode.Immediate).ShouldBeEmpty();
        DrawThroughGumBatch(nested: true, preRender: true, Renderer.GumBatchDrawMode.Deferred).ShouldBeEmpty();
    }

    [Fact]
    public void LayeredDraw_RenderTargetContainer_DoesNotWarn()
    {
        using MinimalGame game = new();
        game.RunOneFrame();

        SystemManagers managers = SystemManagers.Default;
        ContainerRuntime container = CreateRenderTargetContainer();
        container.AddToManagers(managers, null);
        container.UpdateLayout();

        List<string> warnings = CaptureWarnings(() =>
        {
            for (int frame = 0; frame < 2; frame++)
            {
                _hostTime += 1.0;
                managers.Activity(_hostTime);
                managers.Renderer.Draw(managers);
            }
        });

        container.RemoveFromManagers();
        warnings.ShouldBeEmpty();
    }

    // The warning covers only every-frame containers; a manual container keeps its own cache rules.
    [Fact]
    public void GumBatchDraw_ManualRefreshRenderTarget_DoesNotWarn()
    {
        using MinimalGame game = new();
        game.RunOneFrame();

        DrawThroughGumBatch(nested: false, preRender: false, Renderer.GumBatchDrawMode.Immediate, manual: true)
            .ShouldBeEmpty();
    }

    private static List<string> DrawThroughGumBatch(bool nested, bool preRender, Renderer.GumBatchDrawMode mode,
        bool manual = false)
    {
        SystemManagers managers = SystemManagers.Default;
        Renderer renderer = managers.Renderer;

        ContainerRuntime renderTarget = CreateRenderTargetContainer();
        if (manual)
        {
            renderTarget.RenderTargetRefreshMode = RenderTargetRefreshMode.Manual;
        }
        ContainerRuntime root = renderTarget;
        if (nested)
        {
            root = new ContainerRuntime { Width = Size * 2, Height = Size * 2 };
            root.AddChild(renderTarget);
        }
        root.UpdateLayout();

        List<IRenderableIpso> roots = new() { root };
        GumBatch batch = new();

        return CaptureWarnings(() =>
        {
            for (int frame = 0; frame < 2; frame++)
            {
                _hostTime += 1.0;
                managers.Activity(_hostTime);

                if (preRender)
                {
                    renderer.PreRenderRoots(roots);
                }

                batch.Begin(mode: mode);
                batch.Draw(root);
                batch.End();
            }
        });
    }

    private static List<string> CaptureWarnings(Action draw)
    {
        List<string> warnings = new();
        void Handler(string message) => warnings.Add(message);
        CustomSetPropertyOnRenderable.PropertyAssignmentError += Handler;
        try
        {
            draw();
        }
        finally
        {
            CustomSetPropertyOnRenderable.PropertyAssignmentError -= Handler;
        }

        // Only this feature's message; the DiscardContents warning (#6461) can fire on the same draws.
        return warnings.Where(message => message.Contains("PreRenderRoots")).ToList();
    }

    private static ContainerRuntime CreateRenderTargetContainer()
    {
        ContainerRuntime container = new();
        container.Width = Size;
        container.Height = Size;
        container.IsRenderTarget = true;

#pragma warning disable CS0618 // ColoredRectangleRuntime is obsolete; simplest solid fill.
        ColoredRectangleRuntime child = new();
#pragma warning restore CS0618
        child.Width = Size;
        child.Height = Size;
        child.Color = Color.Red;
        container.AddChild(child);
        return container;
    }

    /// <summary>Initializes a fresh <see cref="GumService"/> per test, so each test gets a new Renderer.</summary>
    private sealed class MinimalGame : SharedGameLease
    {
        public GumService GumService { get; } = new GumService();

        protected override void OnInitialize() => GumService.Initialize(Game, Gum.Forms.DefaultVisualsVersion.V3);

        protected override void OnDispose()
        {
            if (GumService.IsInitialized)
            {
                GumService.Uninitialize();
            }
        }
    }
}
