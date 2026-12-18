using System;
using System.Collections.Generic;
using Gum;
using RenderingLibrary;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.HostServices;

/// <summary>
/// Optional packages chain one shared hook (ShadowDusk wraps the shader resolver registered before it), so handlers
/// must run in their order whatever order the packages' module initializers registered them in.
/// </summary>
public class GumServiceEventsTests : BaseTestClass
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
    public void RaiseGraphicsDeviceReady_RunsLowestOrderFirst_WhateverTheRegistrationOrder()
    {
        AddDeviceReady(300, "c");
        AddDeviceReady(100, "a");
        AddDeviceReady(200, "b");

        GumServiceEvents.RaiseGraphicsDeviceReady(new Gum.GumService());

        _calls.ShouldBe(new[] { "a", "b", "c" });
    }

    [Fact]
    public void RaiseGraphicsDeviceReady_SameOrder_RunsInRegistrationOrder()
    {
        AddDeviceReady(100, "first");
        AddDeviceReady(100, "second");

        GumServiceEvents.RaiseGraphicsDeviceReady(new Gum.GumService());

        _calls.ShouldBe(new[] { "first", "second" });
    }

    [Fact]
    public void RaiseUninitializing_RunsHighestOrderFirst_AndPassesIsLastService()
    {
        AddUninitializing(100, "a");
        AddUninitializing(300, "c");
        AddUninitializing(200, "b");

        GumServiceEvents.RaiseUninitializing(new Gum.GumService(), isLastService: false);
        GumServiceEvents.RaiseUninitializing(new Gum.GumService(), isLastService: true);

        _calls.ShouldBe(new[] { "c:False", "b:False", "a:False", "c:True", "b:True", "a:True" });
    }

    [Fact]
    public void Remove_StopsTheHandler()
    {
        Action<IGumService> handler = _ => _calls.Add("removed");
        GumServiceEvents.AddGraphicsDeviceReady(100, handler);

        GumServiceEvents.Remove(handler);
        GumServiceEvents.RaiseGraphicsDeviceReady(new Gum.GumService());

        _calls.ShouldBeEmpty();
    }

    [Fact]
    public void Raise_PassesTheService()
    {
        Gum.GumService service = new Gum.GumService();
        IGumService? received = null;
        Action<IGumService> handler = s => received = s;
        GumServiceEvents.AddGraphicsDeviceReady(100, handler);
        _added.Add(handler);

        GumServiceEvents.RaiseGraphicsDeviceReady(service);

        received.ShouldBeSameAs(service);
    }

    private void AddDeviceReady(int order, string name)
    {
        Action<IGumService> handler = _ => _calls.Add(name);
        GumServiceEvents.AddGraphicsDeviceReady(order, handler);
        _added.Add(handler);
    }

    private void AddUninitializing(int order, string name)
    {
        Action<IGumService, bool> handler = (_, isLast) => _calls.Add(name + ":" + isLast);
        GumServiceEvents.AddUninitializing(order, handler);
        _added.Add(handler);
    }
}
