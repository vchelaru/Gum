using Gum.GueDeriving;
using Gum.Wireframe;
using Shouldly;
using System;
using System.IO;
using Xunit;

namespace MonoGameGum.IntegrationTests.MonoGameGum;

/// <summary>
/// The project's font oversampling setting (#9456): on turns it on in the game, off does nothing, and code wins
/// either way.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class GumServiceUseFontOversamplingTests : BaseTestClass
{
    private readonly string _root;

    public GumServiceUseFontOversamplingTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "GumOversampling_" + Guid.NewGuid().ToString("N"));
        ResetOversampling();
    }

    public override void Dispose()
    {
        base.Dispose();
        ResetOversampling();
        try { Directory.Delete(_root, recursive: true); } catch { /* best effort */ }
    }

    private static void ResetOversampling()
    {
        TextRuntime.UseFontOversamplingFromCode = null;
        TextRuntime.UseFontOversamplingFromProject = false;
    }

    private string WriteProject(bool oversampling, string fontGenerator = "KernSmith")
    {
        GumProjectFolder folder = new GumProjectFolder(Path.Combine(_root, "Project"));
        folder.UseFontOversampling = oversampling;
        folder.FontGenerator = fontGenerator;
        folder.Add(new GumElement("MainScreen", isScreen: true));
        return folder.Write();
    }

    private static CollisionGame CreateGame()
    {
        CollisionGame game = new CollisionGame();
        game.RunOneFrame();
        return game;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Initialize_ShouldFollowTheProject(bool oversampling)
    {
        using CollisionGame game = CreateGame();

        game.InitializeA(WriteProject(oversampling));

        TextRuntime.UseFontOversampling.ShouldBe(oversampling);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Initialize_ShouldKeepWhatCodeSetBeforeIt(bool fromCode)
    {
        using CollisionGame game = CreateGame();
        TextRuntime.UseFontOversampling = fromCode;

        game.InitializeA(WriteProject(oversampling: !fromCode));

        TextRuntime.UseFontOversampling.ShouldBe(fromCode);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(true, true)]
    public void Initialize_WithABmFontProject_ShouldLeaveItToCode(bool? fromCode, bool expected)
    {
        using CollisionGame game = CreateGame();
        TextRuntime.UseFontOversamplingFromCode = fromCode;

        game.InitializeA(WriteProject(oversampling: true, fontGenerator: "BmFont"));

        TextRuntime.UseFontOversampling.ShouldBe(expected);
    }

    [Fact]
    public void Uninitialize_ShouldForgetTheProjectSetting()
    {
        using CollisionGame game = CreateGame();
        game.InitializeA(WriteProject(oversampling: true));

        game.ServiceA.Uninitialize();

        TextRuntime.UseFontOversampling.ShouldBeFalse();
    }

    [Fact]
    public void HotReload_ShouldFollowTheChangedSetting()
    {
        using CollisionGame game = CreateGame();
        game.InitializeA(WriteProject(oversampling: false));

        string gumxPath = WriteProject(oversampling: true);
        game.ServiceA.EnableHotReload(gumxPath);
        Gum.GumHotReloadManager manager = (Gum.GumHotReloadManager)game.ServiceA._hotReloadManager!;
        manager.Stop();
        manager.PerformReload(new GraphicalUiElement[] { game.ServiceA.Root });

        TextRuntime.UseFontOversampling.ShouldBeTrue();
    }
}
