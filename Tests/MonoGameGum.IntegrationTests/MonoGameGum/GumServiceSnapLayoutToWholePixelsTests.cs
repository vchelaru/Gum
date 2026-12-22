using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using Shouldly;
using System;
using System.IO;
using Xunit;

namespace MonoGameGum.IntegrationTests.MonoGameGum;

/// <summary>
/// The project's whole-pixel layout setting (#9455): on turns it on for the service's roots, off does nothing, and
/// code wins either way.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class GumServiceSnapLayoutToWholePixelsTests : BaseTestClass
{
    private readonly string _root;

    public GumServiceSnapLayoutToWholePixelsTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "GumSnapLayout_" + Guid.NewGuid().ToString("N"));
    }

    public override void Dispose()
    {
        base.Dispose();
        try { Directory.Delete(_root, recursive: true); } catch { /* best effort */ }
    }

    private string WriteProject(bool snap)
    {
        GumProjectFolder folder = new GumProjectFolder(Path.Combine(_root, "Project"));
        folder.SnapLayoutToWholePixels = snap;
        folder.Add(new GumElement("MainScreen", isScreen: true));
        return folder.Write();
    }

    private static CollisionGame CreateGame()
    {
        CollisionGame game = new CollisionGame();
        game.RunOneFrame();
        return game;
    }

    private static ContainerRuntime AddFractionalChild(InteractiveGue root)
    {
        ContainerRuntime child = new ContainerRuntime { X = 10.4f, Width = 20 };
        root.Children.Add(child);
        return child;
    }

    // Turns hot reload on without its file watcher, then reloads the project as saved with the new setting.
    private void ReloadWith(Gum.GumService service, bool snap)
    {
        string gumxPath = WriteProject(snap);
        service.EnableHotReload(gumxPath);
        Gum.GumHotReloadManager manager = (Gum.GumHotReloadManager)service._hotReloadManager!;
        manager.Stop();
        manager.PerformReload(new GraphicalUiElement[] { service.Root });
    }

    [Theory]
    [InlineData(true, 10f)]
    [InlineData(false, 10.4f)]
    public void Initialize_ShouldApplyTheProjectSettingToEveryRoot(bool snap, float expectedLeft)
    {
        using CollisionGame game = CreateGame();

        game.InitializeA(WriteProject(snap));

        foreach (InteractiveGue root in new[] { game.ServiceA.Root, game.ServiceA.PopupRoot, game.ServiceA.ModalRoot })
        {
            AddFractionalChild(root).AbsoluteLeft.ShouldBe(expectedLeft, root.Name);
        }
    }

    [Fact]
    public void Initialize_WithTheSettingOff_ShouldKeepASnapSetInCodeBeforeIt()
    {
        using CollisionGame game = CreateGame();
        game.ServiceA.Root.SnapLayoutToWholePixels = true;

        game.InitializeA(WriteProject(snap: false));

        AddFractionalChild(game.ServiceA.Root).AbsoluteLeft.ShouldBe(10f);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Initialize_ShouldLetCodeAfterItWin(bool projectSnap)
    {
        using CollisionGame game = CreateGame();
        game.InitializeA(WriteProject(projectSnap));

        game.ServiceA.Root.SnapLayoutToWholePixels = !projectSnap;

        AddFractionalChild(game.ServiceA.Root).AbsoluteLeft.ShouldBe(projectSnap ? 10.4f : 10f);
    }

    [Fact]
    public void Root_ReassignedAfterInitialize_ShouldFollowTheProject()
    {
        using CollisionGame game = CreateGame();
        game.InitializeA(WriteProject(snap: true));

        game.ServiceA.Root = new ContainerRuntime();

        AddFractionalChild(game.ServiceA.Root).AbsoluteLeft.ShouldBe(10f);
    }

    [Fact]
    public void Uninitialize_ShouldForgetTheProjectSetting()
    {
        using CollisionGame game = CreateGame();
        game.InitializeA(WriteProject(snap: true));

        game.ServiceA.Uninitialize();

        game.ServiceA.Root.EffectiveSnapLayoutToWholePixels.ShouldBeFalse();
    }

    [Fact]
    public void HotReload_TurningTheSettingOnAndOff_ShouldRelayOutTheRunningTree()
    {
        using CollisionGame game = CreateGame();
        game.InitializeA(WriteProject(snap: false));
        ContainerRuntime child = AddFractionalChild(game.ServiceA.Root);
        child.AbsoluteLeft.ShouldBe(10.4f);

        ReloadWith(game.ServiceA, snap: true);
        child.AbsoluteLeft.ShouldBe(10f);

        ReloadWith(game.ServiceA, snap: false);
        child.AbsoluteLeft.ShouldBe(10.4f);
    }

    [Fact]
    public void HotReload_TurningTheSettingOff_ShouldKeepASnapSetInCode()
    {
        using CollisionGame game = CreateGame();
        game.InitializeA(WriteProject(snap: true));
        game.ServiceA.Root.SnapLayoutToWholePixels = true;
        ContainerRuntime child = AddFractionalChild(game.ServiceA.Root);

        ReloadWith(game.ServiceA, snap: false);

        child.AbsoluteLeft.ShouldBe(10f);
    }
}
