using Gum;
using Gum.DataTypes;
using RenderingLibrary;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace MonoGameGum.IntegrationTests.MonoGameGum;

/// <summary>
/// Optional packages set themselves up on <see cref="GumServiceEvents"/>, so the hooks must fire on every Initialize
/// and Uninitialize, not only the first, and in each handler's order rather than the order packages registered in.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class GumServiceEventsTests : BaseTestClass, IDisposable
{
    private readonly string _tempDirectory = Path.Combine(Path.GetTempPath(), "GumServiceEventsTests_" + Guid.NewGuid().ToString("N"));
    private readonly List<Delegate> _added = new List<Delegate>();
    private readonly List<string> _calls = new List<string>();

    public override void Dispose()
    {
        foreach (Delegate handler in _added)
        {
            GumServiceEvents.Remove(handler);
        }
        base.Dispose();
        try { Directory.Delete(_tempDirectory, recursive: true); } catch { }
    }

    [Fact]
    public void Initialize_RaisesEventsAgain_AfterUninitialize()
    {
        string gumxPath = WriteEmptyProject();
        Add(handler => GumServiceEvents.AddGraphicsDeviceReady(0, handler), (Action<IGumService>)(_ => _calls.Add("device")));
        Add(handler => GumServiceEvents.AddProjectLoading(0, handler), (Action<IGumService, GumProjectSave, string>)((_, _, _) => _calls.Add("project")));
        Add(handler => GumServiceEvents.AddUninitializing(0, handler), (Action<IGumService, bool>)((_, isLast) => _calls.Add("uninit:" + isLast)));

        using GameForEventsTest game = new GameForEventsTest(gumxPath);
        game.RunOneFrame();
        game.GumService.Uninitialize();
        game.GumService.Initialize(game, gumxPath);

        _calls.ShouldBe(new[] { "device", "project", "uninit:True", "device", "project" });
    }

    [Fact]
    public void Handlers_RunInOrder_RegardlessOfRegistrationOrder()
    {
        string gumxPath = WriteEmptyProject();
        // Registered in reverse of GumAddOnOrder, as module initializers could run.
        foreach (int order in new[] { GumAddOnOrder.DesignTokens, GumAddOnOrder.Expressions, GumAddOnOrder.KernSmith, GumAddOnOrder.Shapes, GumAddOnOrder.ShadowDusk })
        {
            int captured = order;
            Add(handler => GumServiceEvents.AddGraphicsDeviceReady(captured, handler), (Action<IGumService>)(_ => _calls.Add("init:" + captured)));
            Add(handler => GumServiceEvents.AddUninitializing(captured, handler), (Action<IGumService, bool>)((_, _) => _calls.Add("uninit:" + captured)));
        }

        using GameForEventsTest game = new GameForEventsTest(gumxPath);
        game.RunOneFrame();
        game.GumService.Uninitialize();

        _calls.ShouldBe(new[]
        {
            "init:100", "init:200", "init:300", "init:400", "init:500",
            "uninit:500", "uninit:400", "uninit:300", "uninit:200", "uninit:100",
        });
    }

    private void Add<T>(Action<T> add, T handler) where T : Delegate
    {
        add(handler);
        _added.Add(handler);
    }

    private string WriteEmptyProject()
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
        return gumxPath;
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
