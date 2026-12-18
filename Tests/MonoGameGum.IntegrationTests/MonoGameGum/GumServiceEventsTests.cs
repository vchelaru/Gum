using Gum;
using Gum.DataTypes;
using RenderingLibrary;
using Shouldly;
using System;
using System.IO;
using Xunit;

namespace MonoGameGum.IntegrationTests.MonoGameGum;

/// <summary>
/// Optional packages set themselves up on <see cref="GumServiceEvents"/>, so the events must fire on every Initialize
/// and Uninitialize, not only the first.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class GumServiceEventsTests : BaseTestClass, IDisposable
{
    private readonly string _tempDirectory = Path.Combine(Path.GetTempPath(), "GumServiceEventsTests_" + Guid.NewGuid().ToString("N"));
    private int _projectLoadingCount;
    private int _uninitializingCount;

    public GumServiceEventsTests()
    {
        GumServiceEvents.ProjectLoading += OnProjectLoading;
        GumServiceEvents.Uninitializing += OnUninitializing;
    }

    public override void Dispose()
    {
        GumServiceEvents.ProjectLoading -= OnProjectLoading;
        GumServiceEvents.Uninitializing -= OnUninitializing;
        base.Dispose();
        try { Directory.Delete(_tempDirectory, recursive: true); } catch { }
    }

    private void OnProjectLoading(IGumService service, GumProjectSave project, string directory) => _projectLoadingCount++;

    private void OnUninitializing(IGumService service) => _uninitializingCount++;

    [Fact]
    public void Initialize_RaisesEventsAgain_AfterUninitialize()
    {
        Directory.CreateDirectory(_tempDirectory);
        string gumxPath = Path.Combine(_tempDirectory, "Project.gumx");
        File.WriteAllText(gumxPath, """
            <?xml version="1.0" encoding="utf-8"?>
            <GumProjectSave xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <DefaultCanvasWidth>800</DefaultCanvasWidth>
              <DefaultCanvasHeight>600</DefaultCanvasHeight>
            </GumProjectSave>
            """);

        using GameForEventsTest game = new GameForEventsTest(gumxPath);
        game.RunOneFrame();
        _projectLoadingCount.ShouldBe(1);

        game.GumService.Uninitialize();
        _uninitializingCount.ShouldBe(1);

        game.GumService.Initialize(game, gumxPath);
        _projectLoadingCount.ShouldBe(2);
    }

    private sealed class GameForEventsTest : SharedGameLease
    {
        private readonly string _gumProjectFile;
        public Gum.GumService GumService { get; } = new Gum.GumService();

        public GameForEventsTest(string gumProjectFile)
        {
            _gumProjectFile = gumProjectFile;
        }

        protected override void OnInitialize() => GumService.Initialize(Game, _gumProjectFile);

        protected override void OnDispose()
        {
            if (GumService.IsInitialized)
            {
                GumService.Uninitialize();
            }
        }
    }
}
