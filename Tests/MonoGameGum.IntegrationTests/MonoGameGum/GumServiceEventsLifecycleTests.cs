using System;
using System.Collections.Generic;
using Gum;
using RenderingLibrary;
using Shouldly;
using Xunit;

namespace MonoGameGum.IntegrationTests.MonoGameGum;

/// <summary>
/// Optional packages set themselves up on <see cref="GumServiceEvents"/>, so a real GumService must raise the hooks on
/// every Initialize and Uninitialize (not only the first), with the device ready, and tell the Uninitializing handlers
/// whether the service leaving is the last live one.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class GumServiceEventsLifecycleTests : BaseTestClass
{
    private readonly List<Delegate> _added = new List<Delegate>();
    private readonly List<string> _calls = new List<string>();

    public override void Dispose()
    {
        foreach (Delegate handler in _added)
        {
            GumServiceEvents.Remove(handler);
        }
        base.Dispose();
    }

    [Fact]
    public void Initialize_RaisesGraphicsDeviceReady_WithTheDevice_AgainAfterUninitialize()
    {
        Action<IGumService> deviceReady = service =>
            _calls.Add("device:" + (((Gum.GumService)service).SystemManagers.Renderer.GraphicsDevice != null));
        Action<IGumService, bool> uninitializing = (_, isLast) => _calls.Add("uninit:" + isLast);
        Add(deviceReady, () => GumServiceEvents.AddGraphicsDeviceReady(GumAddOnOrder.ShadowDusk, deviceReady));
        Add(uninitializing, () => GumServiceEvents.AddUninitializing(GumAddOnOrder.ShadowDusk, uninitializing));

        using TwoServiceGame game = new TwoServiceGame(initializeSecond: false);
        game.RunOneFrame();
        game.ServiceA.Uninitialize();
        game.ServiceA.Initialize(game.Game);
        game.ServiceA.Uninitialize();

        _calls.ShouldBe(new[] { "device:True", "uninit:True", "device:True", "uninit:True" });
    }

    [Fact]
    public void Uninitialize_TwoServices_OnlyTheLastIsLastService()
    {
        Action<IGumService, bool> uninitializing = (service, isLast) =>
            _calls.Add((ReferenceEquals(service, _first) ? "A" : "B") + ":" + isLast);
        Add(uninitializing, () => GumServiceEvents.AddUninitializing(GumAddOnOrder.ShadowDusk, uninitializing));

        using TwoServiceGame game = new TwoServiceGame(initializeSecond: true);
        _first = game.ServiceA;
        game.RunOneFrame();
        game.ServiceA.Uninitialize();
        game.ServiceB.Uninitialize();

        _calls.ShouldBe(new[] { "A:False", "B:True" });
    }

    private Gum.GumService? _first;

    private void Add(Delegate handler, Action add)
    {
        add();
        _added.Add(handler);
    }

    private sealed class TwoServiceGame : SharedGameLease
    {
        private readonly bool _initializeSecond;

        public TwoServiceGame(bool initializeSecond)
        {
            _initializeSecond = initializeSecond;
        }

        public Gum.GumService ServiceA { get; } = new Gum.GumService();
        public Gum.GumService ServiceB { get; } = new Gum.GumService();

        protected override void OnInitialize()
        {
            ServiceA.Initialize(Game);
            if (_initializeSecond)
            {
                ServiceB.Initialize(Game);
            }
        }

        protected override void OnDispose()
        {
            if (ServiceB.IsInitialized) { ServiceB.Uninitialize(); }
            if (ServiceA.IsInitialized) { ServiceA.Uninitialize(); }
            SystemManagers.Default = null!;
            ISystemManagers.Default = null!;
            IGumService.Default = null;
        }
    }
}
